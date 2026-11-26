#!/usr/bin/env bash
# Fælles opsætning for måle-scriptene. Indlæses med: source "$(dirname "$0")/lib.sh"
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

# Hvor datasættet ligger (mappen der indeholder "large")
SEDATA_SRC="${SEDATA_SRC:-$HOME/Desktop/seData copy}"
LARGE="$SEDATA_SRC/large"

# Testsagen: mailene, der afleveres til systemet
SAG_ROOT="$ROOT/Data/sag"
SAG="$SAG_ROOT/medium"

RESULTS="$ROOT/docs/maalinger/resultater.csv"
LOGS="$ROOT/Data/logs"

SEARCH_DLL="$ROOT/ConsoleSearch/bin/Debug/net10.0/ConsoleSearch.dll"

mkdir -p "$SAG" "$LOGS" "$(dirname "$RESULTS")"
[ -f "$RESULTS" ] || echo "tidspunkt;test;maaling;vaerdi;enhed;mails_i_sagen;note" > "$RESULTS"

# Workers i docker-compose ville tage mails fra køen og forfalske målingen (antal workers).
# Måle-scriptene starter selv det antal workers, der skal måles - så compose' workers stoppes.
stop_compose_workers() {
  if [ -n "$(docker compose -f "$ROOT/docker-compose.yml" ps -q indexworker 2>/dev/null)" ]; then
    echo "Stopper docker-compose' workers under målingen (start dem igen: docker compose up -d)"
    docker compose -f "$ROOT/docker-compose.yml" stop indexworker > /dev/null 2>&1
  fi
}

# Byg én gang, så byggetiden ikke kommer med i målingerne
build() {
  echo "Bygger løsningen ..."
  dotnet build "$ROOT/SearchSystem.sln" -v q -nologo > "$LOGS/build.log" 2>&1 \
    || { echo "Build fejlede - se $LOGS/build.log"; exit 1; }
}

# Tid i sekunder med millisekunder (macOS' date kan ikke %N)
now() { perl -MTime::HiRes=time -e 'printf "%.3f", time'; }

# Antal mails (.txt) i testsagen
mails_in_sag() { find "$SAG" -name '*.txt' -type f | wc -l | tr -d ' '; }

# log_result <test> <maaling> <vaerdi> <enhed> [note]
log_result() {
  local ts; ts="$(date '+%Y-%m-%d %H:%M:%S')"
  echo "$ts;$1;$2;$3;$4;$(mails_in_sag);${5:-}" >> "$RESULTS"
}

# Regn med decimaler (awk bruger altid punktum)
calc() { awk "BEGIN { printf \"%.${2:-1}f\", $1 }"; }
