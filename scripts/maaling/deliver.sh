#!/usr/bin/env bash
# Simulerer at modparten afleverer mails i portioner (udleveringer).
#
# Brug:
#   ./scripts/maaling/deliver.sh 1        # kopierer udlevering 1 ind i testsagen
#   ./scripts/maaling/deliver.sh status   # viser hvad testsagen indeholder
#   ./scripts/maaling/deliver.sh reset    # tømmer testsagen (og testdatabasen)
#
# Udleveringerne er mailbokse fra datasættet "large":
#   1: allen-p, arnold-j                       (~7.900 mails)
#   2: beck-s                                  (~11.800 mails - "den store lige før fristen")
#   3: bass-e, arora-h, badeer-r               (~9.350 mails)
#   4: de resterende 9 mailbokse               (~21.700 mails)
source "$(dirname "$0")/lib.sh"

case "${1:-}" in
  1) BOXES="allen-p arnold-j" ;;
  2) BOXES="beck-s" ;;
  3) BOXES="bass-e arora-h badeer-r" ;;
  4) BOXES="bailey-s baughman-d benson-r blair-l brawner-s buy-r campbell-l carson-m cash-m" ;;
  status)
    echo "Testsag: $SAG"
    for d in "$SAG"/*/; do [ -d "$d" ] && echo "  $(basename "$d"): $(find "$d" -name '*.txt' | wc -l | tr -d ' ') mails"; done
    echo "I alt: $(mails_in_sag) mails · i testdatabasen: $(docs_in_db) dokumenter"
    exit 0 ;;
  reset)
    rm -rf "$SAG" "$TEST_DB"
    mkdir -p "$SAG"
    echo "Testsagen og testdatabasen er tømt."
    exit 0 ;;
  *)
    sed -n '2,15p' "$0"; exit 1 ;;
esac

[ -d "$LARGE" ] || { echo "Finder ikke datasættet: $LARGE (sæt SEDATA_SRC)"; exit 1; }

echo "$(date +%T) Udlevering $1: $BOXES"
for b in $BOXES; do
  if [ -d "$SAG/$b" ]; then echo "  $b er allerede afleveret - springer over"; continue; fi
  cp -R "$LARGE/$b" "$SAG/"
  echo "  $b: $(find "$SAG/$b" -name '*.txt' | wc -l | tr -d ' ') mails"
done
echo "Testsagen indeholder nu $(mails_in_sag) mails."
