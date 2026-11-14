#!/usr/bin/env bash
# B1 - Bliver søgningen langsommere (eller fejler den), mens der indekseres?
#
# Sender en søgning hvert 2. sekund til ConsoleSearch og måler svartiderne.
# Med --med-indeksering startes indexeren efter 6 sekunder, mens der søges.
#
# Brug:
#   ./scripts/maaling/b1-soegning.sh                    # normalen (ingen indeksering)
#   ./scripts/maaling/b1-soegning.sh --med-indeksering  # søgning under indeksering
#   SEKUNDER=60 ./scripts/maaling/b1-soegning.sh ...    # længere måling (standard 40)
source "$(dirname "$0")/lib.sh"

MED_INDEKSERING=false
[ "${1:-}" = "--med-indeksering" ] && MED_INDEKSERING=true
DURATION="${SEKUNDER:-40}"
INTERVAL=2

DOCS=$(docs_in_db); MAILS=$(mails_in_sag)
[ "$DOCS" -eq "$MAILS" ] || {
  echo "Testdatabasen er ufuldstændig ($DOCS af $MAILS mails) - fx efter K2/K3."
  echo "Kør først ./scripts/maaling/k1-tid-til-soegbar.sh, så målingen sker på en hel sag."
  exit 1; }

build
TS=$(date +%Y%m%d-%H%M%S)
LOG="$LOGS/b1-$TS-soegning.log"
IDX_LOG="$LOGS/b1-$TS-indexer.log"
QUERIES=("gas price" "california contract" "meeting tomorrow" "power market" "enron deal" "energy report")
N=$((DURATION / INTERVAL))

VARIANT="uden indeksering"; $MED_INDEKSERING && VARIANT="med indeksering"
echo "B1: $N søgninger over $DURATION s ($VARIANT) ..."

# Søgningerne fodres ind i ConsoleSearch (første linje vælger SQLite)
( echo 1
  for i in $(seq "$N"); do echo "${QUERIES[$((i % ${#QUERIES[@]}))]}"; sleep "$INTERVAL"; done
  echo q
) | SQLITE_DATABASE="$TEST_DB" dotnet "$SEARCH_DLL" > "$LOG" 2>&1 &
SEARCH_PID=$!

if $MED_INDEKSERING; then
  sleep 6
  echo "  $(date +%T) starter indexeren (log: $IDX_LOG)"
  run_indexer > "$IDX_LOG" 2>&1 &
  IDX_PID=$!
fi

wait "$SEARCH_PID" 2>/dev/null || true
$MED_INDEKSERING && { wait "$IDX_PID" 2>/dev/null || true; }

# Svartider: linjer som "Documents: 486. Time: 82,034" (dansk decimalkomma)
TIMES=$(grep -oE "Time: [0-9]+([.,][0-9]+)?" "$LOG" | awk '{gsub(",", ".", $2); print $2}' | sort -n)
ANSWERED=$(echo "$TIMES" | grep -c . || true)
CRASHED=$(grep -c "Unhandled exception" "$LOG" || true)
ERROR=$(grep -m1 -oE "SqliteException.*" "$LOG" | head -c 140 || true)

echo
echo "  Søgninger sendt:     $N"
echo "  Besvaret:            $ANSWERED"
if [ "$ANSWERED" -gt 0 ]; then
  STATS=$(echo "$TIMES" | awk '{ t[NR]=$1 } END {
    p50=t[int((NR+1)*0.50)]; p95=t[int((NR+1)*0.95)]; if (p95=="") p95=t[NR]
    printf "%.0f %.0f %.0f", p50, p95, t[NR] }')
  read -r P50 P95 MAX <<< "$STATS"
  echo "  Svartid median:      $P50 ms"
  echo "  Svartid p95:         $P95 ms"
  echo "  Svartid max:         $MAX ms"
  log_result B1 svartid_p95 "$P95" ms "$VARIANT, $ANSWERED/$N besvaret"
fi
# Komplette svar? Samme søgning skal give samme antal hits hver gang.
# Søgning nr. k (1, 2, 3 ...) er QUERIES[k % antal], fordi de sendes i fast rækkefølge.
HITS=$(grep -oE "Documents: [0-9]+" "$LOG" | awk '{print $2}')
INCOMPLETE=$(echo "$HITS" | awk -v n="${#QUERIES[@]}" 'NF {
    q = NR % n; if (!(q in lo) || $1 < lo[q]) lo[q] = $1; if ($1 > hi[q]) hi[q] = $1 }
  END { c = 0; for (q in lo) if (lo[q] != hi[q]) c++; print c }')
if [ "${INCOMPLETE:-0}" -gt 0 ]; then
  echo "  UFULDSTÆNDIGE SVAR:  $INCOMPLETE af ${#QUERIES[@]} søgeord gav forskelligt antal hits undervejs"
  QLIST=$(IFS='|'; echo "${QUERIES[*]}")
  echo "$HITS" | awk -v n="${#QUERIES[@]}" -v ql="$QLIST" 'BEGIN { split(ql, name, "|") }
    NF { q = NR % n; s[q] = s[q] (s[q] ? " → " : "") $1 }
    END { for (q in s) printf "    %-20s %s\n", "\"" name[q + 1] "\":", s[q] }'
  log_result B1 ufuldstaendige_svar "$INCOMPLETE" "søgeord" "$VARIANT: samme søgning gav forskelligt antal hits"
fi

if [ "$CRASHED" -gt 0 ]; then
  echo "  SØGNINGEN CRASHEDE:  ${ERROR:-se $LOG}"
  log_result B1 soegning_crashede "$((N - ANSWERED))" "ubesvarede" "$VARIANT: ${ERROR:-crash}"
fi
echo "  Log: $LOG"
echo
echo "Gemt i $RESULTS"
