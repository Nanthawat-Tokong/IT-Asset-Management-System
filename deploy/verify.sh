#!/usr/bin/env bash
# Checks a freshly installed production stack from outside, the way a browser reaches it.
# Usage: bash deploy/verify.sh https://itasset.example.go.th [admin-initial-password]
#   With the password (only before the first sign-in), it also signs in, sets a new password and renders a report.
#   VERIFY_INSECURE=1 accepts a certificate the machine does not trust (tls internal / localhost tests).
set -uo pipefail
BASE="${1:?usage: verify.sh <https://host[:port]> [admin initial password]}"
ADMIN_PASSWORD="${2:-}"
ADMIN_USER="${ADMIN_USER:-admin}"
K=(); [ "${VERIFY_INSECURE:-0}" = 1 ] && K=(-k)
FAILED=0
ok()   { echo "  PASS  $*"; }
fail() { echo "  FAIL  $*" >&2; FAILED=1; }
json() { python3 -c "import sys,json; d=json.load(sys.stdin); print($1)" | tr -d '\r'; }

echo "1. HTTPS and the web app"
code=$(curl -s "${K[@]}" -o /tmp/verify-index.html -w '%{http_code}' "$BASE/")
[ "$code" = 200 ] && grep -q '<div id="root">' /tmp/verify-index.html && ok "home page served over HTTPS" || fail "home page returned $code"
code2=$(curl -s "${K[@]}" -o /tmp/verify-route.html -w '%{http_code}' "$BASE/stock-counts")
[ "$code2" = 200 ] && grep -q '<div id="root">' /tmp/verify-route.html && ok "app routes fall back to index.html" || fail "/stock-counts returned $code2"
headers=$(curl -s "${K[@]}" -D - -o /dev/null "$BASE/")
for h in strict-transport-security x-content-type-options x-frame-options permissions-policy content-security-policy; do
  echo "$headers" | grep -qi "^$h:" && ok "header $h" || fail "missing header $h"
done
echo "$headers" | grep -qi '^server:' && fail "Server header is exposed" || ok "no Server header"
csp=$(echo "$headers" | grep -i '^content-security-policy:' | tr -d '\r')
for d in "default-src 'self'" "script-src 'self'" "object-src 'none'" "frame-ancestors 'none'"; do
  echo "$csp" | grep -qF "$d" && ok "CSP has $d" || fail "CSP lacks $d"
done

echo "2. API through the proxy"
health=$(curl -s "${K[@]}" "$BASE/api/v1/health")
[ "$(echo "$health" | json 'd["status"]' 2>/dev/null)" = ok ] && ok "API health: $health" || fail "API health: $health"
code=$(curl -s "${K[@]}" -o /dev/null -w '%{http_code}' "$BASE/api/v1/assets")
[ "$code" = 401 ] && ok "API refuses an anonymous request (401)" || fail "anonymous /assets returned $code"
# Only /api/* reaches the API, so /swagger is the web app's own page; Swagger UI must not appear anywhere.
curl -s "${K[@]}" "$BASE/swagger/index.html" "$BASE/api/v1/swagger/index.html" | grep -qi 'swagger-ui' \
  && fail "Swagger UI is reachable in production" || ok "Swagger UI is not published"

if [ -n "$ADMIN_PASSWORD" ]; then
  echo "3. First sign-in, password change and one report"
  login=$(curl -s "${K[@]}" -c /tmp/verify-cookies -X POST "$BASE/api/v1/auth/login" -H 'content-type: application/json' \
    -d "{\"username\":\"$ADMIN_USER\",\"password\":\"$ADMIN_PASSWORD\"}")
  TOKEN=$(echo "$login" | json 'd["accessToken"]' 2>/dev/null)
  [ -n "$TOKEN" ] && ok "signed in as $ADMIN_USER" || { fail "sign-in failed: $(echo "$login" | head -c 200)"; exit 1; }
  NEW_PASSWORD="$(LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c 20)"
  code=$(curl -s "${K[@]}" -o /dev/null -w '%{http_code}' -X POST "$BASE/api/v1/auth/change-password" \
    -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
    -d "{\"currentPassword\":\"$ADMIN_PASSWORD\",\"newPassword\":\"$NEW_PASSWORD\"}")
  [ "$code" = 200 ] || [ "$code" = 204 ] && ok "password changed (new password: $NEW_PASSWORD, write it down)" || fail "change-password returned $code"
  TOKEN=$(curl -s "${K[@]}" -X POST "$BASE/api/v1/auth/login" -H 'content-type: application/json' \
    -d "{\"username\":\"$ADMIN_USER\",\"password\":\"$NEW_PASSWORD\"}" | json 'd["accessToken"]' 2>/dev/null)
  code=$(curl -s "${K[@]}" -o /tmp/verify-report.pdf -w '%{http_code}' -H "authorization: Bearer $TOKEN" "$BASE/api/v1/reports/asset-register?format=pdf")
  [ "$code" = 200 ] && head -c 4 /tmp/verify-report.pdf | grep -q '%PDF' && ok "report-service renders a PDF as report_ro" || fail "report returned $code: $(head -c 200 /tmp/verify-report.pdf)"
fi

echo
[ "$FAILED" = 0 ] && echo "VERIFY PASSED" || { echo "VERIFY FAILED" >&2; exit 1; }
