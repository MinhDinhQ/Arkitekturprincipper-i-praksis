#!/usr/bin/env bash
# Fælles opsætning for måle-scriptene. Indlæses med: source "$(dirname "$0")/lib.sh"
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

# Hvor datasættet ligger (mappen der indeholder "large")
SEDATA_SRC="${SEDATA_SRC:-$HOME/Desktop/seData copy}"
LARGE="$SEDATA_SRC/large"

# Testsagen: indexeren læser $SAG_ROOT/medium (se indexer/Config.cs)
SAG_ROOT="$ROOT/Data/sag"
SAG="$SAG_ROOT/medium"

# Testdatabasen - adskilt fra websidens Data/searchDBmedium.db
TEST_DB="$ROOT/Data/sag-test.db"

RESULTS="$ROOT/docs/maalinger/resultater.csv"
LOGS="$ROOT/Data/logs"

INDEXER_DLL="$ROOT/indexer/bin/Debug/net10.0/indexer.dll"
SEARCH_DLL="$ROOT/ConsoleSearch/bin/Debug/net10.0/ConsoleSearch.dll"

mkdir -p "$SAG" "$LOGS" "$(dirname "$RESULTS")"
[ -f "$RESULTS" ] || echo "tidspunkt;test;maaling;vaerdi;enhed;mails_i_sagen;note" > "$RESULTS"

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

# Antal dokumenter i testdatabasen (0 hvis den ikke findes)
docs_in_db() {
  [ -f "$TEST_DB" ] || { echo 0; return; }
  sqlite3 "$TEST_DB" "select count(*) from document" 2>/dev/null || echo 0
}

# Kør indexeren mod testsagen (vælger SQLite automatisk)
run_indexer() {
  echo 1 | SEDATA="$SAG_ROOT" SQLITE_DATABASE="$TEST_DB" dotnet "$INDEXER_DLL"
}

# log_result <test> <maaling> <vaerdi> <enhed> [note]
log_result() {
  local ts; ts="$(date '+%Y-%m-%d %H:%M:%S')"
  echo "$ts;$1;$2;$3;$4;$(mails_in_sag);${5:-}" >> "$RESULTS"
}

# Regn med decimaler (awk bruger altid punktum)
calc() { awk "BEGIN { printf \"%.${2:-1}f\", $1 }"; }
