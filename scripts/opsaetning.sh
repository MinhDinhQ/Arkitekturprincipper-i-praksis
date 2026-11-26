#!/usr/bin/env bash
# Gør systemet klar på en ny maskine (eller efter "docker compose down -v"):
#   1. Kopierer udlevering 1-4 fra "seData copy/large" ind i Data/sag
#   2. Starter Docker (databaser, kø, workers, overvågning og websiden)
#   3. Afleverer alle mails - workers i Docker indekserer dem
#
# Brug (fra repo-roden):   ./scripts/opsaetning.sh
# Ligger datasættet et andet sted:   SEDATA_SRC="/sti/til/seData copy" ./scripts/opsaetning.sh
#
# Kan køres igen uden skade: mails, der allerede er indekseret, springes over.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
export SEDATA_SRC="${SEDATA_SRC:-$HOME/Desktop/seData copy}"

echo "== 1/4 Tjekker forudsætninger"
command -v dotnet >/dev/null || { echo "Mangler .NET SDK (dotnet)"; exit 1; }
command -v docker >/dev/null || { echo "Mangler Docker"; exit 1; }
docker info >/dev/null 2>&1 || { echo "Docker kører ikke - start Docker Desktop"; exit 1; }
[ -d "$SEDATA_SRC/large" ] || {
  echo "Finder ikke datasættet: $SEDATA_SRC/large"
  echo "Læg 'seData copy' på skrivebordet, eller kør: SEDATA_SRC=\"/sti/til/seData copy\" ./scripts/opsaetning.sh"
  exit 1; }

echo "== 2/4 Kopierer udleveringerne ind i Data/sag"
for n in 1 2 3 4; do ./scripts/maaling/deliver.sh "$n" | tail -1; done

echo "== 3/4 Starter Docker (første gang tager det et par minutter)"
docker compose up -d --build --wait

echo "== 4/4 Afleverer udleveringerne - $(docker compose ps -q indexworker | wc -l | tr -d ' ') workers i Docker indekserer dem"
dotnet build Intake/Intake.csproj -v q -nologo > /dev/null
INTAKE="dotnet Intake/bin/Debug/net10.0/Intake.dll"

S=Data/sag/medium
$INTAKE --udlevering "Udlevering 1" "$S/allen-p" "$S/arnold-j"
$INTAKE --udlevering "Udlevering 2" "$S/beck-s"
$INTAKE --udlevering "Udlevering 3" "$S/bass-e" "$S/arora-h" "$S/badeer-r"
$INTAKE --udlevering "Udlevering 4" "$S/bailey-s" "$S/baughman-d" "$S/benson-r" "$S/blair-l" \
        "$S/brawner-s" "$S/buy-r" "$S/campbell-l" "$S/carson-m" "$S/cash-m"

echo "Venter på, at alle mails er indekseret ..."
for _ in $(seq 1 900); do
  st=$($INTAKE --status 2>/dev/null || true); [[ "$st" == *"✓"* ]] && break
  sleep 2
done
sleep 6   # lad Prometheus hente de sidste metrikker

echo
$INTAKE --status
echo
echo "Klar! Åbn websiden: http://localhost:5200   ·   Grafana: http://localhost:3000"
