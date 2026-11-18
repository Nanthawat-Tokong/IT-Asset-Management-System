# Runs every automated test (backend needs Docker Desktop). Exits non-zero if any suite fails.
$root = Split-Path -Parent $PSScriptRoot

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }

& $dotnet test (Join-Path $root 'backend/ItAsset.slnx')
$backend = $LASTEXITCODE

# npm.cmd, not the npm.ps1 shim: the shim mangles arguments when called from Windows PowerShell.
Push-Location (Join-Path $root 'frontend')
& npm.cmd run test -- --run
$frontend = $LASTEXITCODE
Pop-Location

if ($backend -ne 0 -or $frontend -ne 0) {
    Write-Host "Tests failed (backend exit $backend, frontend exit $frontend)" -ForegroundColor Red
    exit 1
}

Write-Host 'All tests passed' -ForegroundColor Green
exit 0
