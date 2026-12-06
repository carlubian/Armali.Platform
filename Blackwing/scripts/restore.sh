#!/usr/bin/env bash
#
# Restore Blackwing from a backup into the running Compose stack. DESTRUCTIVE:
# the live database and originals are replaced by the backup's contents.
#
# A backup directory (what the backend writes daily into <data>/backups, or a
# copy brought back from off-server) contains:
#   db/blackwing.dump   pg_dump, custom format (pg_restore)
#   originals/          mirror of images/originals (<owner>/<shard>/<id>.<ext>)
#   backup.json         summary of the run that wrote it
#
# Usage:
#   sudo ./restore.sh --backup /path/to/backups --confirm [--data-path DIR] [--project NAME] [--env-file FILE]
#
# Steps: stop backend and frontend, pg_restore the dump, mirror the originals
# into images/originals, drop derivatives and staging, start the stack, then
# regenerate derivatives and sweep orphans with the backend's maintenance
# commands. See docs/operations/backup-and-restore.md.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
COMPOSE_DIR="${SCRIPT_DIR}/../deploy/compose"
PROJECT="blackwing"
DATA_PATH="${BLACKWING_DATA_PATH:-/data/volumes/blackwing}"
ENV_FILE="${COMPOSE_DIR}/.env"
BACKUP=""
CONFIRM="no"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --backup) BACKUP="$2"; shift 2 ;;
    --data-path) DATA_PATH="$2"; shift 2 ;;
    --project) PROJECT="$2"; shift 2 ;;
    --env-file) ENV_FILE="$2"; shift 2 ;;
    --confirm) CONFIRM="yes"; shift ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

if [[ -z "${BACKUP}" || ! -f "${BACKUP}/db/blackwing.dump" ]]; then
  echo "Provide a backup directory containing db/blackwing.dump with --backup <dir>." >&2
  exit 2
fi
if [[ ! -d "${BACKUP}/originals" ]]; then
  echo "The backup directory has no originals/ folder." >&2
  exit 2
fi
if [[ "${CONFIRM}" != "yes" ]]; then
  echo "Refusing to restore without --confirm. This REPLACES the live database and originals." >&2
  exit 2
fi

compose() {
  local env_args=()
  [[ -f "${ENV_FILE}" ]] && env_args=(--env-file "${ENV_FILE}")
  docker compose -p "${PROJECT}" "${env_args[@]}" -f "${COMPOSE_DIR}/docker-compose.yml" "$@"
}

DB_NAME="${BLACKWING_POSTGRES_DB:-blackwing}"
DB_USER="${BLACKWING_POSTGRES_USER:-blackwing}"
if [[ -f "${ENV_FILE}" ]]; then
  DB_NAME="$(sed -n 's/^BLACKWING_POSTGRES_DB=//p' "${ENV_FILE}" | tail -n 1)"; DB_NAME="${DB_NAME:-blackwing}"
  DB_USER="$(sed -n 's/^BLACKWING_POSTGRES_USER=//p' "${ENV_FILE}" | tail -n 1)"; DB_USER="${DB_USER:-blackwing}"
fi

if [[ -f "${BACKUP}/backup.json" ]]; then
  echo "--- Backup summary ---"
  cat "${BACKUP}/backup.json"
  echo ""
fi

echo "--- Stopping backend and frontend ---"
compose stop backend frontend

echo "--- Restoring database ${DB_NAME} ---"
# --clean --if-exists drops the existing objects first; the dump has no owners
# or privileges, so it restores as the application user.
compose exec -T postgres pg_restore --clean --if-exists --no-owner --no-privileges \
  --username "${DB_USER}" --dbname "${DB_NAME}" < "${BACKUP}/db/blackwing.dump"

echo "--- Restoring originals into ${DATA_PATH}/images/originals ---"
mkdir -p "${DATA_PATH}/images/originals"
rsync -a --delete --exclude '.*' "${BACKUP}/originals/" "${DATA_PATH}/images/originals/"
# Derivatives are regenerated below; staged uploads belong to the replaced state.
rm -rf "${DATA_PATH}/images/derivatives" "${DATA_PATH}/images/staging"
chown -R 5526:5526 "${DATA_PATH}/images" 2>/dev/null \
  || echo "  (could not chown ${DATA_PATH}/images; run as root if the backend cannot write there)"

echo "--- Starting backend and frontend ---"
compose up -d --wait --wait-timeout 300 backend frontend

echo "--- Regenerating derivatives ---"
compose exec -T backend dotnet Blackwing.Api.dll maintenance regenerate-derivatives

echo "--- Sweeping orphan files ---"
compose exec -T backend dotnet Blackwing.Api.dll maintenance sweep-orphans

echo ""
echo "Restore complete. Sign in, open the gallery and the queue, and open a few images."
echo "Readiness: curl -fsS http://localhost:\${BLACKWING_HTTP_PORT:-5526}/api/session (401 = backend up)"
