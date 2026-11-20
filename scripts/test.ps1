# Runs every automated test (backend and report-service need Docker Desktop). Exits non-zero if any suite fails.
# Stop the API first (scripts\dev-down.ps1 or Ctrl+C): a running API locks the DLLs the backend build replaces.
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

# report-service JUnit runs in a Maven container, so no local Java is needed. Testcontainers inside it starts
# PostgreSQL through the Docker Desktop socket and reaches the mapped port via host.docker.internal.
# The whole repository is mounted because the tests read docker/postgres/init/01-report-role.sql.
& docker run --rm `
    -v //var/run/docker.sock:/var/run/docker.sock `
    -v "${root}:/repo" -w /repo/report-service `
    -v itasset-m2:/root/.m2 `
    -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -e TESTCONTAINERS_RYUK_DISABLED=true `
    maven:3.9-eclipse-temurin-21 mvn -q -B test
$reports = $LASTEXITCODE

if ($backend -ne 0 -or $frontend -ne 0 -or $reports -ne 0) {
    Write-Host "Tests failed (backend exit $backend, frontend exit $frontend, report-service exit $reports)" -ForegroundColor Red
    exit 1
}

Write-Host 'All tests passed' -ForegroundColor Green
exit 0
