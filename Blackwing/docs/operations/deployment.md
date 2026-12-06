# Deployment Runbook

How to run the full Blackwing container stack locally and deploy it to the
household server through Portainer.

## Topology

| Service | Image | Role | Host port |
| --- | --- | --- | --- |
| `frontend` | `blackwing-frontend` | Caddy: serves the SPA, proxies `/api/*` to the backend | `BLACKWING_HTTP_PORT` (default 5526) |
| `backend` | `blackwing-backend` | ASP.NET Core API, non-root UID/GID 5526 | internal only (8080) |
| `postgres` | `postgres:17` | Database | internal only |

Only the frontend publishes a port. The backend becomes healthy when
`/health/ready` passes (database reachable, storage writable); the frontend
starts after that.

## Local Full Stack

1. Start Docker.
2. From `Blackwing/`:
   ```powershell
   ./scripts/compose-up.ps1
   ```
   The first run creates `deploy/compose/.env` from `.env.example` with a local
   database password. On Windows the script adds `docker-compose.windows.yml`,
   which swaps the host bind mounts for Docker-managed volumes so PostgreSQL and
   the non-root backend can write to them.
3. Open `http://localhost:5526/` and sign in as the bootstrap administrator
   (`armali` / `armaliarmali` unless `.env` says otherwise).
4. Tear down with `./scripts/compose-down.ps1`.

## Smoke Test

`scripts/compose-smoke-test.sh` builds the images and runs an isolated project
(`blackwing-smoke`, port 15526, temporary storage). It checks the SPA and its
fallback route, that `/api/session` returns 401 when signed out, that the
administrator can sign in and create a user, and that the new user can sign in
with the `User` role and is refused account management, and that the user can
upload a small JPEG with an EXIF orientation that libvips processes inside the
container (rotated size, WebP thumbnail, refused to another account). It also
checks the security headers and runs the maintenance commands in the backend
container: a backup (pg_dump and originals mirror), derivative regeneration,
and an orphan sweep. CI runs it on every Blackwing change.

```bash
./scripts/compose-smoke-test.sh
```

## Image Publication

`.github/workflows/blackwing-publish-images.yml` runs after a successful
`Blackwing Validation` run on a push to `main` (or manually on `main`). It
pushes `blackwing-backend` and `blackwing-frontend` to the same Azure Container
Registry as Segaris, tagged with the exact commit SHA. It never updates
Portainer.

One-time setup: create a GitHub environment named `blackwing-production-images`
with the variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
`AZURE_SUBSCRIPTION_ID`, `ACR_NAME`, and `ACR_LOGIN_SERVER` (same values as
`segaris-production-images`). The Azure identity needs a federated credential
for this repository's `blackwing-production-images` environment subject and only
the `AcrPush` role. No client secret is used.

## Production Deployment (Portainer)

### Host preparation

Create the data directories; the backend's directories must be writable by UID
5526:

```bash
sudo mkdir -p /data/volumes/blackwing/{postgres,images,backups,dataprotection-keys}
sudo chown -R 5526:5526 /data/volumes/blackwing/images /data/volumes/blackwing/backups /data/volumes/blackwing/dataprotection-keys
sudo chmod 0700 /data/volumes/blackwing/backups
```

PostgreSQL initialises its own `postgres/` directory on first start. Point the
household backup service at `/data/volumes/blackwing/backups/` (see
`backup-and-restore.md`).

### Stack

1. Make sure both images for the target commit SHA have been published.
2. In Portainer, create or update the `blackwing` stack from
   `deploy/compose/docker-compose.yml`.
3. Set the stack variables (never committed):
   - `BLACKWING_HTTP_PORT` (default 5526) and `BLACKWING_DATA_PATH`
     (`/data/volumes/blackwing`).
   - `BLACKWING_POSTGRES_PASSWORD`: strong, unique.
   - `BLACKWING_BACKEND_IMAGE`, `BLACKWING_FRONTEND_IMAGE`: registry images with
     the commit-SHA tag.
   - Optional: `BLACKWING_BACKUP_TIME` (default `03:30`, local time) and
     `BLACKWING_BACKUP_ENABLED` (default `true`).
   - First deployment: `BLACKWING_BOOTSTRAP_USERNAME` and a strong
     `BLACKWING_BOOTSTRAP_PASSWORD` (at least 12 characters). The defaults are
     development values; always override them in production. The seeder only
     acts when no account with that user name exists.
4. Deploy. Migrations are applied before the backend reports ready.
5. Verify: `curl -s -o /dev/null -w '%{http_code}' http://localhost:5526/api/session`
   returns `401`, then sign in from a browser and change the bootstrap password
   from the profile page.
6. Run a first backup and check it:
   `docker compose -p blackwing exec backend dotnet Blackwing.Api.dll maintenance backup`,
   then `cat /data/volumes/blackwing/backups/backup.json`.

### Upgrades

Re-deploy the stack with the new image tags. Data under `BLACKWING_DATA_PATH`
is preserved. Migrations are forward-only; run
`maintenance backup` (see `backup-and-restore.md`) before a risky one.
