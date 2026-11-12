#!/usr/bin/env bash
# Indekserer hele medium-datasættet til én SQLite-database: Data/searchDBmedium.db
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SEDATA="${SEDATA:-$HOME/Desktop/seData copy}"

dotnet run --project "$ROOT/indexer" -- "$ROOT/Data/searchDBmedium.db" "$SEDATA/medium"
