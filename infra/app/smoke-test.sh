#!/usr/bin/env bash
# Smoke test del entorno desplegado: todos los /health deben responder 200.
#   infra/app/smoke-test.sh [URL_GATEWAY] [URL_WEBAPP]
# Reintenta durante ~2 minutos porque los servicios tardan unos segundos en
# arrancar y en conectar con SQL Server.
set -uo pipefail
GATEWAY="${1:-http://localhost:5000}"
WEBAPP="${2:-http://localhost:3000}"
ATTEMPTS="${SMOKE_ATTEMPTS:-24}"
SLEEP="${SMOKE_SLEEP:-5}"

endpoints=(
  "$GATEWAY/health"
  "$GATEWAY/health/booking"
  "$GATEWAY/health/space"
  "$GATEWAY/health/identity"
  "$GATEWAY/health/audit"
  "$WEBAPP/health"
)

failed=0
summary="| Endpoint | HTTP | Resultado |\n|---|---|---|\n"
for url in "${endpoints[@]}"; do
  code=000
  for ((i = 1; i <= ATTEMPTS; i++)); do
    code=$(curl -s -o /dev/null -w '%{http_code}' --max-time 5 "$url" || true)
    [ "$code" = "200" ] && break
    sleep "$SLEEP"
  done
  if [ "$code" = "200" ]; then
    echo "OK    $code  $url"; summary+="| \`$url\` | $code | ✅ |\n"
  else
    echo "FALLO $code  $url"; summary+="| \`$url\` | $code | ❌ |\n"; failed=1
  fi
done

if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  { echo "### Smoke test"; echo -e "$summary"; } >> "$GITHUB_STEP_SUMMARY"
fi
exit $failed
