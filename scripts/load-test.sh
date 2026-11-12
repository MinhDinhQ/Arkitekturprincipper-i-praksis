#!/usr/bin/env bash
# AI (Claude): simpelt stress-test-script til M9.03.
#
# Brug: ./scripts/load-test.sh [URL] [ANTAL] [SAMTIDIGE]
#   URL        default http://localhost:5100 (LoadBalanceren)
#   ANTAL      antal søgninger i alt (default 200)
#   SAMTIDIGE  antal samtidige klienter (default 10)
#
# Sammenlign "Antal kald" med search_requests_total i Prometheus (summen over
# instanserne) og fordelingen pr. instans med /loadbalancer/status.
set -euo pipefail

URL="${1:-http://localhost:5100}"
TOTAL="${2:-200}"
CONCURRENCY="${3:-10}"

# Blanding af almindelige og sjældne ord - giver både store og små resultatsæt
WORDS=(gas price enron power meeting forecast deal market california contract trading report energy phillip tomorrow)

run_one() {
  local url="$1"; shift
  local words=("$@")
  local n=$(( RANDOM % 3 + 1 )) q=""
  for _ in $(seq "$n"); do q+="${words[RANDOM % ${#words[@]}]}%20"; done
  curl -s -o /dev/null -w "%{http_code} %{time_total}\n" "$url/api/search?query=${q%\%20}&maxAmount=10"
}
export -f run_one

echo "Load test: $TOTAL søgninger mod $URL med $CONCURRENCY samtidige klienter"
START=$(date +%s)
RESULTS=$(seq "$TOTAL" | xargs -P "$CONCURRENCY" -I{} bash -c 'run_one "$@"' _ "$URL" "${WORDS[@]}")
END=$(date +%s)

echo "$RESULTS" | awk '{print $1}' | sort | uniq -c | awk '{printf "HTTP %s:        %d\n", $2, $1}'
echo "$RESULTS" | awk '{print $2}' | sort -n | awk -v secs=$(( END - START )) '
  { t[NR]=$1; sum+=$1 }
  END {
    printf "Antal kald:      %d (%.1f req/s)\n", NR, (secs > 0 ? NR/secs : NR)
    printf "Svartid gns:     %.0f ms\n", 1000*sum/NR
    printf "Svartid p50:     %.0f ms\n", 1000*t[int((NR+1)*0.50)]
    printf "Svartid p95:     %.0f ms\n", 1000*t[int((NR+1)*0.95)]
    printf "Svartid max:     %.0f ms\n", 1000*t[NR]
  }'
