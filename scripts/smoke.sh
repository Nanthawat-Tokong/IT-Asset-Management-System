#!/usr/bin/env bash
# End-to-end check of a running system (start it with scripts/dev-up.sh). Needs: bash, curl, python3.
# Covers: login, an asset movement, the REAL API -> report-service path (token, parameter format, all 8 reports
# as PDF), one stock-count round, and (unless --no-mail) a notification email reaching MailHog.
# Exits non-zero at the first failure.
set -uo pipefail
API="${API:-http://localhost:5080/api/v1}"
REPORT_DIRECT="${REPORT_DIRECT:-http://127.0.0.1:8081}"
REPORT_TOKEN="${REPORT_TOKEN:-dev-report-token-change-me}"
MAILHOG="${MAILHOG:-http://localhost:8025}"
PASSWORD="${SMOKE_PASSWORD:-P@ssw0rd!}"
CHECK_MAIL=1; [ "${1:-}" = "--no-mail" ] && CHECK_MAIL=0
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
FAILED=0

ok()   { echo "  PASS  $*"; }
fail() { echo "  FAIL  $*" >&2; FAILED=1; }
# tr: Python on Windows prints CRLF, and "$(...)" keeps the "\r", which breaks ids sent back in JSON bodies.
json() { python3 -c "import sys,json; d=json.load(sys.stdin); print($1)" | tr -d '\r'; }   # json 'd["x"]' < file-or-pipe

login() { curl -s -X POST "$API/auth/login" -H 'content-type: application/json' \
  -d "{\"username\":\"$1\",\"password\":\"$PASSWORD\"}" | json 'd["accessToken"]'; }
get()  { curl -s -H "authorization: Bearer $TOKEN" "$API$1"; }
post() { local body="${2:-}"; [ -n "$body" ] || body='{}'
  curl -s -w '\n%{http_code}' -X POST -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' -d "$body" "$API$1"; }

echo "1. Login"
TOKEN="$(login admin)" || true
[ -n "${TOKEN:-}" ] && ok "admin logged in" || { fail "admin login (is the dev data seeded? password $PASSWORD)"; exit 1; }

echo "2. Asset movement (assign a spare asset to the sample user)"
ASSET_JSON="$(get '/assets?pageSize=100')"
read -r SPARE_ID SPARE_CODE < <(echo "$ASSET_JSON" | python3 -c "
import sys,json
items=json.load(sys.stdin)['items']
a=[x for x in items if x['status'].upper() in ('SPARE','IN_STOCK')]
print(a[0]['id'] + ' ' + a[0]['assetCode'] if a else 'NONE NONE')" | tr -d '\r')
HOLDER="$(get '/users?pageSize=100' | json '[u["id"] for u in d["items"] if u["username"]=="user"][0]')"
if [ "$SPARE_ID" = NONE ]; then fail "no spare asset in the sample data"; else
  RES="$(post "/assets/$SPARE_ID/assign" "{\"holderId\":\"$HOLDER\",\"note\":\"smoke test\"}")"
  [ "$(echo "$RES" | tail -1)" = 200 ] && ok "$SPARE_CODE assigned" || fail "assign returned $(echo "$RES" | tail -1): $(echo "$RES" | head -1 | cut -c1-200)"
fi

echo "3. report-service directly (token and parameter format)"
CODE="$(curl -s -o /dev/null -w '%{http_code}' -X POST "$REPORT_DIRECT/render" -H 'content-type: application/json' -d '{"report":"expiring","format":"pdf","params":{"days":"30"}}')"
[ "$CODE" = 401 ] || [ "$CODE" = 403 ] && ok "request without the token is refused ($CODE)" || fail "request without the token returned $CODE"
curl -s -o "$TMP/direct.pdf" -X POST "$REPORT_DIRECT/render" -H 'content-type: application/json' -H "X-Report-Token: $REPORT_TOKEN" \
  -d '{"report":"expiring","format":"pdf","params":{"days":"30"}}'
head -c 4 "$TMP/direct.pdf" | grep -q '%PDF' && ok "direct render with the token returns a PDF" || fail "direct render did not return a PDF"

echo "4. All reports through the API (API -> report-service -> PostgreSQL as report_ro)"
ASSET_ID="${SPARE_ID:-$(echo "$ASSET_JSON" | json 'd["items"][0]["id"]')}"
FY="$(date -u +%Y)"   # the API takes the fiscal year in the Gregorian calendar
report() { # key query
  local file="$TMP/$1.pdf" code
  code="$(curl -s -o "$file" -w '%{http_code}' -H "authorization: Bearer $TOKEN" "$API/reports/$1?format=pdf&$2")"
  if [ "$code" = 200 ] && head -c 4 "$file" | grep -q '%PDF' && [ "$(wc -c <"$file")" -gt 1000 ]; then ok "$1 ($(wc -c <"$file") bytes)"
  else fail "$1 returned $code: $(head -c 200 "$file")"; fi
}
report asset-register ""
report asset-ledger "assetId=$ASSET_ID"
report depreciation-summary "fiscalYear=$FY"
report expiring "days=90"
report repair-history ""
report disposals ""
report qr-labels "assetIds=$ASSET_ID"

echo "5. Stock count round (open, scan, close, report)"
LOC="$(get '/locations?pageSize=1' | json 'd["items"][0]["id"]')"
OPEN="$(post '/stock-counts' '{"name":"smoke test"}')"
if [ "$(echo "$OPEN" | tail -1)" = 200 ] || [ "$(echo "$OPEN" | tail -1)" = 201 ]; then
  COUNT_ID="$(echo "$OPEN" | head -1 | json 'd["id"]')"; ok "round opened"
  S="$(post "/stock-counts/$COUNT_ID/scans" "{\"text\":\"${SPARE_CODE:-X}\",\"locationId\":\"$LOC\"}")"
  [ "$(echo "$S" | tail -1)" = 200 ] && ok "scan: $(echo "$S" | head -1 | json 'd["outcome"]')" || fail "scan returned $(echo "$S" | tail -1)"
  C="$(post "/stock-counts/$COUNT_ID/close")"
  [ "$(echo "$C" | tail -1)" = 200 ] && ok "round closed" || fail "close returned $(echo "$C" | tail -1)"
  report stock-count-result "stockCountId=$COUNT_ID"
else
  fail "open round returned $(echo "$OPEN" | tail -1): $(echo "$OPEN" | head -1 | cut -c1-200) (a round may already be open: close it first)"
fi

if [ "$CHECK_MAIL" = 1 ]; then
  echo "6. Today's alert digest in MailHog (waits up to 90 s; the API sends a missed daily run when it starts)"
  # Only mail created today (Thai date) counts: older messages in MailHog prove nothing about this run.
  TODAY_MAIL='sum(1 for m in d["items"] if (__import__("datetime").datetime.fromisoformat(m["Created"][:19]) + __import__("datetime").timedelta(hours=7)).date() == (__import__("datetime").datetime.utcnow() + __import__("datetime").timedelta(hours=7)).date())'
  for _ in $(seq 1 45); do
    N="$(curl -s "$MAILHOG/api/v2/messages" | json "$TODAY_MAIL" 2>/dev/null || echo 0)"
    [ "${N:-0}" -gt 0 ] && break; sleep 2
  done
  [ "${N:-0}" -gt 0 ] && ok "MailHog holds $N message(s) from today" \
    || fail "no email from today in MailHog (the daily run may have found nothing to report: check the API log)"
fi

echo
[ "$FAILED" = 0 ] && echo "SMOKE TEST PASSED" || { echo "SMOKE TEST FAILED" >&2; exit 1; }
