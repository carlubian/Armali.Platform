[CmdletBinding()]
param(
    # Existing account that receives the synthetic collection.
    [Parameter(Mandatory = $true)]
    [string]$UserName,
    [int]$Images = 50000,
    [int]$Tags = 2000,
    # Removes the seeded images and tags of the account instead of adding them.
    [switch]$Remove,
    # Times the gallery statements on the account's collection instead of seeding.
    [switch]$Benchmark
)

# Development and performance checks only: runs against the infra PostgreSQL
# (./scripts/infra-up.ps1). See docs/operations/gallery-performance.md.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$composeFile = Join-Path $root "deploy/compose/docker-compose.infra.yml"
$sqlRoot = Join-Path $PSScriptRoot "sql"

function Read-Sql([string]$Name) {
    Get-Content -Raw (Join-Path $sqlRoot $Name)
}

function Invoke-Psql([string]$Text, [string[]]$Variables) {
    $arguments = @("compose", "-f", $composeFile, "exec", "-T", "postgres",
        "psql", "-U", "blackwing", "-d", "blackwing", "-X", "-q")
    foreach ($variable in $Variables) { $arguments += @("-v", $variable) }
    # psql reads the script from stdin (the files are not inside the container).
    $Text | & docker @arguments
    if ($LASTEXITCODE -ne 0) { throw "psql failed with exit code $LASTEXITCODE." }
}

if ($Remove) {
    Invoke-Psql (Read-Sql "gallery-seed-remove.sql") @("user_name=$UserName")
    Write-Host "Removed the seeded gallery of $UserName."
}
elseif ($Benchmark) {
    # No filter, then the most used person, + place, + topic (psql \set values).
    $filters = @(
        @'
'''{}''::uuid[]'
'@,
        @'
'(''' :top3 '''::uuid[])[1:1]'
'@,
        @'
'(''' :top3 '''::uuid[])[1:2]'
'@,
        @'
'''' :top3 '''::uuid[]'
'@)
    $statements = Read-Sql "gallery-benchmark-statements.sql"
    $text = Read-Sql "gallery-benchmark.sql"
    foreach ($filter in $filters) {
        $text += "`n\set tags $filter`n$statements"
    }
    Invoke-Psql $text @("user_name=$UserName")
}
else {
    Invoke-Psql (Read-Sql "gallery-seed.sql") @("user_name=$UserName", "image_count=$Images", "tag_count=$Tags")
}
