#!/usr/bin/env bash
# K1 EFTER - Tid fra udlevering til søgbar med løbende indeksering (scenarie S1).
#
# Afleverer udlevering 1-4 efter hinanden til et kørende system med N workers og
# venter på, at hver udlevering er færdig, før den næste afleveres. Statuslisten
# måler tiden fra første mail afleveret til sidste mail indekseret.
#
# Kræver: docker compose up -d   og at alle fire udleveringer ligger i testsagen
#         (./scripts/maaling/deliver.sh 1 ... 4)
#
# Brug:  ./scripts/maaling/k1-efter.sh [antal workers, standard 4]
source "$(dirname "$0")/lib.sh"

N="${1:-4}"
INTAKE="dotnet $ROOT/Intake/bin/Debug/net10.0/Intake.dll"
WORKER="$ROOT/IndexWorker/bin/Debug/net10.0/IndexWorker.dll"

declare -a NAMES=("Udlevering 1" "Udlevering 2" "Udlevering 3" "Udlevering 4")
declare -a BOXES=(
  "allen-p arnold-j"
  "beck-s"
  "bass-e arora-h badeer-r"
  "bailey-s baughman-d benson-r blair-l brawner-s buy-r campbell-l carson-m cash-m"
)

for boxes in "${BOXES[@]}"; do
  for b in $boxes; do
    [ -d "$SAG/$b" ] || { echo "Mangler $b - kør ./scripts/maaling/deliver.sh 1 til 4 først"; exit 1; }
  done
done

build
$INTAKE --reset

TS=$(date +%Y%m%d-%H%M%S)
echo "Starter $N workers ..."
for i in $(seq 1 "$N"); do
  dotnet "$WORKER" "w$i" > "$LOGS/k1e-$TS-w$i.log" 2>&1 &
done
sleep 3

pending() { $INTAKE --status | awk '/^Udlevering/ && NF > 5 { s += $(NF-2) } END { print s + 0 }' ; }

for i in "${!NAMES[@]}"; do
  DIRS=()
  for b in ${BOXES[$i]}; do DIRS+=("$SAG/$b"); done
  echo
  $INTAKE --udlevering "${NAMES[$i]}" "${DIRS[@]}"
  # Vent til statuslisten siger, at alt er færdigt (indekseret eller fejlet)
  for t in $(seq 1 900); do
    st=$($INTAKE --status 2>/dev/null || true); [[ "$st" == *"✓"* ]] && break
    sleep 1
  done
done

# Vent på Prometheus' sidste hentning (hvert 5. s), så tællerne i Grafana kommer helt med
sleep 6
pkill -f "IndexWorker.dll" 2>/dev/null || true
stop_compose_workers

echo
$INTAKE --status | tee "$LOGS/k1e-$TS-status.txt"

# Gem tid til søgbar pr. udlevering i resultater.csv
grep -E "^Udlevering [0-9]" "$LOGS/k1e-$TS-status.txt" | while read -r _ nr total indexed failed pending secs _; do
  echo "$(date '+%Y-%m-%d %H:%M:%S');K1-efter;tid_til_soegbar_udlevering_$nr;${secs/,/.};s;${total//./};$N workers, løbende indeksering, $failed fejlet" >> "$RESULTS"
done
echo
echo "Gemt i $RESULTS"
