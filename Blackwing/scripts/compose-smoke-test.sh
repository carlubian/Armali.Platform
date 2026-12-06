#!/usr/bin/env bash
#
# Build and start the full Blackwing stack in an isolated Compose project,
# verify routing, readiness, and the Phase 0 flow through the public port
# (administrator signs in, creates a user, the user signs in), then tear down.
#
# Requirements: Docker with the Compose plugin, curl.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
COMPOSE_DIR="${SCRIPT_DIR}/../deploy/compose"
PROJECT="blackwing-smoke"
HTTP_PORT="${BLACKWING_SMOKE_HTTP_PORT:-15526}"

WORK_DIR="$(mktemp -d)"
mkdir -p "${WORK_DIR}/postgres" "${WORK_DIR}/images" "${WORK_DIR}/dataprotection-keys"
# The backend runs as UID 5526. These directories hold disposable data, so let
# that identity write without privileged ownership changes on the runner.
chmod 0777 "${WORK_DIR}/images" "${WORK_DIR}/dataprotection-keys"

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

echo ""
echo "Smoke test passed."
