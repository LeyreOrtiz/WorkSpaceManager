#!/usr/bin/env bash
# Monitor de disponibilidad de WorkSpaceManager con alta de incidentes en Jira.
#
# Cada INTERVAL segundos comprueba los /health de TARGETS.
#  - Tras FAIL_THRESHOLD comprobaciones fallidas seguidas, abre un issue de
#    tipo Incident en el proyecto JIRA_PROJECT (si no hay ya uno abierto).
#  - Tras RECOVER_THRESHOLD comprobaciones correctas seguidas, comenta la
#    duración de la caída y pasa el incidente a Done (fecha de resolución).
# DevLake lee esos issues: fecha de creación = inicio del incidente y fecha
# de resolución = fin (MTTR), y los asocia al último despliegue (CFR).
#
# Sin credenciales de Jira funciona en modo DRY_RUN (solo escribe en el log).
set -uo pipefail

TARGETS="${TARGETS:-http://host.docker.internal:5000/health http://host.docker.internal:5000/health/booking}"
INTERVAL="${INTERVAL:-30}"
TIMEOUT="${TIMEOUT:-5}"
FAIL_THRESHOLD="${FAIL_THRESHOLD:-2}"
RECOVER_THRESHOLD="${RECOVER_THRESHOLD:-2}"
JIRA_BASE_URL="${JIRA_BASE_URL%/}"
JIRA_PROJECT="${JIRA_PROJECT:-WSM}"
JIRA_ISSUE_TYPE="${JIRA_ISSUE_TYPE:-Incident}"
JIRA_LABEL="${JIRA_LABEL:-monitor-wsm}"
JIRA_DONE_REGEX="${JIRA_DONE_REGEX:-^(done|hecho|finalizad[oa]|listo|resuelt[oa]|closed|resolved)$}"
STATE_FILE="${STATE_FILE:-/state/incident}"

if [ -n "$JIRA_BASE_URL" ] && [ -n "${JIRA_EMAIL:-}" ] && [ -n "${JIRA_API_TOKEN:-}" ]; then
  DRY_RUN="${DRY_RUN:-false}"
else
  DRY_RUN=true
fi

log() { echo "$(date -u +%FT%TZ) $*"; }

jira() { # método ruta [json]
  local method="$1" path="$2" body="${3:-}"
  curl -sS --fail-with-body --max-time 20 -X "$method" \
    -u "$JIRA_EMAIL:$JIRA_API_TOKEN" \
    -H 'Accept: application/json' -H 'Content-Type: application/json' \
    ${body:+--data "$body"} "$JIRA_BASE_URL$path"
}

# Texto plano -> Atlassian Document Format (un párrafo por línea)
adf() { jq -Rn '{type:"doc",version:1,content:[inputs | select(length>0) | {type:"paragraph",content:[{type:"text",text:.}]}]}'; }

find_open_incident() {
  local jql="project = \"$JIRA_PROJECT\" AND issuetype = \"$JIRA_ISSUE_TYPE\" AND labels = \"$JIRA_LABEL\" AND statusCategory != Done ORDER BY created DESC"
  jira GET "/rest/api/3/search/jql?maxResults=1&fields=summary&jql=$(jq -rn --arg q "$jql" '$q|@uri')" \
    | jq -r '.issues[0].key // empty'
}

open_incident() { # detalle
  local detail="$1" summary desc body key
  summary="Caída de producción: /health no responde ($(date -u '+%Y-%m-%d %H:%M') UTC)"
  desc=$(printf '%s\n' \
    "El monitor de disponibilidad ha detectado $FAIL_THRESHOLD comprobaciones fallidas seguidas." \
    "Inicio detectado: $DOWN_SINCE" \
    "Comprobaciones:" "$detail" \
    "Se cerrará automáticamente cuando /health vuelva a responder 200." | adf)
  if [ "$DRY_RUN" = true ]; then log "[DRY_RUN] Abriría incidente: $summary"; echo "DRY-RUN" > "$STATE_FILE"; return; fi

  key=$(find_open_incident) || key=""
  if [ -n "$key" ]; then log "Ya hay un incidente abierto: $key"; echo "$key" > "$STATE_FILE"; return; fi

  body=$(jq -n --arg p "$JIRA_PROJECT" --arg t "$JIRA_ISSUE_TYPE" --arg s "$summary" \
               --arg l "$JIRA_LABEL" --argjson d "$desc" \
    '{fields:{project:{key:$p},issuetype:{name:$t},summary:$s,description:$d,labels:[$l]}}')
  if key=$(jira POST /rest/api/3/issue "$body" | jq -r '.key // empty') && [ -n "$key" ]; then
    log "Incidente abierto en Jira: $key"; echo "$key" > "$STATE_FILE"
  else
    log "ERROR al crear el incidente en Jira (se reintentará en la siguiente comprobación)"
  fi
}

close_incident() {
  local key minutes comment tid
  key=$(cat "$STATE_FILE" 2>/dev/null || true)
  minutes=$(( ( $(date -u +%s) - $(date -u -d "$DOWN_SINCE" +%s) ) / 60 ))
  if [ "$DRY_RUN" = true ]; then log "[DRY_RUN] Cerraría el incidente (caída de ~$minutes min)"; rm -f "$STATE_FILE"; return; fi
  [ -z "$key" ] && key=$(find_open_incident)
  if [ -z "$key" ]; then log "Servicio recuperado; no hay incidente abierto"; rm -f "$STATE_FILE"; return; fi

  comment=$(printf '%s\n' "Servicio recuperado: /health responde 200 desde $(date -u +%FT%TZ)." \
                          "Duración aproximada de la caída: $minutes min." | adf)
  jira POST "/rest/api/3/issue/$key/comment" "$(jq -n --argjson b "$comment" '{body:$b}')" >/dev/null \
    || log "AVISO: no se pudo comentar $key"
  tid=$(jira GET "/rest/api/3/issue/$key/transitions" \
        | jq -r --arg re "$JIRA_DONE_REGEX" \
          '[.transitions[] | select((.to.statusCategory.key=="done") or (.name|ascii_downcase|test($re)))][0].id // empty')
  if [ -n "$tid" ] && jira POST "/rest/api/3/issue/$key/transitions" "$(jq -n --arg id "$tid" '{transition:{id:$id}}')" >/dev/null; then
    log "Incidente $key resuelto tras ~$minutes min"; rm -f "$STATE_FILE"
  else
    log "ERROR: no se pudo pasar $key a Done (se reintentará)"
  fi
}

check_all() { # imprime el detalle y devuelve 0 si todo OK
  local ok=0 url code
  for url in $TARGETS; do
    code=$(curl -s -o /dev/null -w '%{http_code}' --max-time "$TIMEOUT" "$url" || true)
    echo "$url -> HTTP $code"
    [ "$code" = "200" ] || ok=1
  done
  return $ok
}

mkdir -p "$(dirname "$STATE_FILE")"
fails=0; oks=0; DOWN_SINCE=""
[ -s "$STATE_FILE" ] && DOWN_SINCE=$(date -u -r "$STATE_FILE" +%FT%TZ)
log "Monitor iniciado · cada ${INTERVAL}s · objetivos: $TARGETS · Jira: ${JIRA_BASE_URL:-(no)} · DRY_RUN=$DRY_RUN"

while true; do
  if detail=$(check_all); then
    fails=0; oks=$((oks + 1))
    if [ -s "$STATE_FILE" ] && [ "$oks" -ge "$RECOVER_THRESHOLD" ]; then close_incident; DOWN_SINCE=""; fi
  else
    oks=0; fails=$((fails + 1))
    [ -z "$DOWN_SINCE" ] && DOWN_SINCE=$(date -u +%FT%TZ)
    log "FALLO ($fails/$FAIL_THRESHOLD): $(echo "$detail" | grep -v 'HTTP 200' | tr '\n' ' ')"
    if [ ! -s "$STATE_FILE" ] && [ "$fails" -ge "$FAIL_THRESHOLD" ]; then open_incident "$detail"; fi
  fi
  [ "$fails" -eq 0 ] && [ ! -s "$STATE_FILE" ] && DOWN_SINCE=""
  sleep "$INTERVAL"
done
