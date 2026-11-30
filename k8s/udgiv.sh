#!/usr/bin/env bash
# AI (Claude): udgiver websiden fra minikube på en offentlig https-adresse med en Cloudflare-tunnel.
#
#   ./k8s/udgiv.sh          starter tunnelen og skriver adressen (https://<tilfældige-ord>.trycloudflare.com)
#   Ctrl+C                  lukker tunnelen igen
#
# Kræver: minikube kører med søgemaskinen (./k8s/deploy.sh) og cloudflared (brew install cloudflared).
#
# Sådan virker det:
#   internet --https--> Cloudflare --tunnel--> cloudflared på denne computer
#            --> kubectl port-forward :5280 --> Service websearch (:8080) i minikube
#
# Begrænsninger (en "quick tunnel" uden Cloudflare-konto):
#   - adressen er ny, hver gang scriptet startes, og virker kun, mens computeren er tændt
#   - kun websiden udgives. Grafana, RabbitMQ og databaserne er stadig kun lokale
#   - port-forward sender alt til én websearch-pod, så de 3 replicas deler ikke trafikken herfra
set -euo pipefail

PORT="${PORT:-5280}"

command -v cloudflared >/dev/null || { echo "Mangler cloudflared - kør: brew install cloudflared"; exit 1; }
kubectl get svc websearch -n soegemaskine >/dev/null 2>&1 \
  || { echo "Søgemaskinen kører ikke i minikube - kør: minikube start && ./k8s/deploy.sh"; exit 1; }

# Luk port-forward igen, når scriptet stopper
cleanup() { [ -n "${PF:-}" ] && kill "$PF" 2>/dev/null || true; }
trap cleanup EXIT

echo "== Port-forward: localhost:$PORT -> websearch i minikube"
kubectl port-forward -n soegemaskine svc/websearch "$PORT:8080" >/dev/null &
PF=$!
for _ in $(seq 1 20); do
  curl -fs "http://localhost:$PORT/health" >/dev/null 2>&1 && break
  sleep 0.5
done
curl -fs "http://localhost:$PORT/health" >/dev/null || { echo "Websiden svarer ikke på localhost:$PORT"; exit 1; }

echo "== Cloudflare-tunnel (adressen står i linjen med trycloudflare.com)"
cloudflared tunnel --no-autoupdate --url "http://localhost:$PORT"
