# Starts the whole system for local development: Docker services, the API (5080) and the web app (5173).
# Windows PowerShell 5.1 compatible. Logs and pids go to .dev\ . Stop with scripts\dev-down.ps1.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
New-Item -ItemType Directory -Force -Path '.dev' | Out-Null
$compose = @('compose', '-f', 'docker-compose.yml', '-f', 'docker-compose.dev-ports.yml')

function Test-PortOpen([int]$Port) {
    $c = New-Object System.Net.Sockets.TcpClient
    try { $c.Connect('127.0.0.1', $Port); return $true } catch { return $false } finally { $c.Close() }
}
function Test-HttpUp([string]$Url) {
    # Any HTTP answer (even 401/404) means the server is up; only a connection failure means it is not.
    try { Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 3 | Out-Null; return $true }
    catch { return ($null -ne $_.Exception.Response) }
}
function Wait-For([string]$What, [int]$Seconds, [scriptblock]$Check) {
    for ($i = 0; $i -lt $Seconds; $i++) {
        if (& $Check) { Write-Host "  ${What}: ready"; return }
        Start-Sleep -Seconds 1
    }
    throw "Timed out waiting for $What"
}
function Test-Running([string]$PidFile) {
    if (-not (Test-Path $PidFile)) { return $false }
    return [bool](Get-Process -Id ([int](Get-Content $PidFile)) -ErrorAction SilentlyContinue)
}

Write-Host '[1/4] Starting Docker services (first run builds report-service, this can take a few minutes)'
& docker @compose up -d --build
if ($LASTEXITCODE -ne 0) { throw 'docker compose failed. Is Docker Desktop running?' }

Write-Host '[2/4] Waiting for services'
Wait-For 'postgres' 120 {
    try {
        & cmd.exe /c 'docker compose exec -T postgres pg_isready -U itasset -d itasset >nul 2>&1'
        $LASTEXITCODE -eq 0
    } catch { $false }
}
Wait-For 'report-service (127.0.0.1:8081)' 180 { Test-HttpUp 'http://127.0.0.1:8081/' }

Write-Host '[3/4] Starting the API (http://localhost:5080)'
if (Test-Running '.dev\api.pid') { Write-Host '  API already running' }
else {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $api = Start-Process -FilePath 'dotnet' -ArgumentList 'run', '--project', 'backend/ItAsset.Api', '--launch-profile', 'http' `
        -WorkingDirectory $root -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput '.dev\api.log' -RedirectStandardError '.dev\api.err.log'
    Set-Content -Path '.dev\api.pid' -Value $api.Id
}
Wait-For 'API' 180 { Test-HttpUp 'http://localhost:5080/api/v1/health' }

Write-Host '[4/4] Starting the web app (http://localhost:5173)'
if (Test-Running '.dev\web.pid') { Write-Host '  Web already running' }
else {
    Push-Location (Join-Path $root 'frontend')
    # npm.cmd, not the npm.ps1 shim: the shim mangles arguments when called from Windows PowerShell.
    if (-not (Test-Path 'node_modules')) { & npm.cmd ci; if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' } }
    Pop-Location
    $web = Start-Process -FilePath 'npm.cmd' -ArgumentList 'run', 'dev', '--', '--host', '127.0.0.1' `
        -WorkingDirectory (Join-Path $root 'frontend') -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput '.dev\web.log' -RedirectStandardError '.dev\web.err.log'
    Set-Content -Path '.dev\web.pid' -Value $web.Id
}
Wait-For 'web' 60 { Test-HttpUp 'http://localhost:5173/' }

Write-Host ''
Write-Host 'Everything is running.'
Write-Host '  Web app        http://localhost:5173'
Write-Host '  API / Swagger  http://localhost:5080/swagger'
Write-Host '  MailHog        http://localhost:8025   (every email the system sends lands here)'
Write-Host '  Grafana        http://localhost:3000'
Write-Host 'Development logins (sample data): admin / staff / user, password P@ssw0rd!  (development only)'
Write-Host 'Logs: .dev\api.log  .dev\web.log      Stop: scripts\dev-down.ps1'
