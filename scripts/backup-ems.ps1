param(
    [ValidateSet("sqlite", "postgres", "postgresql")]
    [string]$Provider = $(if ($env:DATABASE_PROVIDER) { $env:DATABASE_PROVIDER.ToLowerInvariant() } else { "sqlite" }),
    [string]$OutputDir = ".\backups",
    [string]$ComposeFile = "docker-compose.yml"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir | Out-Null
}

$timestamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd_HHmmssZ")

function Write-Sha256File {
    param([string]$TargetPath)
    $hash = (Get-FileHash -Path $TargetPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $leaf = Split-Path -Path $TargetPath -Leaf
    "$hash  $leaf" | Set-Content -Path "$TargetPath.sha256" -Encoding Ascii
}

if ($Provider -eq "sqlite") {
    $backupFile = Join-Path $OutputDir "ems-sqlite-$timestamp.db"
    $apiCid = (& docker compose -f $ComposeFile ps -q api).Trim()
    if ([string]::IsNullOrWhiteSpace($apiCid)) {
        throw "'api' container is not running. Start the compose stack first."
    }

    & docker compose -f $ComposeFile cp "api:/app/data/ems.db" $backupFile
    if ($LASTEXITCODE -ne 0) { throw "Failed to copy SQLite database from api container." }
    Write-Sha256File -TargetPath $backupFile
    Write-Host "SQLite backup written to: $backupFile"
}
else {
    $backupFile = Join-Path $OutputDir "ems-postgres-$timestamp.dump"
    $pgUser = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { "ems" }
    $pgDb = if ($env:POSTGRES_DB) { $env:POSTGRES_DB } else { "ems" }

    $pgCid = (& docker compose -f $ComposeFile --profile postgres ps -q postgres).Trim()
    if ([string]::IsNullOrWhiteSpace($pgCid)) {
        throw "'postgres' container is not running under --profile postgres."
    }

    cmd /c "docker compose -f `"$ComposeFile`" --profile postgres exec -T postgres pg_dump -U $pgUser -d $pgDb -Fc --no-owner --no-privileges > `"$backupFile`""
    if ($LASTEXITCODE -ne 0) { throw "Failed to run pg_dump inside postgres container." }
    Write-Sha256File -TargetPath $backupFile
    Write-Host "PostgreSQL backup written to: $backupFile"
}
