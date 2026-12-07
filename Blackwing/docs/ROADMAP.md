# Blackwing Roadmap

Phased plan for v1 plus the decision log. Requirements: `REQUIREMENTS.md`.
Technical design: `ARCHITECTURE.md`. Each phase ends with green CI, updated docs,
and something demonstrable end to end.

Current phase: **Phase 6 – Operations And Acceptance** (implemented; waiting
for the production deployment and the restore rehearsal listed in
`ACCEPTANCE.md`). Phases 0 –
Foundation, 1 – Domain, Persistence, And Storage, 2 – Upload, Processing, And
Delivery, 3 – Processing Queue, 4 – Tags And Stars, and 5 – Gallery And Viewer
are complete.

## Phases

### Phase 0 – Foundation (done)

- Scaffold `Blackwing/` mirroring Segaris: `global.json`, build props, central
  packages, `Blackwing.slnx`, `Blackwing.Api`, `Blackwing.Persistence`, test
  projects, frontend workspace, scripts.
- PostgreSQL via EF Core, auto-applied migrations, health checks, Serilog,
  ProblemDetails, OpenAPI.
- Identity cookie auth, antiforgery, seeded admin, login/logout, change own
  password; admin account management (list, create, rename, reset password,
  delete with self/last-admin guards).
- Frontend shell: Armali tokens and base components, i18n, router, login page,
  top bar (profile, sign out, admin link), launcher with placeholder tiles,
  accounts page, error/404 states.
- Dockerfiles, Compose (local + production), Caddy config, smoke test.
- Replace the leftover `blackwing-*.yml` workflows with new validation and
  publication workflows.

**Done when:** an admin can log in, create a user, and that user can log in and
see the empty launcher, locally and in Compose; CI is green.

### Phase 1 – Domain, Persistence, And Storage (done)

- Entities `Image`, `Tag`, `ImageTag`, `TagStar`, `UploadJob`; migration with
  the indexes from the architecture document.
- Tag name normalization and uniqueness; per-owner scoping helpers.
- `IImageStore` local implementation (atomic writes, sharded paths).
- Integration-test fixture with Testcontainers PostgreSQL and a temp storage
  root.

**Done when:** persistence and storage are covered by tests; no UI change.

### Phase 2 – Upload, Processing, And Delivery (done)

- Streaming upload endpoint with size/format validation and SHA-256.
- Persistent work queue + worker: EXIF capture date (MetadataExtractor),
  NetVips derivatives with orientation, Pending/Failed transitions, restart
  recovery.
- Delivery endpoints for thumb/preview/original (owner-only, ETag, caching,
  range).
- Frontend: Upload page with dropzone, upload manager context (concurrency,
  progress, retry, ETA), global top-bar indicator, "Ready to tag" panel.
- Upload and processing status endpoints; launcher Upload tile enabled; the
  "Start tagging" action stays disabled until the queue lands in Phase 3.

**Done when:** a 200-file batch uploads and processes; failures are visible and
retryable; derivatives display correctly for rotated photos.

### Phase 3 – Processing Queue (done)

- APIs: queue listing (arrival order, cursor), image detail with duplicate info,
  set tags, validate, reject, restore, discard failed; purge job.
- Tag essentials needed by the queue: create tag, prefix search with ranking.
- Frontend: Queue screen with strip, three `TagChipInput`s, inline creation,
  pinned tag, copy from previous, skip, validate/reject with undo toast,
  blocked-validation state, duplicate Compare view, full keyboard map.
- Launcher queue badge and tile counts.

**Done when:** a user can tag and validate a full batch using only the keyboard,
and rejected images disappear permanently after the grace period.

### Phase 4 – Tags And Stars (done)

- APIs: list per category (search, A–Z / most starred, letter counts, covers),
  rename, merge, delete with requeue preview and execution, star toggle for
  today.
- Frontend: Tags view (category tabs, search, sort, letter bar, cards, menu),
  New tag, Rename / Merge / Delete dialogs (with the requeue preview), star
  toggles; launcher People/Places/Topics tiles.

**Done when:** deleting a tag requeues exactly the images left without tags and
merging preserves all links and star days.

### Phase 5 – Gallery And Viewer (done)

- APIs: AND-filtered keyset gallery, month group counts, facets, position and
  neighbours, replace image tags, delete validated image.
- Frontend: Gallery (URL-backed filters, facet autocomplete, sort, month
  groups, infinite scroll, keyboard focus); tag cards become links to the
  gallery filtered by their tag, Viewer (navigation in filter,
  preload, tag chips with filter/Ctrl+click/star, download, delete), Viewer tag
  editing with staged changes.

**Done when:** filtering by several tags on a 50k-image seeded collection meets
the performance target and every viewer shortcut works.

### Phase 6 – Operations And Acceptance

- Backup job (pg_dump + incremental originals mirror), restore runbook,
  derivative regeneration command, orphan-file sweep.
- Account deletion stays blocked while the account owns images or tags
  (transfer to another account is deferred past v1).
- Security review (ownership on every endpoint, upload hardening), performance
  check with seeded data, accessibility pass (axe), full-flow Playwright test
  (upload → queue → gallery → viewer → tag delete → requeue).
- Operations docs under `docs/operations/`; acceptance record mapping each
  requirement to its test or manual check.

**Done when:** acceptance record is complete and the production Compose stack is
deployed on the household server.

**Status:** implemented and recorded in `ACCEPTANCE.md`; the deployment, the
first backup on the server, and the `restore.sh` rehearsal remain.

## Decision Log

| Status | Decision | Resolution |
| --- | --- | --- |
| Resolved | Users and privacy | Multiple users, fully isolated collections (admins cannot see others' images); admin-created accounts, no self-registration. |
| Resolved | Tag categories | Fixed: People, Places, Topics. |
| Resolved | Duplicates | Exact SHA-256 match within the owner's pending + validated images; flagged in the queue, never blocked. Near-duplicates out of scope. |
| Resolved | Upload limits and formats | JPEG, PNG, WebP; 50 MB per file; 200 files per batch. No HEIC in v1. |
| Resolved | Deleting validated images | Allowed from the viewer with confirmation; permanent. |
| Resolved | Download | Single original only. Bulk ZIP deferred. |
| Resolved | Tag cover | Automatic: most recent validated image of the tag. Manual choice deferred. |
| Resolved | Capture date | From EXIF; not editable in v1. |
| Resolved | UI language | English with i18next ready for more languages. |
| Resolved | Backups | pg_dump + incremental mirror of originals in `backups/`, copied off-server by the household backup service; derivatives regenerated. |
| Resolved | Stack | Segaris stack: .NET 10, ASP.NET Core Minimal APIs, EF Core, PostgreSQL only, Identity cookies; React 19 + Vite + TanStack Query + Armali design system. |
| Resolved | Image processing library | NetVips (libvips, MIT) for decoding/derivatives; MetadataExtractor for EXIF. |
| Resolved | Queue order | Arrival order (FIFO). Gallery order uses the effective (capture or upload) date. |
| Resolved | Reject grace | 8 s undo in the UI; server purge after 30 s. |
| Resolved | Account rename (Phase 0) | Admins edit the display name only; the user name is fixed. New accounts derive the display name from the user name. |
| Resolved | Account roles (Phase 0) | Role chosen at creation and editable later; nobody changes their own role and at least one admin always remains (also enforced on delete). |
| Resolved | Ports (Phase 0) | Compose 5526, backend dev 5104, Vite 5174, dev PostgreSQL 5433, smoke test 15526; container UID/GID 5526. |
| Resolved | Image publication (Phase 0) | Same Azure Container Registry and variables as Segaris; repositories `blackwing-backend` and `blackwing-frontend`; GitHub environment `blackwing-production-images`. |
| Resolved | Containers (Phase 0) | Two images: the frontend image is Caddy, serves the SPA and proxies `/api` to the backend (no separate ingress image). |
| Resolved | Identity keys and naming (Phase 0) | `int` user ids; PostgreSQL snake_case names via EFCore.NamingConventions; Identity tables `users`, `roles`, `user_roles`, etc. |
| Resolved | API routes (Phase 0) | Session at `/api/session` (+ `/antiforgery`, `/password`); account management at `/api/accounts`, admin-only. |
| Resolved | Profile and avatars (Phase 0) | Profile page shows account details and the change-password form; avatars are initials only. |
| Resolved | Launcher placeholders (Phase 0) | Tiles show a "Coming soon" badge and are not interactive until their phase lands. |
| Resolved | Observability scope (Phase 0) | Console Serilog only: no Seq and no frontend diagnostics endpoint. |
| Resolved | Image ids and storage sharding (Phase 1) | UUIDv7 generated by the application; files sharded by the last two hex digits of the id (random tail) into 256 folders per owner, staying under 1,000 files per folder up to ~128k images per owner. |
| Resolved | Account deletion with content (Phase 1) | Owner foreign keys are RESTRICT; deleting an account that owns images or tags returns `409 account.has_content`. |
| Resolved | Tag name whitespace (Phase 1) | Trimmed and internal whitespace runs collapsed to one space before validation and normalization. |
| Resolved | Same-owner links (Phase 1) | `image_tags` carries `owner_id` in composite foreign keys to images and tags, so cross-collection links are impossible at the database level. |
| Resolved | Queue order source (Phase 1) | Global PostgreSQL sequence `image_queue_seq` as the column default; requeue assigns `nextval` again. |
| Resolved | Upload job shape (Phase 1) | One job per image (unique), `attempts`, `available_at` (back-off), `locked_until` (lease for crash recovery), `last_error`. |
| Resolved | Upload wire format (Phase 2) | Raw file body (`application/octet-stream`) with the name percent-encoded in `X-File-Name`; no multipart parsing. `202` with the image id; `413 image.too_large`; `415 image.unsupported_format`. |
| Resolved | Batch limit (Phase 2) | Enforced by the browser (the server has no batch concept): at most 200 files still to send; extra files are reported and not added. |
| Resolved | Processing visibility (Phase 2) | Each upload row polls `GET /api/images/status` (≤200 ids) until its image is `Pending` (row shows the real thumbnail) or `Failed` (row shows the reason). `GET /api/images/summary` feeds "Ready to tag". Discarding failed images arrives with the queue (Phase 3). |
| Resolved | EXIF capture time zone (Phase 2) | Use the matching `OffsetTime*` tag when present; otherwise read the EXIF wall-clock time as `Europe/Madrid`. |
| Resolved | Processing retries (Phase 2) | Undecodable or over-limit files fail at once. Transient errors retry after 30 s, 2 min, 10 min, 30 min; the fifth failed attempt marks the image `Failed`. 5-minute lease for crash recovery. |
| Resolved | Pixel limit (Phase 2) | 100 megapixels, checked from the header before decoding. |
| Resolved | Derivatives (Phase 2) | WebP q82, sRGB, metadata stripped, never enlarged; thumbnail 400 px and preview 2048 px on the long edge; width/height stored as displayed (orientation applied). |
| Resolved | Delivery caching (Phase 2) | Derivatives `private, max-age=31536000, immutable`; originals `private, no-cache` with range support. Delivery endpoints validate the session without re-issuing its cookie (a re-issued cookie would force `no-store`). |
| Resolved | Saving queue tags (Phase 3) | Tags reach the server only when validating: `POST /api/images/{id}/validate` carries the tag ids and replaces the links in one transaction. Tags chosen on a skipped image stay as a draft in `sessionStorage`. |
| Resolved | Inline tag creation (Phase 3) | "Create “x” in <Category>" calls `POST /api/tags` at once, so the tag is suggested immediately; rejecting the image leaves an empty tag ("No images yet"). A `409 tag.name_taken` race reuses the existing tag. |
| Resolved | Failed images in the queue (Phase 3) | Kept out of the strip and navigation; a notice lists them with their reason, with Discard per image (`DELETE /api/images/{id}`, failed only) and Discard all (`DELETE /api/images/failed`). |
| Resolved | Copy from previous (Phase 3) | Session only: the tag set of the last image validated in this browser tab; disabled until the first validation. |
| Resolved | Queue API shape (Phase 3) | `GET /api/images/queue?after=<queueSeq>&limit=` (processing + pending, arrival order, with `remaining` and `failed` counts); `GET /api/images/{id}` (pending/validated detail with tags and duplicate); `reject` and `restore` are idempotent; decisions on the wrong status answer `409 image.not_pending`; validation without tags `400 image.no_tags`. |
| Resolved | Duplicate choice (Phase 3) | When several copies exist, the flag points at a validated copy first, else the earliest pending one. The launcher counts pending images that have such a copy. |
| Resolved | Tag search (Phase 3) | `GET /api/tags/search?category=&q=&limit=` matches the start of the normalized name or of any word in it ("lu" finds "Ana Lucía"); whole-name matches first, then stars, then validated image count. Recently used tags of the session are merged in by the browser and rank first. |
| Resolved | Reject purge (Phase 3) | Background worker every 10 s deletes rejected images older than 30 s (`Blackwing:Queue`) with one `DELETE … RETURNING` statement (an image restored meanwhile is never selected), then removes their files; partial index `ix_images_rejected_at`. |
| Resolved | Pinned tags and progress (Phase 3) | Alt+P toggles the pin of the last tag added (several tags can be pinned); pinned tags are added to every image without a draft. "N of M done" counts this tab's decisions against decisions plus the server's remaining queue. |
| Resolved | Launcher counts (Phase 3) | `GET /api/launcher` returns validated, pending, processing, failed, possible-duplicate, and per-category tag counts. The queue tile opens the queue; Gallery and tag tiles show counts but stay "Coming soon" until their phase. |
| Resolved | Tags view API (Phase 4) | `GET /api/tags?category=&q=&sort=` (`name` or `stars`) returns the whole category (no paging at the 2,000-tag target) with cover, validated image count, star total and `starredToday`, the 27 letter counts (A–Z then `#`), and the three category counts. Covers load lazily in the browser. |
| Resolved | Initials (Phase 4) | Taken from the normalized name, so accents and Ñ join their base letter (Á→A, Ñ→N); names not starting with a–z go to a `#` section after Z. |
| Resolved | Most starred layout (Phase 4) | One flat grid ranked by stars, then validated images, then name; the letter bar and sections show only in A–Z. |
| Resolved | Tag cards before the gallery (Phase 4) | Cards are not links until Phase 5 adds the filtered gallery. Since Phase 5 the card name is a stretched link to `/gallery?tag=<id>`; the star and the menu stay separate controls. |
| Resolved | Rename conflict (Phase 4) | `PATCH /api/tags/{id}`; another tag's name answers `409 tag.name_taken` with `existingTagId`/`existingTagName`, and the dialog offers "Merge into … instead". A new spelling of the same name is allowed. |
| Resolved | Merge and delete (Phase 4) | `POST /api/tags/{id}/merge` (`400 tag.merge_into_itself`, `400 tag.category_mismatch`) and `DELETE /api/tags/{id}` (returns `requeued`) lock the tags `FOR UPDATE` in one transaction. `GET /api/tags/{id}/deletion` previews stay/requeue counts with up to 8 requeue thumbnails; the card menu asks for it when opened. |
| Resolved | Star API (Phase 4) | `PUT` / `DELETE /api/tags/{id}/star` set or take back today's (`Europe/Madrid`) star idempotently; the view patches the card in place without re-sorting. |
| Resolved | Gallery address (Phase 5) | `/gallery?tag=<id>&tag=<id>&sort=oldest&image=<id>`; tags in the order added, defaults (newest, no image) left out. Tag ids that do not exist or are not the caller's are ignored by the API and dropped from the address. At most 20 filter tags. |
| Resolved | Gallery API shape (Phase 5) | `GET /api/images/gallery` (keyset on `(effective_at, id)`, opaque cursor, page 120, max 200), `/gallery/summary` (total, `Europe/Madrid` month groups, resolved tags), `/gallery/facets` (co-occurring tags of one category, ranked by name-start match, stars, count), `GET /api/images/{id}/position` (rank, total, neighbours, `inFilter`). Raw SQL over the DbContext connection. |
| Resolved | Viewer route (Phase 5) | An overlay over the gallery with `?image=<id>`, not a separate page: the grid keeps its scroll and loaded pages, Back or Esc closes it and focuses the thumbnail. |
| Resolved | Edited image leaves the filter (Phase 5) | The viewer stays on the image and shows "No longer matches this filter"; ←/→ go to the neighbours by sort position among the matching images. The grid refreshes when the viewer closes. |
| Resolved | Viewer tag editing (Phase 5) | Staged: removed tags stay struck through with Restore, a line sums up the change, nothing is sent until Save (Ctrl+Enter, one `PUT /api/images/{id}/tags`); Esc cancels. Inline tag creation as in the queue. At least one tag must stay. |
| Resolved | Viewer delete (Phase 5) | `DELETE /api/images/{id}` also accepts validated images. After confirming, the viewer moves to the next image in the filter, or the previous one if it was the last, and closes when none is left. |
| Resolved | Gallery performance check (Phase 5) | `scripts/seed-gallery.ps1` seeds 50k images / 2k tags and times the gallery statements (`-Benchmark`); results in `operations/gallery-performance.md` (all < 120 ms, first page ≤ 21 ms with three tags). No performance test in CI. |
| Resolved | Backup job (Phase 6) | Inside the backend (`MaintenanceWorker`), daily at 03:30 `Europe/Madrid` (`Blackwing:Maintenance`, Compose `BLACKWING_BACKUP_ENABLED`/`BLACKWING_BACKUP_TIME`), then the orphan sweep. Order: mirror originals (removing extras), atomic `pg_dump --format=custom` to `backups/db/blackwing.dump`, mirror again copy-only, then `backup.json`. Every original the dump references is in the mirror; the mirror may hold a few newer files. One dump kept: history is the household backup service's job. |
| Resolved | Single maintenance run (Phase 6) | PostgreSQL advisory lock (`pg_try_advisory_lock`); a second backup answers "already running" instead of waiting. |
| Resolved | Maintenance commands (Phase 6) | Same image and configuration: `dotnet Blackwing.Api.dll maintenance <command>` with `backup`, `sweep-orphans [--dry-run]`, or `regenerate-derivatives [--all] [--parallelism N]`; the host is built but not started and migrations are not applied. Exit codes 0/1, usage 2. `pg_dump` 17 is installed in the backend image. |
| Resolved | Orphan sweep (Phase 6) | Deletes files under `originals/`, `derivatives/`, `staging/` with no matching image row (and old `.tmp` files), skipping anything younger than 1 hour (`OrphanGracePeriod`) so in-flight uploads are safe; reports unknown files and missing originals/derivatives without touching them. |
| Resolved | Restore (Phase 6) | `scripts/restore.sh --backup DIR --confirm`: `pg_restore --clean`, rsync originals, drop derivatives and staging, start the stack, regenerate derivatives, sweep. Runbook `operations/backup-and-restore.md`, quarterly rehearsal on a disposable project. |
| Resolved | Forwarded headers (Phase 6) | The backend trusts `X-Forwarded-For`/`-Proto` from the single hop in front of it (Caddy, the only route in), so the sign-in limiter partitions per real client instead of per proxy. |
| Resolved | Security headers (Phase 6) | Caddy adds a same-origin CSP (inline styles allowed), `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: same-origin`, and drops `Server`. Review in `operations/security-review.md`. |
| Resolved | Colour contrast (Phase 6) | Accepted deviation for v1: the Armali palette stays as it is (several pairs below 4.5:1); the axe run excludes `color-contrast` and checks everything else. Revisit with the design system. |
| Resolved | End-to-end tests (Phase 6) | Playwright specs (`foundation`, `full-flow`, `accessibility`) run by hand against a disposable Compose project before a release; not in CI. The full flow fails on any CSP violation. |
| Resolved | `pg_dump` test (Phase 6) | The real `pg_dump` integration test is skipped where `pg_dump` is missing and required in CI (`BLACKWING_REQUIRE_PG_DUMP`). |
| Deferred | Transfer a collection when deleting an account | A future version lets an admin move the account's images, tags, and stars to another account as part of deletion. |
| Deferred | Bulk download, manual cover, editable dates, HEIC, near-duplicates, sharing | Revisit after v1. |
| Resolved | Viewer zoom (post-v1) | Native wheel zoom and drag-to-pan (Pointer Events + CSS transform, no library); the original loads over the preview on the first zoom and takes over once decoded; zoom reaches 2× the original pixels (at least 4×); no pinch gesture. |
| Resolved | Deferred tag creation (post-v1) | "Create “x” in <Category>" adds a client-only tag (`new:<category>:<normalized name>` id, dashed "new" chip). The queue creates staged tags right before `validate`, the viewer before `PUT /tags`; a `tag.name_taken` answer reuses the existing tag, so a retry after a partial failure is safe. The queue session swaps the created tags in for drafts, pins, and the last added tag. |
