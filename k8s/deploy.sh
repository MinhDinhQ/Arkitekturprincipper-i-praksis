#!/usr/bin/env bash
# AI (Claude): installerer hele søgemaskinen i minikube.
#
#   minikube start --cpus 6 --memory 6g      (hvis den ikke kører)
#   ./k8s/deploy.sh
#
# 1. Bygger images direkte i minikube (ingen DockerHub nødvendig)
# 2. Kopierer mailene (Data/sag) ind på minikube-noden i /data/sag
# 3. Installerer overvågning med Helm (Prometheus + Grafana + Loki)
# 4. Installerer søgemaskinen (namespace soegemaskine)
#
# Kan køres igen - alt opdateres på plads.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

minikube status >/dev/null 2>&1 || { echo "minikube kører ikke - kør: minikube start --cpus 6 --memory 6g"; exit 1; }
[ -d Data/sag/medium ] || { echo "Mangler Data/sag - kør ./scripts/maaling/deliver.sh 1 til 4 (eller ./scripts/opsaetning.sh)"; exit 1; }

echo "== 1/4 Bygger images og indlæser dem i minikube"
# Bygges med den almindelige Docker og indlæses derefter i minikube
# (minikube bruger containerd, så der kan ikke bygges direkte i den med docker-env)
for img in "WebSearch search-web" "IndexWorker search-indexworker" "Intake search-intake"; do
  set -- $img
  docker build -q -f "$1/Dockerfile" -t "$2:1.0" . > /dev/null
  minikube image load --overwrite=true "$2:1.0"
  echo "   $2:1.0"
done

echo "== 2/4 Kopierer mails til minikube-noden (/data/sag)"
if minikube ssh "test -d /data/sag/medium" < /dev/null >/dev/null 2>&1; then
  echo "   findes allerede - springer over (slet med: minikube ssh 'sudo rm -rf /data/sag' < /dev/null)"
else
  TAR="$(mktemp -d)/sag.tgz"
  # COPYFILE_DISABLE: macOS må ikke pakke sine skjulte "._"-filer med (de hedder fx ._1.txt og ville blive "mails")
  COPYFILE_DISABLE=1 tar -czf "$TAR" -C Data --exclude '._*' --exclude '.DS_Store' sag
  minikube cp "$TAR" minikube:/tmp/sag.tgz
  # < /dev/null: ellers venter minikube ssh på input og hænger
  minikube ssh "sudo mkdir -p /data && sudo tar -xzf /tmp/sag.tgz -C /data && sudo find /data/sag -name '._*' -delete && sudo chmod -R a+rX /data/sag && sudo rm /tmp/sag.tgz" < /dev/null
  rm -f "$TAR"
fi

echo "== 3/4 Overvågning med Helm"
helm repo add prometheus-community https://prometheus-community.github.io/helm-charts >/dev/null 2>&1 || true
helm repo add grafana https://grafana.github.io/helm-charts >/dev/null 2>&1 || true
helm repo update >/dev/null
helm upgrade --install kube-prometheus-stack prometheus-community/kube-prometheus-stack \
  -n monitoring --create-namespace -f k8s/monitoring-values.yaml --wait --timeout 10m
# Loki uden promtail og uden egen Grafana: workers sender selv deres logs (NLog)
helm upgrade --install loki grafana/loki-stack -n monitoring \
  --set promtail.enabled=false --set grafana.enabled=false --set loki.isDefault=false --wait --timeout 5m
# Dashboardet som ConfigMap - Grafanas sidecar indlæser det automatisk
kubectl create configmap soegemaskine-dashboard -n monitoring \
  --from-file=indeksering.json=monitoring/grafana/dashboards/indeksering.json \
  --dry-run=client -o yaml | kubectl label --local -f - grafana_dashboard=1 -o yaml | kubectl apply -f -

echo "== 4/4 Søgemaskinen"
kubectl apply -f k8s/00-namespace-config.yaml
kubectl apply -f k8s/10-databaser.yaml -f k8s/20-rabbitmq-redis.yaml
kubectl rollout status statefulset/katalog statefulset/shard deployment/rabbitmq deployment/redis -n soegemaskine --timeout=5m
kubectl apply -f k8s/30-indeksering.yaml -f k8s/40-websearch.yaml -f k8s/50-overvaagning.yaml
# Genstart, så nye images tages i brug, hvis manifesterne er uændrede
kubectl rollout restart deployment/indexworker deployment/websearch deployment/intake -n soegemaskine
kubectl rollout status deployment/indexworker deployment/websearch deployment/intake -n soegemaskine --timeout=5m

echo
kubectl get pods -n soegemaskine
echo
echo "Klar. Aflever mails:   ./k8s/aflever.sh"
echo "Websiden:              minikube service websearch -n soegemaskine --url"
echo "Grafana (admin/admin): minikube service kube-prometheus-stack-grafana -n monitoring --url"
