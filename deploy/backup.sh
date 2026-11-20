#!/bin/sh
# Daily database backup. Runs in the "backup" container: one pg_dump (custom format) every day at BACKUP_HOUR
# (Thai time), plus one right away if there is none from today, and deletes dumps older than BACKUP_KEEP_DAYS.
# The licence-key encryption keys are NOT in the database: keep a copy of deploy/.env somewhere safe as well.
set -eu
KEEP_DAYS="${BACKUP_KEEP_DAYS:-14}"
HOUR="$(printf '%02d' "${BACKUP_HOUR:-2}")"

dump() {
  until pg_isready -q; do sleep 5; done
  file="/backups/itasset-$(date +%Y%m%d-%H%M).dump"
  pg_dump -Fc -f "$file.part" && mv "$file.part" "$file"
  echo "backup written: $file ($(du -h "$file" | cut -f1))"
  find /backups -name 'itasset-*.dump' -mtime +"$KEEP_DAYS" -print -delete
}

ls /backups/itasset-"$(date +%Y%m%d)"-*.dump >/dev/null 2>&1 || dump
while true; do
  now=$(date +%s)
  next=$(date -d "$(date +%Y-%m-%d) $HOUR:00:00" +%s)
  [ "$next" -le "$now" ] && next=$((next + 86400))
  sleep $((next - now))
  dump
done
