# Backs up a development database, restores it under another name and records that the copy matches.
# The manifest it writes is what `license-keys migrate` asks for. See docs/runbooks/license-key-encryption.md.
param(
    [string]$Database = 'itasset',
    [string]$OutputDirectory = 'backups'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$env:Path = "C:\Program Files\dotnet;$env:Path"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=$Database;Username=itasset;Password=itasset_dev"

$restoredDatabase = "${Database}_restore_check"
$restored = "Host=localhost;Port=5432;Database=$restoredDatabase;Username=itasset;Password=itasset_dev"
$name = "$Database-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$containerFile = "/tmp/$name.dump"

function Invoke-Checked {
    param([string]$Step, [scriptblock]$Command)
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit code $LASTEXITCODE)." }
}

function Invoke-LicenseKeys {
    param([string[]]$Arguments)
    Invoke-Checked "license-keys $($Arguments[0])" { dotnet run --project backend/ItAsset.Api --no-launch-profile -- license-keys @Arguments }
}

function Invoke-Psql {
    param([string]$Sql)
    Invoke-Checked 'psql' { docker compose exec -T postgres psql -q -U itasset -d postgres -c $Sql }
}

Push-Location $root
try {
    New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
    $dump = Join-Path $OutputDirectory "$name.dump"
    $manifest = Join-Path $OutputDirectory "$name.verified.json"

    # Starting the command also brings the database schema up to date, so the backup includes it.
    Invoke-LicenseKeys @('status')

    Invoke-Checked 'pg_dump' { docker compose exec -T postgres pg_dump -U itasset -d $Database -Fc -f $containerFile }
    Invoke-Checked 'copy backup' { docker compose cp "postgres:$containerFile" $dump }

    Invoke-Psql "DROP DATABASE IF EXISTS $restoredDatabase WITH (FORCE)"
    Invoke-Psql "CREATE DATABASE $restoredDatabase"
    Invoke-Checked 'pg_restore' { docker compose exec -T postgres pg_restore -U itasset -d $restoredDatabase --no-owner $containerFile }

    Invoke-LicenseKeys @('check-restore', '--restored', $restored, '--manifest', $manifest)
    Write-Output "Backup: $dump"
    Write-Output "Restore check: $manifest"
}
finally {
    docker compose exec -T postgres psql -q -U itasset -d postgres -c "DROP DATABASE IF EXISTS $restoredDatabase WITH (FORCE)" | Out-Null
    docker compose exec -T postgres rm -f $containerFile | Out-Null
    Pop-Location
}
