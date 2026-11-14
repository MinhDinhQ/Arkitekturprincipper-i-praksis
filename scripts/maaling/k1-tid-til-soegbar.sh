#!/usr/bin/env bash
# K1 - Hvor lang tid går der, fra en udlevering er afleveret, til den kan søges?
#
# I det nuværende system kræver det en fuld genindeksering af HELE sagen,
# så scriptet kører indexeren på testsagen og måler den samlede tid.
#
# Brug (typisk efter hver udlevering):
#   ./scripts/maaling/deliver.sh 1 && ./scripts/maaling/k1-tid-til-soegbar.sh
#   ./scripts/maaling/deliver.sh 2 && ./scripts/maaling/k1-tid-til-soegbar.sh
source "$(dirname "$0")/lib.sh"

MAILS=$(mails_in_sag)
[ "$MAILS" -gt 0 ] || { echo "Testsagen er tom - kør først deliver.sh 1"; exit 1; }

build
LOG="$LOGS/k1-$(date +%Y%m%d-%H%M%S).log"
echo "K1: indekserer hele testsagen ($MAILS mails) ... (log: $LOG)"

START=$(now)
run_indexer > "$LOG" 2>&1 || { echo "Indexeren fejlede - se $LOG"; exit 1; }
END=$(now)

SECS=$(calc "$END - $START" 1)
DOCS=$(docs_in_db)
RATE=$(calc "$DOCS / ($END - $START)" 0)

echo
echo "  Mails i sagen:        $MAILS"
echo "  Indekseret:           $DOCS dokumenter"
echo "  Tid til søgbar:       $SECS s"
echo "  Hastighed:            $RATE mails/s"

log_result K1 tid_til_soegbar "$SECS" s "fuld genindeksering"
log_result K1 hastighed "$RATE" "mails/s" "1 indexer"
echo
echo "Gemt i $RESULTS"
