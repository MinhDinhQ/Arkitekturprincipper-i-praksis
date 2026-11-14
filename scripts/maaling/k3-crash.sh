#!/usr/bin/env bash
# K3 - Går mails tabt, hvis indekseringen crasher?
#
# Starter indexeren, dræber den hårdt (kill -9 = strømsvigt/crash) efter et
# antal sekunder, og finder bagefter præcis hvilke mails der mangler i databasen.
# Pointen: det nuværende system registrerer det ikke selv - vi må regne det ud.
#
# Brug:  ./scripts/maaling/k3-crash.sh [sekunder før crash, standard 10]
source "$(dirname "$0")/lib.sh"

AFTER="${1:-10}"
MAILS=$(mails_in_sag)
[ "$MAILS" -gt 0 ] || { echo "Testsagen er tom - kør først deliver.sh 1"; exit 1; }

build
TS=$(date +%Y%m%d-%H%M%S)
LOG="$LOGS/k3-$TS.log"
MISSING="$LOGS/k3-$TS-mangler.txt"

echo "K3: starter indexeren og crasher den efter $AFTER s ..."
run_indexer > "$LOG" 2>&1 &
PID=$!
sleep "$AFTER"
# Find selve dotnet-processen (barn af subshellen) og dræb den hårdt
pkill -9 -P "$PID" 2>/dev/null || true
kill -9 "$PID" 2>/dev/null || true
wait "$PID" 2>/dev/null || true
sleep 1

DOCS=$(docs_in_db)

# Hvilke mails mangler? Sammenlign filerne med url'erne i databasen
find "$SAG" -name '*.txt' -type f | sort > "$LOGS/k3-$TS-filer.txt"
sqlite3 "$TEST_DB" "select url from document" | sort > "$LOGS/k3-$TS-db.txt"
comm -23 "$LOGS/k3-$TS-filer.txt" "$LOGS/k3-$TS-db.txt" > "$MISSING"
LOST=$(wc -l < "$MISSING" | tr -d ' ')

# Dokumenter der kom halvt med: findes i document, men har ingen ord i Occ
HALF=$(sqlite3 "$TEST_DB" "select count(*) from document where id not in (select distinct docId from Occ)")

echo
echo "  Mails i sagen:              $MAILS"
echo "  Indekseret før crash:       $DOCS"
echo "  Mangler:                    $LOST  (liste: $MISSING)"
echo "  Halvt indekseret (ingen ord): $HALF"
echo "  Registrerede systemet selv hvad der mangler?  Nej"

log_result K3 mangler_efter_crash "$LOST" mails "crash efter ${AFTER}s, $HALF halvt indekseret, ingen registrering"
echo
echo "Gemt i $RESULTS"
echo "Tip: kør k1-tid-til-soegbar.sh bagefter for at få en hel database igen."
