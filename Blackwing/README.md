# Blackwing

Private, self-hosted image catalog for the Armali Platform: upload images, tag
them by People, Places, and Topics through a processing queue, then browse,
filter, and download them. Each user's collection is fully private.

## Status

Phases 0–5 are complete (foundation, persistence and storage, upload and
processing, the processing queue, tags and stars, gallery and viewer). Phase 6
(operations and acceptance) is implemented: daily backup (pg_dump + originals
mirror), restore script, maintenance commands (derivative regeneration, orphan
sweep), security review, accessibility pass, full-flow Playwright test, and the
acceptance record (`docs/ACCEPTANCE.md`). It closes with the production
deployment on the household server. See `docs/ROADMAP.md`.

## Documentation

| Document | Purpose |
| --- | --- |
| `docs/REQUIREMENTS.md` | Functional requirements for v1 |
| `docs/ARCHITECTURE.md` | Stack, data model, storage, deployment |
| `docs/ROADMAP.md` | Phases and decision log |
| `docs/ACCEPTANCE.md` | v1 acceptance record: each requirement and its test or manual check |
| `docs/operations/` | Local development, deployment, backup and restore, security review, gallery performance |
| `AGENTS.md` | Working rules for coding agents |

## Stack

.NET 10 ASP.NET Core Minimal APIs + EF Core + PostgreSQL backend, React 19 +
TypeScript + Vite frontend on the Project Armali design system, deployed with
Docker Compose; the frontend's Caddy serves the SPA and proxies `/api`.

## Layout

```text
src/backend/Blackwing.Api/           ASP.NET Core host (Platform/, Features/Auth, Accounts, Images/{Storage,Uploads,Processing,Queue,Gallery,Delivery}, Tags, Launcher, Maintenance)
src/backend/Blackwing.Persistence/   DbContext, entities (Images/, Tags/, Ownership/), migrations (PostgreSQL, snake_case)
src/frontend/                        React SPA, Caddyfile and frontend Dockerfile
tests/backend/Blackwing.UnitTests/
tests/backend/Blackwing.IntegrationTests/   Testcontainers PostgreSQL (needs Docker)
tests/frontend/e2e/                  Playwright tests against a running stack
deploy/compose/                      Compose files and .env.example
scripts/                             PowerShell dev commands and the Compose smoke test
```

## Ports

| What | Port |
| --- | --- |
| Compose stack (frontend + `/api` proxy) | 5526 |
| Backend in development (`dotnet run`) | 5104 |
| Vite dev server (proxies `/api` to 5104) | 5174 |
| Development PostgreSQL (`infra-up.ps1`) | 5433 |
| Compose smoke test | 15526 |

## Common Commands

Run from the `Blackwing/` directory. Requirements: .NET SDK from `global.json`,
Node 24.16 with Corepack, Docker.

```powershell
./scripts/infra-up.ps1          # development PostgreSQL on 5433
./scripts/backend-run.ps1       # API on http://localhost:5104 (Scalar at /scalar)
./scripts/frontend-run.ps1      # SPA on http://localhost:5174
./scripts/backend-test.ps1      # unit + integration tests
./scripts/frontend-test.ps1     # Vitest
./scripts/backend-format.ps1 -Verify
./scripts/frontend-lint.ps1; ./scripts/frontend-format.ps1 -Verify; ./scripts/frontend-build.ps1
./scripts/compose-up.ps1        # full stack on http://localhost:5526
./scripts/compose-down.ps1
```

```bash
./scripts/compose-smoke-test.sh # build, start, verify sign-in/accounts, tear down
```

Before the first `backend-run.ps1`, copy `src/backend/appsettings.example.json`
to `src/backend/appsettings.json` (ignored by Git). It points at the development
PostgreSQL and seeds the administrator `armali` with password `armaliarmali`. See
`docs/operations/local-development.md` for details.
