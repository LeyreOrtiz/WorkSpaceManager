#!/usr/bin/env bash
# Inicializa la BD de WorkSpaceManager con los scripts de infra/db.
# Se ejecuta en cada despliegue: el esquema es idempotente (IF NOT EXISTS)
# y los datos de ejemplo solo se cargan si la BD está vacía.
set -euo pipefail
# -I: QUOTED_IDENTIFIER ON (lo necesitan los índices filtrados del esquema)
SQLCMD_BASE=(/opt/mssql-tools18/bin/sqlcmd -S sqlserver -U sa -P "$MSSQL_SA_PASSWORD" -C -I)
SQLCMD=("${SQLCMD_BASE[@]}" -b)   # -b: aborta al primer error

echo "[db-init] Aplicando el esquema unificado"
"${SQLCMD[@]}" -i /scripts/WorkSpaceManager_Unified_Database_Schema.sql

seeded=$("${SQLCMD[@]}" -d WorkSpaceManager -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM Identity_Tenants WHERE Code <> 'SYSTEM'" | tr -d '[:space:]')
if [ "${seeded:-0}" = "0" ]; then
  echo "[db-init] BD vacía: cargando datos de ejemplo"
  # El seed original tiene errores (p. ej. sumar datetime + time en las
  # reservas de ejemplo): se carga en modo «mejor esfuerzo» sin -b para que
  # no bloquee el despliegue. /health no depende de estos datos.
  "${SQLCMD_BASE[@]}" -i /scripts/WorkSpaceManager_Seed_Data.sql \
    || echo "[db-init] AVISO: el seed terminó con errores (ver arriba)"
else
  echo "[db-init] La BD ya tiene datos ($seeded tenants): no se cargan los de ejemplo"
fi
echo "[db-init] OK"
