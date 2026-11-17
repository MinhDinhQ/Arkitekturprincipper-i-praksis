#!/usr/bin/env bash
# AI (Claude): afleverer udlevering 1-4 til søgemaskinen i Kubernetes og venter, til alt er indekseret.
#
#   ./k8s/aflever.sh            alle fire udleveringer
#   ./k8s/aflever.sh 2          kun udlevering 2
#   ./k8s/aflever.sh status     vis statuslisten
set -euo pipefail
intake() { kubectl exec -n soegemaskine deploy/intake -- dotnet Intake.dll "$@"; }
S=/data/sag/medium

deliver() {
  case "$1" in
    1) intake --udlevering "Udlevering 1" $S/allen-p $S/arnold-j ;;
    2) intake --udlevering "Udlevering 2" $S/beck-s ;;
    3) intake --udlevering "Udlevering 3" $S/bass-e $S/arora-h $S/badeer-r ;;
    4) intake --udlevering "Udlevering 4" $S/bailey-s $S/baughman-d $S/benson-r $S/blair-l \
              $S/brawner-s $S/buy-r $S/campbell-l $S/carson-m $S/cash-m ;;
  esac
}

case "${1:-alle}" in
  status) intake --status; exit 0 ;;
  alle)   for n in 1 2 3 4; do deliver "$n"; done ;;
  *)      deliver "$1" ;;
esac

echo "Venter på, at alle mails er indekseret ..."
for _ in $(seq 1 600); do
  st=$(intake --status 2>/dev/null || true); [[ "$st" == *"✓"* ]] && break
  sleep 2
done
intake --status
