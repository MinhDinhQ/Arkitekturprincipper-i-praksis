#!/usr/bin/env bash
# S5 - Søgning i en stor sag: én database mod flere shards, der søges parallelt.
#
# Søger med ConsoleSearch (valg 3 = shards) og måler svartider. Gemmer også antal hits
# pr. søgning, så resultaterne fra 1 og 3 shards kan sammenlignes (de skal være ens).
#
# Kræver, at sagen er indekseret med samme antal shards, fx:
#   SHARD_COUNT=1 ./scripts/maaling/k1-efter.sh 4 && SHARD_COUNT=1 ./scripts/maaling/s5-soegning-shards.sh
#   SHARD_COUNT=3 ./scripts/maaling/k1-efter.sh 4 && SHARD_COUNT=3 ./scripts/maaling/s5-soegning-shards.sh
source "$(dirname "$0")/lib.sh"

SHARDS_USED="${SHARD_COUNT:-3}"
ROUNDS="${RUNDER:-5}"
QUERIES=("gas price" "california contract" "meeting tomorrow" "power market" "enron deal" "energy report")
LOG="$LOGS/s5-$(date +%Y%m%d-%H%M%S)-$SHARDS_USED-shards.log"
HITS_FILE="$LOGS/s5-hits-$SHARDS_USED-shards.txt"

build
echo "S5: ${#QUERIES[@]} søgeord × $ROUNDS runder i $SHARDS_USED shard(s) ..."

# Første linje vælger shards. Første runde varmer cachen op (ordbogen indlæses) og tælles ikke med.
( echo 3
  for q in "${QUERIES[@]}"; do echo "$q"; done
  for r in $(seq "$ROUNDS"); do for q in "${QUERIES[@]}"; do echo "$q"; done; done
  echo q
) | dotnet "$SEARCH_DLL" > "$LOG" 2>&1

N=${#QUERIES[@]}
grep -oE "Documents: [0-9]+\. Time: [0-9]+([.,][0-9]+)?" "$LOG" | awk '{gsub(",", ".", $4); sub(/\.$/, "", $2); print $2, $4}' > "$LOG.parsed" || true
# Linjerne er "hits tid" - fjern opvarmningsrunden
TIMES=$(tail -n +$((N + 1)) "$LOG.parsed" | awk '{print $2}' | sort -n)
head -n "$N" "$LOG.parsed" | awk '{print $1}' > "$HITS_FILE"

if [ -z "$TIMES" ]; then echo "Ingen søgninger besvaret - se $LOG"; exit 1; fi
read -r P50 P95 MAX COUNT <<< "$(echo "$TIMES" | awk '{ t[NR]=$1 } END {
  p95 = t[int((NR+1)*0.95)]; if (p95 == "") p95 = t[NR]
  printf "%.0f %.0f %.0f %d", t[int((NR+1)*0.5)], p95, t[NR], NR }')"

echo
echo "  Shards:            $SHARDS_USED"
echo "  Søgninger målt:    $COUNT (efter opvarmning)"
echo "  Svartid median:    $P50 ms"
echo "  Svartid p95:       $P95 ms"
echo "  Svartid max:       $MAX ms"
echo "  Hits pr. søgeord:  $(paste -sd' ' "$HITS_FILE")   (gemt i $HITS_FILE)"

log_result S5 "svartid_p95_${SHARDS_USED}_shards" "$P95" ms "median $P50 ms, $COUNT søgninger, hits: $(paste -sd' ' "$HITS_FILE")"
echo
echo "Gemt i $RESULTS"
