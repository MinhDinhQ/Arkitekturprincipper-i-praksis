#!/usr/bin/env bash
# B1 EFTER - Søgning, mens en udlevering indekseres (problemformuleringen: "uden at det påvirker
# søgeydelsen negativt"). Samme spørgsmål som før-målingen, men på det skalerede system.
#
#   1. Normal:    søg i hele sagen (50.850 mails) uden indeksering
#   2. Slet udlevering 4 (21.734 mails) - sagen har nu 29.116 mails
#   3. Under:     aflevér udlevering 4 igen og søg hvert ½ sekund, mens workers indekserer den
#
# Fuldstændighed: et søgeord må ALDRIG have færre hits end før udlevering 4 kom ind (det, der allerede
# var søgbart, må ikke forsvinde) og aldrig flere end hele sagen. Før-systemet fejlede netop her.
#
# Der søges med ConsoleSearch (shards) UDEN resultat-cache, så tiden er databasens og ikke cachens.
#
# Kræver: docker compose up -d   (med workers) og at alle 50.850 mails er indekseret.
# Brug:   ./scripts/maaling/b1-efter.sh
source "$(dirname "$0")/lib.sh"

INTAKE="dotnet $ROOT/Intake/bin/Debug/net10.0/Intake.dll"
QUERIES=("gas price" "california contract" "meeting tomorrow" "power market" "enron deal" "energy report")
N=${#QUERIES[@]}
U4="Udlevering 4"
U4_BOXES="bailey-s baughman-d benson-r blair-l brawner-s buy-r campbell-l carson-m cash-m"
TS="$(date +%Y%m%d-%H%M%S)"
LOG_NORMAL="$LOGS/b1-efter-$TS-normal.log"
LOG_UNDER="$LOGS/b1-efter-$TS-under.log"
LOG_UDEN="$LOGS/b1-efter-$TS-uden-u4.log"
STOP="$LOGS/b1-efter-$TS.stop"

build
[ "$($INTAKE --count)" = "50850" ] || { echo "Hele sagen (50.850 mails) skal være indekseret først"; exit 1; }

# Søger i en løkke (ét søgeord hvert ½ sekund), indtil $STOP findes. Første runde er opvarmning.
search_until_stop() {
  ( echo 3
    while [ ! -f "$STOP" ]; do for q in "${QUERIES[@]}"; do echo "$q"; sleep 0.5; done; done
    echo q
  ) | dotnet "$SEARCH_DLL" > "$1" 2>&1
}

# Søger et fast antal runder
search_rounds() {
  ( echo 3; for _ in $(seq "$2"); do for q in "${QUERIES[@]}"; do echo "$q"; done; done; echo q
  ) | dotnet "$SEARCH_DLL" > "$1" 2>&1
}

# "hits tid" pr. søgning (tiden skrives med komma på dansk)
parse() { grep -oE "Documents: [0-9]+\. Time: [0-9]+([.,][0-9]+)?" "$1" | awk '{gsub(",", ".", $4); sub(/\.$/, "", $2); print $2, $4}'; }

# median, p95 og max af tider (ms) fra stdin
stats() { sort -n | awk '{ t[NR]=$1 } END { p95 = t[int((NR+1)*0.95)]; if (p95 == "") p95 = t[NR]
  printf "%.0f %.0f %.0f %d", t[int((NR+1)*0.5)], p95, t[NR], NR }'; }

echo "== 1/3 Normal: hele sagen, ingen indeksering"
search_rounds "$LOG_NORMAL" 6
parse "$LOG_NORMAL" > "$LOG_NORMAL.parsed"
read -r N_P50 N_P95 N_MAX N_COUNT <<< "$(tail -n +$((N + 1)) "$LOG_NORMAL.parsed" | awk '{print $2}' | stats)"
FULL=($(head -n "$N" "$LOG_NORMAL.parsed" | awk '{print $1}'))   # (macOS' bash 3.2 har ikke mapfile)
echo "   median $N_P50 ms · p95 $N_P95 ms · max $N_MAX ms ($N_COUNT søgninger)"

echo "== 2/3 Sletter $U4"
$INTAKE --slet "$U4" | tail -1
search_rounds "$LOG_UDEN" 1
WITHOUT=($(parse "$LOG_UDEN" | awk '{print $1}'))

echo "== 3/3 Afleverer $U4 igen og søger hvert ½ s, mens den indekseres"
rm -f "$STOP"
search_until_stop "$LOG_UNDER" &
SEARCH_PID=$!
sleep 4   # opvarmning: mindst én runde søgninger før indekseringen starter
START=$(now)
FOLDERS=(); for b in $U4_BOXES; do FOLDERS+=("$SAG/$b"); done
$INTAKE --udlevering "$U4" "${FOLDERS[@]}" | tail -1
until [ "$($INTAKE --count)" = "50850" ]; do sleep 1; done
INDEX_TIME=$(calc "$(now) - $START")
sleep 3   # et par søgninger efter, så sidste svar skal være hele sagen
touch "$STOP"; wait "$SEARCH_PID" || true; rm -f "$STOP"
echo "   $U4 indekseret på $INDEX_TIME s"

# --- Analyse af søgningerne under indeksering (første runde = opvarmning tælles ikke)
parse "$LOG_UNDER" | tail -n +$((N + 1)) > "$LOG_UNDER.parsed"
read -r U_P50 U_P95 U_MAX U_COUNT <<< "$(awk '{print $2}' "$LOG_UNDER.parsed" | stats)"
PARTIAL=$(grep -c "ADVARSEL" "$LOG_UNDER" || true)

# Fuldstændighed: linje i i log'en hører til søgeord (i mod N), da søgeordene kommer i fast rækkefølge
INCOMPLETE=0
echo
printf "   %-22s %10s %16s %10s %s\n" "Søgeord" "uden U4" "under (min-max)" "hele sagen" ""
for i in $(seq 0 $((N - 1))); do
  read -r MIN MAX LAST <<< "$(awk -v n="$N" -v i="$i" '(NR - 1 + n) % n == i { h=$1; if (min=="" || h<min) min=h; if (h>max) max=h; last=h }
                                   END { print min, max, last }' "$LOG_UNDER.parsed")"
  OK="✓"
  if [ "$MIN" -lt "${WITHOUT[$i]}" ] || [ "$MAX" -gt "${FULL[$i]}" ] || [ "$LAST" -ne "${FULL[$i]}" ]; then
    OK="✗"; INCOMPLETE=$((INCOMPLETE + 1)); fi
  printf "   %-22s %10s %16s %10s %s\n" "${QUERIES[$i]}" "${WITHOUT[$i]}" "$MIN-$MAX" "${FULL[$i]}" "$OK"
done

echo
echo "  Normal (ingen indeksering):  median $N_P50 ms · p95 $N_P95 ms · max $N_MAX ms  ($N_COUNT søgninger)"
echo "  Under indeksering:           median $U_P50 ms · p95 $U_P95 ms · max $U_MAX ms  ($U_COUNT søgninger)"
echo "  Søgeord, der mistede hits:   $INCOMPLETE af $N   ·  shards, der ikke svarede: $PARTIAL"
echo "  Krav B1 (p95 < 1000 ms):     $([ "$U_P95" -lt 1000 ] && echo "✅ opfyldt" || echo "❌ ikke opfyldt")"

log_result B1-efter svartid_p95_uden_indeksering "$N_P95" ms "median $N_P50 ms, $N_COUNT søgninger, 3 shards, ingen cache"
log_result B1-efter svartid_p95_under_indeksering "$U_P95" ms "median $U_P50 ms, max $U_MAX ms, $U_COUNT søgninger mens $U4 (21734 mails) blev indekseret på $INDEX_TIME s af 4 workers"
log_result B1-efter ufuldstaendige_svar "$INCOMPLETE" søgeord "under indeksering: søgeord, der mistede hits, der allerede var søgbare; $PARTIAL ufuldstændige shard-svar"
echo
echo "Gemt i $RESULTS  ·  logs: $LOG_UNDER"
