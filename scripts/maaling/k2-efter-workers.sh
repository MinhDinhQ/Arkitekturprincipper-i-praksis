#!/usr/bin/env bash
# K2 EFTER - Skalerer indekseringen, når der startes flere workers? (scenarie S2)
#
# Lægger udlevering 4 (21.734 mails) i køen, starter N workers samtidig og måler,
# hvor mange mails pr. sekund de klarer tilsammen.
#
# Kræver: docker compose up -d   og at udlevering 4 er afleveret (deliver.sh 4)
#
# Brug:
#   ./scripts/maaling/k2-efter-workers.sh 1
#   ./scripts/maaling/k2-efter-workers.sh 2
#   ./scripts/maaling/k2-efter-workers.sh 4
source "$(dirname "$0")/lib.sh"

N="${1:-1}"
INTAKE="dotnet $ROOT/Intake/bin/Debug/net10.0/Intake.dll"
WORKER="$ROOT/IndexWorker/bin/Debug/net10.0/IndexWorker.dll"
BOXES="bailey-s baughman-d benson-r blair-l brawner-s buy-r campbell-l carson-m cash-m"

DIRS=()
for b in $BOXES; do
  [ -d "$SAG/$b" ] || { echo "Mangler $b i testsagen - kør først ./scripts/maaling/deliver.sh 4"; exit 1; }
  DIRS+=("$SAG/$b")
done
TOTAL=$(find "${DIRS[@]}" -name '*.txt' -type f | wc -l | tr -d ' ')

build
$INTAKE --count > /dev/null 2>&1 || { echo "Kan ikke nå Postgres/RabbitMQ - kør: docker compose up -d"; exit 1; }

SHARDS_USED="${SHARD_COUNT:-3}"
echo "K2 efter: $TOTAL mails (udlevering 4) med $N worker(e) og $SHARDS_USED shard(s) ..."
$INTAKE --reset
$INTAKE --udlevering "Udlevering 4" "${DIRS[@]}"

# Let optælling direkte i Postgres (psql), så målingen ikke selv stjæler CPU fra workerne
count_docs() {
  PGPASSWORD=search psql -h localhost -p 5433 -U search -d search -tAc "select count(*) from delivery where status = 'indekseret'" 2>/dev/null \
    || $INTAKE --count
}

TS=$(date +%Y%m%d-%H%M%S)
START=$(now)
for i in $(seq 1 "$N"); do
  dotnet "$WORKER" "w$i" > "$LOGS/k2e-$TS-w$i.log" 2>&1 &
done

# Vent til alle mails er indekseret (højst 15 min)
DEADLINE=$(( $(date +%s) + 900 ))
while :; do
  DONE=$(count_docs)
  [ "$DONE" -ge "$TOTAL" ] && break
  [ "$(date +%s)" -gt "$DEADLINE" ] && { echo "Timeout - kun $DONE af $TOTAL"; break; }
  sleep 0.5
done
END=$(now)
pkill -f "IndexWorker.dll" 2>/dev/null || true
stop_compose_workers

SECS=$(calc "$END - $START" 1)
RATE=$(calc "$DONE / ($END - $START)" 0)

echo
echo "  Workers:            $N"
echo "  Shards:             $SHARDS_USED"
echo "  Indekseret:         $DONE af $TOTAL mails"
echo "  Tid:                $SECS s"
echo "  Hastighed:          $RATE mails/s"
echo "  Logs:               $LOGS/k2e-$TS-w*.log"

log_result K2-efter "hastighed_${N}_workers_${SHARDS_USED}_shards" "$RATE" "mails/s" "udlevering 4: $DONE mails på $SECS s"
echo
echo "Gemt i $RESULTS"
