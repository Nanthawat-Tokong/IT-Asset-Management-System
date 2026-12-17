# Creates deploy\.env from .env.example with fresh random secrets (Windows PowerShell 5.1). Refuses to overwrite
# an existing .env: replacing LICENSE_KEY_1 would make every stored licence key unreadable.
# Usage: powershell -ExecutionPolicy Bypass -File deploy\new-env.ps1 itasset.example.go.th
param([Parameter(Mandatory = $true)][string]$SiteAddress)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path .env) { throw '.env already exists: edit it by hand (never regenerate LICENSE_KEY_1).' }

$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
function New-Bytes([int]$Count) { $b = New-Object byte[] $Count; $rng.GetBytes($b); return $b }
function New-Alnum([int]$Length) {
    $chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
    -join ((New-Bytes ($Length * 2)) | Where-Object { $_ -lt 248 } | Select-Object -First $Length | ForEach-Object { $chars[$_ % 62] })
}

$values = @{
    SITE_ADDRESS           = $SiteAddress
    PUBLIC_URL             = "https://$SiteAddress"
    POSTGRES_PASSWORD      = New-Alnum 32
    REPORT_DB_PASSWORD     = New-Alnum 32
    REPORT_TOKEN           = New-Alnum 48
    JWT_SIGNING_KEY        = New-Alnum 64
    LICENSE_KEY_1          = [Convert]::ToBase64String((New-Bytes 32))
    ADMIN_INITIAL_PASSWORD = New-Alnum 20
}
$lines = Get-Content .env.example | ForEach-Object {
    $key = ($_ -split '=', 2)[0]
    if ($values.ContainsKey($key)) { "$key=$($values[$key])" } else { $_ }
}
# UTF-8 without BOM and LF endings, as docker compose reads it on Linux servers too.
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot '.env'), (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding $false))
Write-Host "Created deploy\.env for https://$SiteAddress"
Write-Host "First sign-in: admin / $($values.ADMIN_INITIAL_PASSWORD)"
Write-Host 'Copy deploy\.env somewhere safe now: it is the only place the licence-key encryption key exists.'
