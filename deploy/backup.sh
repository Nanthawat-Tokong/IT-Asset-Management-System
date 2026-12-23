#!/bin/sh
# Daily database backup. Runs in the "backup" container: one pg_dump (custom format) every day at BACKUP_HOUR
# (Thai time), plus one right away if there is none from today, and deletes dumps older than BACKUP_KEEP_DAYS.
# Uploaded photos and documents are in the database, so the dump has them too.
# The licence-key encryption keys are NOT in the database: keep a copy of deploy/.env somewhere safe as well.
#
# A failed dump is reported as failed and deletes nothing: old dumps are removed only after a new one is complete,
# so a run of failures can never leave the folder empty. The container healthcheck turns "unhealthy" when there is
# no dump from the last 26 hours.
set -eu
KEEP_DAYS="${BACKUP_KEEP_DAYS:-14}"
HOUR="$(printf '%02d' "${BACKUP_HOUR:-2}")"
# Dumps hold the whole database (password hashes, attachments): readable by this container's user only.
umask 077

dump() {
  until pg_isready -q; do sleep 5; done
  file="/backups/itasset-$(date +%Y%m%d-%H%M).dump"
  rm -f /backups/*.part
  if ! pg_dump -Fc -f "$file.part"; then
    rm -f "$file.part"
    echo "BACKUP FAILED at $(date '+%Y-%m-%d %H:%M'): pg_dump did not finish; no old backup was deleted" >&2
    return 1
  fi
  mv "$file.part" "$file"
  echo "backup written: $file ($(du -h "$file" | cut -f1))"
  find /backups \( -name 'itasset-*.dump' -o -name 'attachments-*.tar.gz' \) -mtime +"$KEEP_DAYS" -print -delete
}

ls /backups/itasset-"$(date +%Y%m%d)"-*.dump >/dev/null 2>&1 || dump || true
while true; do
  now=$(date +%s)
  next=$(date -d "$(date +%Y-%m-%d) $HOUR:00:00" +%s)
  [ "$next" -le "$now" ] && next=$((next + 86400))
  sleep $((next - now))
  dump || true
done
