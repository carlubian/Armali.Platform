# Blackwing Architecture

Technical decisions for Blackwing v1. Functional behavior is defined in
`REQUIREMENTS.md`. The stack deliberately mirrors Segaris (sibling directory
`../Segaris`) so conventions, tooling, and operational knowledge carry over, but
Blackwing is an independent application: its own solution, database, images,
Compose project, and CI workflows. No code is shared at build time; patterns are
copied and adapted.

## 1. Repository Shape

```text
Blackwing/
|-- src/
|   |-- backend/
|   |   |-- Blackwing.Api/           ASP.NET Core host, endpoints, services, worker
|   |   |-- Blackwing.Persistence/   EF Core DbContext, mappings, migrations (PostgreSQL)
|   |   `-- Blackwing.slnx
|   `-- frontend/                    React + TypeScript SPA (Vite), Caddyfile, Dockerfile
|-- tests/
|   |-- backend/                     Unit + integration tests (Testcontainers PostgreSQL)
|   `-- frontend/                    Playwright end-to-end tests
|-- deploy/compose/                  Compose files (production, local build, Windows, infra)
|-- scripts/                         Repeatable dev/ops commands (PowerShell + sh)
|-- docs/                            REQUIREMENTS, ARCHITECTURE, ROADMAP, operations/
|-- AGENTS.md / CLAUDE.md / README.md
```

Root files mirror Segaris: `global.json` (.NET 10 SDK), `Directory.Build.props`
(analyzers, warnings as errors), `Directory.Packages.props` (central package
versions).

## 2. Backend

- .NET 10, ASP.NET Core Minimal APIs grouped by feature: `Auth`, `Accounts`,
  `Images` (upload, queue, gallery, delivery), `Tags`, `Launcher`, `Ops`.
- One `BlackwingDbContext`, **PostgreSQL only** (no SQLite provider, no dual
  migration assemblies). Migrations are applied automatically at startup.
- Authentication: ASP.NET Core Identity with cookie sessions, antiforgery for
  unsafe methods, `User`/`Admin` roles, seeded initial admin from configuration.
  Data Protection keys persisted to a mounted directory.
- Every query on images, tags, and stars is scoped by the current user id in the
  service layer; a missing or foreign id returns `404` (no existence leak).
- Errors: RFC 7807 ProblemDetails with stable error codes and a trace id.
- OpenAPI document + Scalar UI in development.
- Routes: `/api/session` (sign in/out, current user, antiforgery token, change
  own password) and `/api/accounts` (admin-only account management). Feature
  routes follow under `/api/<feature>`.
- PostgreSQL names are snake_case (EFCore.NamingConventions); Identity uses
  `int` keys and tables `users`, `roles`, `user_roles`, and so on.
- Logging: Serilog to console (structured). Health: `/health/live`,
  `/health/ready` (database + storage writable).
- Clock and time zone injected (`TimeProvider`, `Europe/Madrid`) for star days
  and month grouping.

### 2.1 Data Model

```text
users (Identity)
images
  id uuid PK, owner_id FK, status smallint, original_file_name, content_type,
  extension, size_bytes, width, height, sha256 bytea(32), captured_at timestamptz null,
  uploaded_at timestamptz, effective_at timestamptz GENERATED (coalesce(captured_at, uploaded_at)) STORED,
  validated_at null, rejected_at null, failure_reason null, queue_seq bigint (arrival order)
  idx: (owner_id, status, effective_at desc, id) · (owner_id, sha256) · (owner_id, status, queue_seq)
tags
  id uuid PK, owner_id FK, category smallint (People|Places|Topics), name, normalized_name,
  created_at;  unique (owner_id, category, normalized_name)
image_tags
  image_id FK cascade, tag_id FK cascade; PK (image_id, tag_id); idx (tag_id, image_id)
tag_stars
  tag_id FK cascade, day date; PK (tag_id, day)
upload_jobs (processing work items, see 2.3)
```

- `normalized_name` = trimmed, lower-cased, accent-stripped (Unicode NFD minus
  combining marks). Computed in the application.
- Star total and image counts are computed with aggregate queries; denormalized
  counters are only introduced if measurements require it.
- Cover = top-1 validated image per tag by `effective_at desc` (lateral join in
  the tag listing query).

### 2.2 File Storage

`IImageStore` abstraction with a local filesystem implementation:

```text
<data>/originals/<owner>/<id[0..1]>/<id>.<ext>      untouched bytes
<data>/derivatives/<owner>/<id[0..1]>/<id>.thumb.webp    ~400 px long edge
<data>/derivatives/<owner>/<id[0..1]>/<id>.preview.webp  ~2048 px long edge
<data>/staging/                                          in-flight uploads
```

Writes go to a temp file then atomic rename. Database and filesystem changes are
ordered so that a crash leaves at most orphan files (never rows without files);
an orphan sweep runs in the maintenance job.

### 2.3 Upload And Processing

1. `POST /api/images/uploads` — one file per request (the browser parallelises).
   The body is streamed to `staging/` while computing SHA-256; limits are
   enforced while streaming (50 MB). Magic bytes decide the format
   (JPEG/PNG/WebP only). The request returns `202` with the image id; the row is
   created in `Processing` with the next `queue_seq`.
2. A persistent work item (`upload_jobs` table) is enqueued in the same
   transaction. A `BackgroundService` worker claims items with
   `FOR UPDATE SKIP LOCKED`, so processing survives restarts.
3. The worker: reads metadata with **MetadataExtractor** (EXIF capture date),
   decodes with **NetVips** (libvips; MIT) with a pixel-count limit, applies EXIF
   orientation, writes thumbnail and preview WebP, moves the original into
   `originals/`, and sets status `Pending` (or `Failed` with a reason).
4. Duplicate flag is computed on read (`EXISTS` same owner + sha256, other id,
   status Pending/Validated), so it stays correct when the other copy is
   rejected or deleted.

Native dependency: `NetVips.Native.linux-x64` is bundled in the backend image;
`NetVips.Native.win-x64` for local development.

### 2.4 Queue, Reject, And Purge

- Validate: transaction checks ≥1 tag, sets `Validated`, `validated_at`.
- Reject: sets `Rejected` + `rejected_at`; `POST …/restore` within the window
  reverts to `Pending`. A purge job deletes rejected rows older than 30 s and
  their files (UI grace is 8 s).
- Tag delete: in one transaction, find validated images whose only tag is the
  deleted one, set them back to `Pending` (new `queue_seq`, `validated_at`
  null), then delete the tag (cascade removes links and stars).
- Merge: insert target links `ON CONFLICT DO NOTHING`, copy star days
  `ON CONFLICT DO NOTHING`, delete source; one transaction.

### 2.5 Gallery Queries

- AND filter over N tags: `image_id IN (SELECT image_id FROM image_tags WHERE
  tag_id = ANY(@tags) GROUP BY image_id HAVING count(*) = @n)`, scoped to owner
  and `Validated`.
- Keyset pagination on `(effective_at, id)` with an opaque cursor; page size
  ~120.
- Month groups: separate endpoint returning `(year, month, count)` for the
  current filter, so headers show totals before all pages load.
- Facets (filter autocomplete): tags co-occurring with the current filter
  matching a prefix, with co-occurrence count and star total, ranked by stars
  then count.
- Viewer position and neighbours: given an image id and the filter, return its
  1-based rank (`count(*)` of rows before it in sort order) and previous/next
  ids.

### 2.6 Image Delivery

- `GET /api/images/{id}/thumb`, `/preview`, `/original` (attachment with the
  original file name, RFC 5987 encoded).
- Owner-only authorization; `ETag` from the image id + variant; derivatives
  `Cache-Control: private, max-age=31536000, immutable`; originals support HTTP
  range requests. Files are streamed (`PhysicalFile`), never buffered.

## 3. Frontend

- React 19, TypeScript, Vite, React Router (URL owns filters, sort, viewer
  position), TanStack Query (server state, infinite queries for the gallery),
  React Hook Form + Zod (login, account and tag dialogs), i18next (English,
  `blackwing` namespaces per feature), lucide-react icons.
- Visual foundation: **Project Armali** design system, re-implemented as typed
  components exactly as Segaris did (tokens, Nunito/League Spartan fonts,
  Button, IconButton, Input, Badge, Avatar, Tabs, Toast, Spinner, Dialog via
  portal). Blackwing-specific components: `TagChipInput` (chips + autocomplete +
  create), `TagChip` (with star toggle), `ThumbnailGrid` (virtualised by month
  groups), `Viewer`, `UploadDropzone`.
- **Upload manager**: a context mounted at the app root owns the file list,
  concurrency (3 parallel uploads with `XMLHttpRequest` progress), retry, and
  ETA, so progress survives navigation and feeds the top-bar indicator.
  `beforeunload` warns while files remain.
- Queue session state (pinned tags, recently used tags, previous tag set,
  skipped ids) lives in a reducer persisted to `sessionStorage`.
- Keyboard shortcuts via a small scoped hotkey hook; shortcuts are disabled
  while typing in inputs except the documented ones.
- Tooling: ESLint (+ jsx-a11y), Prettier, Vitest + Testing Library, Playwright
  + axe-core. pnpm with pinned Node 24 engine.

## 4. Deployment And Operations

- Two images: backend (ASP.NET runtime + libvips native, non-root user) and
  frontend (static SPA served by Caddy with `/api` proxied to the backend via
  `handle` blocks).
- Docker Compose project `blackwing`, independent of Segaris, with its own
  PostgreSQL 17 container and network. Host persistence under
  `/data/volumes/blackwing/` (configurable via `BLACKWING_DATA_PATH`):

  ```text
  /data/volumes/blackwing/
  |-- postgres/
  |-- images/            originals/, derivatives/, staging/
  |-- backups/           db/ (pg_dump) and originals/ (incremental mirror)
  `-- dataprotection-keys/
  ```

- **Backups** follow the Segaris model: a scheduled job writes a `pg_dump` and
  mirrors `originals/` incrementally into `backups/` (originals are immutable,
  so only new files are copied and deleted ones are removed). The external
  household backup service copies `backups/` off-server. Derivatives are
  regenerated by a maintenance command after a restore.
- CI (GitHub Actions at the platform root `.github/workflows/`):
  `blackwing-validation.yml` (backend build/test, frontend lint/typecheck/test/
  build, Compose smoke test, path-filtered to `Blackwing/**`) and
  `blackwing-publish-images.yml` (push `blackwing-backend` and
  `blackwing-frontend` tagged with the commit SHA). Runbooks:
  `docs/operations/`.
