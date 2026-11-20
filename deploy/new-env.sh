#!/usr/bin/env bash
# Creates deploy/.env from .env.example with fresh random secrets. Refuses to overwrite an existing .env:
# replacing LICENSE_KEY_1 would make every stored licence key unreadable.
# Usage: bash deploy/new-env.sh itasset.example.go.th
set -euo pipefail
cd "$(dirname "$0")"
[ -e .env ] && { echo ".env already exists: edit it by hand (never regenerate LICENSE_KEY_1)." >&2; exit 1; }
SITE="${1:?usage: new-env.sh <host name users type, e.g. itasset.example.go.th>}"

alnum() { LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c "$1"; }
b64() { head -c "$1" /dev/urandom | base64 | tr -d '\n'; }

sed -e "s|^SITE_ADDRESS=.*|SITE_ADDRESS=$SITE|" \
    -e "s|^PUBLIC_URL=.*|PUBLIC_URL=https://$SITE|" \
    -e "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(alnum 32)|" \
    -e "s|^REPORT_DB_PASSWORD=.*|REPORT_DB_PASSWORD=$(alnum 32)|" \
    -e "s|^REPORT_TOKEN=.*|REPORT_TOKEN=$(alnum 48)|" \
    -e "s|^JWT_SIGNING_KEY=.*|JWT_SIGNING_KEY=$(alnum 64)|" \
    -e "s|^LICENSE_KEY_1=.*|LICENSE_KEY_1=$(b64 32)|" \
    -e "s|^ADMIN_INITIAL_PASSWORD=.*|ADMIN_INITIAL_PASSWORD=$(alnum 20)|" \
    .env.example > .env
chmod 600 .env
echo "Created deploy/.env for https://$SITE"
echo "First sign-in: $(grep '^ADMIN_USERNAME=' .env | cut -d= -f2) / $(grep '^ADMIN_INITIAL_PASSWORD=' .env | cut -d= -f2)"
echo "Copy deploy/.env somewhere safe now: it is the only place the licence-key encryption key exists."
