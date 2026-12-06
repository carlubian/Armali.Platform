#!/usr/bin/env bash
#
# Build and start the full Blackwing stack in an isolated Compose project,
# verify routing, readiness, and the main flows through the public port
# (administrator signs in, creates a user, the user signs in, uploads an image
# that libvips processes, and downloads its thumbnail), run the maintenance
# commands (backup with pg_dump, derivative regeneration, orphan sweep), then
# tear down.
#
# Requirements: Docker with the Compose plugin, curl, base64.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
COMPOSE_DIR="${SCRIPT_DIR}/../deploy/compose"
PROJECT="blackwing-smoke"
HTTP_PORT="${BLACKWING_SMOKE_HTTP_PORT:-15526}"

WORK_DIR="$(mktemp -d)"
mkdir -p "${WORK_DIR}/postgres" "${WORK_DIR}/images" "${WORK_DIR}/backups" "${WORK_DIR}/dataprotection-keys"
# The backend runs as UID 5526. These directories hold disposable data, so let
# that identity write without privileged ownership changes on the runner.
chmod 0777 "${WORK_DIR}/images" "${WORK_DIR}/backups" "${WORK_DIR}/dataprotection-keys"

ADMIN_USERNAME="smoke-admin"
ADMIN_PASSWORD="Smoke-Admin-Password-1"
USER_USERNAME="smoke-user"
USER_PASSWORD="Smoke-User-Password-1"

export BLACKWING_HTTP_PORT="${HTTP_PORT}"
export BLACKWING_DATA_PATH="${WORK_DIR}"
export BLACKWING_POSTGRES_PASSWORD="smoke-test-only"
export BLACKWING_BOOTSTRAP_USERNAME="${ADMIN_USERNAME}"
export BLACKWING_BOOTSTRAP_PASSWORD="${ADMIN_PASSWORD}"

COMPOSE_FILES=(-f "${COMPOSE_DIR}/docker-compose.yml" -f "${COMPOSE_DIR}/docker-compose.local.yml")
# Docker Desktop on Windows cannot give PostgreSQL a bind-mounted data directory
# with the ownership it needs; use the named-volume override there.
if [[ "${OSTYPE:-}" == msys* || "${OSTYPE:-}" == cygwin* || "${OS:-}" == "Windows_NT" ]]; then
  echo "Windows host detected: adding docker-compose.windows.yml"
  COMPOSE_FILES+=(-f "${COMPOSE_DIR}/docker-compose.windows.yml")
fi

compose() {
  docker compose -p "${PROJECT}" "${COMPOSE_FILES[@]}" "$@"
}

cleanup() {
  echo "--- Tearing down ---"
  compose down --volumes --remove-orphans || true
  # PostgreSQL wrote its data directory as another user; remove it from a container.
  docker run --rm -v "${WORK_DIR}:/work" alpine:3 rm -rf /work/postgres >/dev/null 2>&1 || true
  rm -rf "${WORK_DIR}" || true
}
trap cleanup EXIT

fail() {
  echo "$1" >&2
  compose ps || true
  compose logs backend frontend || true
  exit 1
}

echo "--- Building and starting stack (project: ${PROJECT}, port: ${HTTP_PORT}) ---"
compose up --build -d --wait --wait-timeout 300 || fail "The stack did not become healthy."

base="http://localhost:${HTTP_PORT}"

echo "--- Frontend and SPA fallback ---"
curl -fsS "${base}/" | grep -q '<title>Blackwing</title>' || fail "The frontend was not served."
curl -fsS "${base}/admin/accounts" | grep -q '<title>Blackwing</title>' \
  || fail "The SPA fallback did not serve index.html for a client route."

echo "--- Security headers ---"
headers="$(curl -fsS -D - -o /dev/null "${base}/")"
grep -qi '^content-security-policy: default-src' <<<"${headers}" || fail "No Content-Security-Policy header."
grep -qi '^x-content-type-options: nosniff' <<<"${headers}" || fail "No X-Content-Type-Options header."
grep -qi '^x-frame-options: DENY' <<<"${headers}" || fail "No X-Frame-Options header."

echo "--- Backend routing ---"
status="$(curl -s -o /dev/null -w '%{http_code}' "${base}/api/session")"
[[ "${status}" == "401" ]] || fail "GET /api/session returned ${status}; expected 401 from the backend."

# csrf <cookie-jar>: prints a fresh antiforgery token bound to the jar's identity.
csrf() {
  curl -fsS -c "$1" -b "$1" "${base}/api/session/antiforgery" \
    | sed -n 's/.*"csrfToken":"\([^"]*\)".*/\1/p'
}

# sign_in <cookie-jar> <user> <password>
sign_in() {
  local token
  token="$(csrf "$1")"
  curl -s -o /dev/null -w '%{http_code}' -c "$1" -b "$1" \
    -H 'Content-Type: application/json' -H "X-CSRF-TOKEN: ${token}" \
    -X POST "${base}/api/session" \
    --data "{\"userName\":\"$2\",\"password\":\"$3\"}"
}

ADMIN_JAR="${WORK_DIR}/admin.txt"
USER_JAR="${WORK_DIR}/user.txt"

echo "--- Administrator signs in ---"
[[ "$(sign_in "${ADMIN_JAR}" "${ADMIN_USERNAME}" "${ADMIN_PASSWORD}")" == "204" ]] \
  || fail "The seeded administrator could not sign in."

echo "--- Administrator creates a user ---"
token="$(csrf "${ADMIN_JAR}")"
status="$(curl -s -o /dev/null -w '%{http_code}' -c "${ADMIN_JAR}" -b "${ADMIN_JAR}" \
  -H 'Content-Type: application/json' -H "X-CSRF-TOKEN: ${token}" \
  -X POST "${base}/api/accounts" \
  --data "{\"userName\":\"${USER_USERNAME}\",\"password\":\"${USER_PASSWORD}\",\"role\":\"User\"}")"
[[ "${status}" == "201" ]] || fail "Creating the user returned ${status}; expected 201."

echo "--- The new user signs in ---"
[[ "$(sign_in "${USER_JAR}" "${USER_USERNAME}" "${USER_PASSWORD}")" == "204" ]] \
  || fail "The new user could not sign in."
curl -fsS -b "${USER_JAR}" "${base}/api/session" | grep -q '"role":"User"' \
  || fail "The new user's session did not report the User role."
status="$(curl -s -o /dev/null -w '%{http_code}' -b "${USER_JAR}" "${base}/api/accounts")"
[[ "${status}" == "403" ]] || fail "A regular user reached account management (${status})."

echo "--- The user uploads an image and it is processed ---"
# 24x16 JPEG with EXIF orientation 6: exercises libvips inside the container.
SAMPLE="${WORK_DIR}/sample.jpg"
base64 -d > "${SAMPLE}" <<'JPEG'
/9j/4QC8RXhpZgAASUkqAAgAAAAGABIBAwABAAAABgAAABoBBQABAAAAVgAAABsBBQABAAAAXgAAACgBAwABAAAAAgAAABMCAwABAAAAAQAAAGmHBAABAAAAZgAAAAAAAAA4YwAA6AMAADhjAADoAwAABgAAkAcABAAAADAyMTABkQcABAAAAAECAwAAoAcABAAAADAxMDABoAMAAQAAAP//AAACoAQAAQAAABgAAAADoAQAAQAAABAAAAAAAAAA/9sAQwANCQoLCggNCwoLDg4NDxMgFRMSEhMnHB4XIC4pMTAuKS0sMzpKPjM2RjcsLUBXQUZMTlJTUjI+WmFaUGBKUVJP/9sAQwEODg4TERMmFRUmTzUtNU9PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09P/8AAEQgAEAAYAwEiAAIRAQMRAf/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQECAwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/EAB8BAAMBAQEBAQEBAQEAAAAAAAABAgMEBQYHCAkKC//EALURAAIBAgQEAwQHBQQEAAECdwABAgMRBAUhMQYSQVEHYXETIjKBCBRCkaGxwQkjM1LwFWJy0QoWJDThJfEXGBkaJicoKSo1Njc4OTpDREVGR0hJSlNUVVZXWFlaY2RlZmdoaWpzdHV2d3h5eoKDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uLj5OXm5+jp6vLz9PX29/j5+v/aAAwDAQACEQMRAD8Ap0UUV6J88FFFFAH/2Q==
JPEG
token="$(csrf "${USER_JAR}")"
UPLOAD_BODY="${WORK_DIR}/upload.json"
status="$(curl -sS -o "${UPLOAD_BODY}" -w '%{http_code}' -c "${USER_JAR}" -b "${USER_JAR}" \
  -H "X-CSRF-TOKEN: ${token}" -H 'X-File-Name: smoke%20test.jpg' \
  -H 'Content-Type: application/octet-stream' \
  --data-binary "@${SAMPLE}" "${base}/api/images/uploads")"
[[ "${status}" == "202" ]] || fail "The upload returned ${status}; expected 202."
image_id="$(sed -n 's/.*"id":"\([^"]*\)".*/\1/p' "${UPLOAD_BODY}")"
[[ -n "${image_id}" ]] || fail "The upload response carried no image id."

image_status=""
for _ in $(seq 1 30); do
  image_status="$(curl -fsS -b "${USER_JAR}" "${base}/api/images/status?id=${image_id}" \
    | sed -n 's/.*"status":"\([^"]*\)".*/\1/p')"
  [[ "${image_status}" == "Processing" ]] || break
  sleep 1
done
[[ "${image_status}" == "Pending" ]] || fail "The image ended as '${image_status}'; expected Pending."
curl -fsS -b "${USER_JAR}" "${base}/api/images/status?id=${image_id}" | grep -q '"width":16,"height":24' \
  || fail "The EXIF orientation was not applied to the image size."
content_type="$(curl -fsS -o /dev/null -w '%{content_type}' -b "${USER_JAR}" "${base}/api/images/${image_id}/thumb")"
[[ "${content_type}" == "image/webp" ]] || fail "The thumbnail was served as '${content_type}'."
status="$(curl -s -o /dev/null -w '%{http_code}' -b "${ADMIN_JAR}" "${base}/api/images/${image_id}/thumb")"
[[ "${status}" == "404" ]] || fail "Another account reached the image (${status})."

# maintenance <args…>: runs a maintenance command in the running backend container.
maintenance() {
  compose exec -T backend dotnet Blackwing.Api.dll maintenance "$@"
}

echo "--- Backup: pg_dump and originals mirror ---"
maintenance backup || fail "The backup command failed."
# Container paths stay inside sh -c so Git Bash on Windows does not rewrite them.
compose exec -T backend sh -c 'test -s /data/backups/db/blackwing.dump' \
  || fail "The backup wrote no database dump."
compose exec -T backend sh -c 'find /data/backups/originals -name "*.jpg" | grep -q .' \
  || fail "The backup did not mirror the original."
compose exec -T backend sh -c 'test -s /data/backups/backup.json' \
  || fail "The backup wrote no summary."

echo "--- Derivative regeneration and orphan sweep ---"
compose exec -T backend sh -c 'rm -f /data/images/derivatives/*/*/*.thumb.webp'
maintenance regenerate-derivatives || fail "Regenerating derivatives failed."
compose exec -T backend sh -c 'find /data/images/derivatives -name "*.thumb.webp" | grep -q .' \
  || fail "The thumbnail was not regenerated."
maintenance sweep-orphans --dry-run || fail "The orphan sweep failed."

echo ""
echo "Smoke test passed."
