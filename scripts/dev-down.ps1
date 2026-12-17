# Stops the API, the web app and the Docker services. Data volumes are kept (no `down -v`).
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
foreach ($name in 'web', 'api') {
    $f = ".dev\$name.pid"
    if (Test-Path $f) {
        $p = [int](Get-Content $f)
        # /T kills the whole process tree (npm and dotnet start child processes).
        & taskkill.exe /PID $p /T /F *> $null
        Remove-Item $f -Force
        Write-Host "stopped $name"
    }
}
& docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml down
