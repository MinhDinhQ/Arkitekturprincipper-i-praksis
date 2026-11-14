#!/usr/bin/env bash
# K2 - Kan indekseringen skaleres ved at køre flere indexere samtidig?
#
# Starter to indexere på samme tid mod samme testsag og database og
# registrerer, hvad der sker (fejl, låsning, antal dokumenter bagefter).
#
# Brug:  ./scripts/maaling/k2-to-indexere.sh
source "$(dirname "$0")/lib.sh"

MAILS=$(mails_in_sag)
[ "$MAILS" -gt 0 ] || { echo "Testsagen er tom - kør først deliver.sh 1"; exit 1; }

build
TS=$(date +%Y%m%d-%H%M%S)
LOG_A="$LOGS/k2-$TS-indexer-a.log"
LOG_B="$LOGS/k2-$TS-indexer-b.log"

echo "K2: starter to indexere samtidig på $MAILS mails ..."
START=$(now)
run_indexer > "$LOG_A" 2>&1 & PID_A=$!
run_indexer > "$LOG_B" 2>&1 & PID_B=$!
set +e
wait $PID_A; EXIT_A=$?
wait $PID_B; EXIT_B=$?
set -e
END=$(now)

DOCS=$(docs_in_db)
ERR_A=$(grep -m1 -oE "SqliteException.*|Unhandled exception.*" "$LOG_A" | head -c 160 || true)
ERR_B=$(grep -m1 -oE "SqliteException.*|Unhandled exception.*" "$LOG_B" | head -c 160 || true)

echo
echo "  Indexer A: exit $EXIT_A ${ERR_A:+· $ERR_A}"
echo "  Indexer B: exit $EXIT_B ${ERR_B:+· $ERR_B}"
echo "  Tid:       $(calc "$END - $START" 1) s"
echo "  Dokumenter i databasen bagefter: $DOCS af $MAILS"
echo "  Logs: $LOG_A"
echo "        $LOG_B"

if [ "$EXIT_A" -eq 0 ] && [ "$EXIT_B" -eq 0 ] && [ "$DOCS" -eq "$MAILS" ]; then
  RESULT="begge færdige, $DOCS dokumenter"
else
  RESULT="fejl: A exit $EXIT_A, B exit $EXIT_B, $DOCS af $MAILS dokumenter"
fi
log_result K2 to_indexere_samtidig "$DOCS" dokumenter "$RESULT"
echo
echo "Gemt i $RESULTS"
echo "Tip: kør k1-tid-til-soegbar.sh bagefter for at få en hel database igen."
