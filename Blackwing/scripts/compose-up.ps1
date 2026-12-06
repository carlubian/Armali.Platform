[CmdletBinding()]
param(
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$composeDir = Join-Path $root "deploy/compose"
$baseFile = Join-Path $composeDir "docker-compose.yml"
$localFile = Join-Path $composeDir "docker-compose.local.yml"
$windowsFile = Join-Path $composeDir "docker-compose.windows.yml"
$envFile = Join-Path $composeDir ".env"
$exampleFile = Join-Path $composeDir ".env.example"

# Build (unless -NoBuild) and start the full local stack: PostgreSQL, backend,
# and the frontend (SPA + /api proxy). Browse to http://localhost:5526/.
if (-not (Test-Path $envFile)) {
    Copy-Item $exampleFile $envFile
    (Get-Content $envFile) `
        -replace '^BLACKWING_POSTGRES_PASSWORD=.*', "BLACKWING_POSTGRES_PASSWORD=blackwing-local-dev" `
        | Set-Content $envFile
    Write-Host "Created $envFile from the example with a local development password."
    Write-Host "Review it before any non-local use; never commit it."
}

$arguments = @("compose", "--env-file", $envFile, "-f", $baseFile, "-f", $localFile)
if ($IsWindows -or $env:OS -eq "Windows_NT") {
    $arguments += @("-f", $windowsFile)
}
$arguments += @("up", "-d", "--wait")
if (-not $NoBuild) {
    $arguments += "--build"
}

& docker @arguments
if ($LASTEXITCODE -ne 0) {
    throw "docker compose up failed with exit code $LASTEXITCODE."
}

Write-Host "Stack is up. Open http://localhost:5526/ (or your configured BLACKWING_HTTP_PORT)."
