#!/usr/bin/env bash
# Starts the whole system for local development: Docker services, the API (5080) and the web app (5173).
# Logs and pids go to .dev/ . Stop everything with scripts/dev-down.sh (data volumes are kept).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
mkdir -p .dev
# macOS has no setsid: fall back to perl, which makes the process its own group leader too.
if command -v setsid >/dev/null 2>&1; then NEWSESSION=(setsid); else NEWSESSION=(perl -e 'use POSIX; POSIX::setsid(); exec @ARGV' --); fi
COMPOSE=(docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml)

wait_for() { # description, timeout seconds, command...
  local what="$1" limit="$2"; shift 2
  local i=0
  until "$@" >/dev/null 2>&1; do
    i=$((i + 1))
    if [ "$i" -ge "$limit" ]; then echo "Timed out waiting for $what" >&2; exit 1; fi
    sleep 1
  done
  echo "  $what: ready"
}
port_open() { (exec 3<>"/dev/tcp/127.0.0.1/$1") 2>/dev/null; }
http_up() { curl -s -o /dev/null --max-time 2 "$1"; }   # any HTTP answer (even 404) means the server is up

echo "[1/4] Starting Docker services (first run builds report-service, this can take a few minutes)"
# DEV_UP_NO_BUILD=1 skips the image build (use an already built report-service image).
if [ "${DEV_UP_NO_BUILD:-0}" = "1" ]; then "${COMPOSE[@]}" up -d; else "${COMPOSE[@]}" up -d --build; fi
echo "[2/4] Waiting for services"
wait_for "postgres" 120 bash -c "$(declare -f port_open); port_open 5433 && docker compose exec -T postgres pg_isready -U itasset -d itasset"
wait_for "report-service (127.0.0.1:8081)" 180 bash -c "$(declare -f http_up); http_up http://127.0.0.1:8081/"

echo "[3/4] Starting the API (http://localhost:5080)"
if [ -f .dev/api.pid ] && kill -0 "$(cat .dev/api.pid)" 2>/dev/null; then
  echo "  API already running (pid $(cat .dev/api.pid))"
else
  # The inner shell records its own pid, then execs: that pid is the leader of the new process group
  # (dev-down.sh kills the group so child processes die too).
  ASPNETCORE_ENVIRONMENT=Development "${NEWSESSION[@]}" bash -c 'echo $$ >"$0"; exec dotnet run --project backend/ItAsset.Api --launch-profile http' \
    "$ROOT/.dev/api.pid" >.dev/api.log 2>&1 &
fi
wait_for "API" 180 bash -c "$(declare -f http_up); http_up http://localhost:5080/api/v1/health"

echo "[4/4] Starting the web app (http://localhost:5173)"
if [ -f .dev/web.pid ] && kill -0 "$(cat .dev/web.pid)" 2>/dev/null; then
  echo "  Web already running (pid $(cat .dev/web.pid))"
else
  (cd frontend && { [ -d node_modules ] || npm ci; })
  (cd frontend && "${NEWSESSION[@]}" bash -c 'echo $$ >"$0"; exec npm run dev -- --host 127.0.0.1' "$ROOT/.dev/web.pid" >"$ROOT/.dev/web.log" 2>&1 &)
fi
wait_for "web" 60 bash -c "$(declare -f http_up); http_up http://localhost:5173/"

cat <<MSG

Everything is running.
  Web app        http://localhost:5173
  API / Swagger  http://localhost:5080/swagger
  MailHog        http://localhost:8025   (every email the system sends lands here)
  Grafana        http://localhost:3000
Development logins (sample data): admin / staff / user, password P@ssw0rd!  (development only)
Logs: .dev/api.log  .dev/web.log      Stop: scripts/dev-down.sh
MSG
