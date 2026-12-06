# Local Development

## Prerequisites

- .NET SDK pinned by `global.json`.
- Node 24.16 with Corepack enabled (`corepack enable`); the frontend pins
  `pnpm@11.8.0` through `packageManager`.
- Docker Desktop or Docker Engine with the Compose plugin (development
  PostgreSQL, integration tests, and the full stack).

## Native Backend And Frontend

1. Start the development database (Compose project `blackwing-infra`,
   PostgreSQL 17 on `localhost:5433`, database/user/password `blackwing`):
   ```powershell
   ./scripts/infra-up.ps1
   ```
2. Copy `src/backend/appsettings.example.json` to `src/backend/appsettings.json`.
   Its storage paths (`images.local`, `dataprotection-keys.local`) are relative
   to `src/backend` and ignored by Git.
3. Restore and run the backend on `http://localhost:5104`. Migrations are
   applied at startup and the bootstrap administrator (`armali` /
   `armaliarmali`) is created if no account with that user name exists. The
   OpenAPI document is at `/openapi/v1.json` and Scalar at `/scalar`.
   ```powershell
   ./scripts/backend-restore.ps1
   ./scripts/backend-run.ps1
   ```
4. Run the frontend on `http://localhost:5174`. Vite proxies `/api` to the
   backend; override the target with `BLACKWING_FRONTEND_PROXY_TARGET`.
   ```powershell
   ./scripts/frontend-restore.ps1
   ./scripts/frontend-run.ps1
   ```
5. Stop the database with `./scripts/infra-down.ps1`.

Uploaded images live under the backend's `images.local/` folder (`originals/`,
`derivatives/`, `staging/`). Processing runs inside the backend; libvips comes
from the `NetVips.Native.win-x64` package, so nothing needs installing. Upload
and processing settings (size and pixel limits, derivative sizes, worker count,
poll interval) can be overridden in a `Blackwing:Processing` section of
`appsettings.json`; the defaults match production.

## Tests And Checks

| Command | What it runs |
| --- | --- |
| `./scripts/backend-test.ps1` | Unit tests and integration tests (Testcontainers PostgreSQL; Docker must be running) |
| `./scripts/backend-format.ps1 -Verify` | `dotnet format --verify-no-changes` (CI gate) |
| `./scripts/frontend-lint.ps1` | ESLint |
| `./scripts/frontend-format.ps1 -Verify` | Prettier check (CI gate) |
| `./scripts/frontend-build.ps1` | Type-check and production build |
| `./scripts/frontend-test.ps1` | Vitest component tests |
| `./scripts/compose-smoke-test.sh` | Full-stack smoke test (see `deployment.md`) |

Playwright tests in `tests/frontend/e2e` run against a running stack (default
`http://localhost:5526`, override with `BLACKWING_E2E_BASE_URL`) and are skipped
unless `BLACKWING_E2E_USERNAME` and `BLACKWING_E2E_PASSWORD` name an
administrator.

## Adding A Migration

```powershell
dotnet ef migrations add <Name> `
  --project src/backend/Blackwing.Persistence `
  --startup-project src/backend/Blackwing.Persistence
./scripts/backend-format.ps1
```

The persistence project has a design-time factory, so no running database is
needed. Run the formatter afterwards: generated files must pass the CI format
gate. A unit test fails if the model has changes without a migration.

## Gallery Performance Data

`./scripts/seed-gallery.ps1` seeds a 50,000-image synthetic collection into an
existing account of the development database, times the gallery queries, and
removes it again. See `gallery-performance.md`.
