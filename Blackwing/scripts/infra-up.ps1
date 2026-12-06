[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$composeFile = Join-Path $root "deploy/compose/docker-compose.infra.yml"

# PostgreSQL for native backend development and tests, published on
# localhost:5433. Run the backend with ./scripts/backend-run.ps1.
& docker compose -f $composeFile up -d --wait
if ($LASTEXITCODE -ne 0) {
    throw "docker compose up failed with exit code $LASTEXITCODE."
}

Write-Host "PostgreSQL is available on localhost:5433 (user/password/database: blackwing)."
