#!/usr/bin/env bash
# Stops the API, the web app and the Docker services. Data volumes are kept (no `down -v`).
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
for name in web api; do
  f=".dev/$name.pid"
  if [ -f "$f" ]; then
    pid="$(cat "$f")"
    # The pid is a session leader (setsid): signal its whole process group.
    kill -- "-$pid" 2>/dev/null || kill "$pid" 2>/dev/null || true
    rm -f "$f"
    echo "stopped $name"
  fi
done
docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml down
