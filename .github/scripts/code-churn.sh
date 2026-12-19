#!/usr/bin/env bash
# Code churn: líneas añadidas y borradas por fichero y por componente en los
# últimos N días (por defecto 30). Genera churn/churn-ficheros.csv,
# churn/churn-componentes.csv y un resumen en el job.
set -euo pipefail
DAYS="${1:-30}"
OUT=churn
mkdir -p "$OUT"

git log --since="${DAYS} days ago" --no-merges --numstat --format='' -- . ':(exclude)**/package-lock.json' \
  | awk -F'\t' '$1 != "-" && NF == 3 { add[$3] += $1; del[$3] += $2; n[$3]++ }
      END { print "fichero,añadidas,borradas,churn,commits";
            for (f in add) printf "\"%s\",%d,%d,%d,%d\n", f, add[f], del[f], add[f] + del[f], n[f] }' \
  > "$OUT/churn-ficheros.csv"

# Agrupa por componente (carpeta del monorepo)
awk -F',' 'NR > 1 {
    f = $1; gsub(/"/, "", f)
    c = "otros"
    if (f ~ /src\/Services\//)      { split(f, p, "/"); c = p[4] }
    else if (f ~ /src\/Shared\//)   c = "Shared"
    else if (f ~ /src\/WebApp\//)   c = "WebApp"
    else if (f ~ /src\/MobileApp\//) c = "MobileApp"
    else if (f ~ /\/tests\//)       c = "tests"
    else if (f ~ /^docs\//)         c = "docs"
    else if (f ~ /^infra\//)        c = "infra"
    else if (f ~ /^\.github\//)     c = ".github"
    add[c] += $2; del[c] += $3
  }
  END { print "componente,añadidas,borradas,churn";
        for (c in add) printf "%s,%d,%d,%d\n", c, add[c], del[c], add[c] + del[c] }' \
  "$OUT/churn-ficheros.csv" > "$OUT/churn-componentes.csv"

if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    echo "### Code churn (últimos ${DAYS} días)"
    echo
    echo "| Componente | Añadidas | Borradas | Churn |"
    echo "|---|---|---|---|"
    tail -n +2 "$OUT/churn-componentes.csv" | sort -t, -k4 -nr | awk -F, '{printf "| %s | %s | %s | %s |\n", $1, $2, $3, $4}'
    echo
    echo "Top 10 ficheros con más churn:"
    echo
    echo "| Fichero | Churn | Commits |"
    echo "|---|---|---|"
    tail -n +2 "$OUT/churn-ficheros.csv" | sort -t, -k4 -nr | head -10 | awk -F, '{gsub(/"/, "", $1); printf "| %s | %s | %s |\n", $1, $4, $5}'
  } >> "$GITHUB_STEP_SUMMARY"
fi
echo "Informe de churn generado en $OUT/"
