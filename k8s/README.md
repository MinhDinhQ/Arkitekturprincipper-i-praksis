# Søgemaskinen i minikube

Filerne er skrevet med AI (markeret `# AI` i toppen). Gennemgå og forklar hver linje, før de
bruges i en aflevering eller til eksamen.

```bash
minikube start

# 1. Databaserne ind på noden (hostPath /data/search)
minikube ssh "sudo mkdir -p /data/search"
minikube cp Data/searchDBmedium.db minikube:/data/search/searchDBmedium.db
minikube ssh "sudo chmod 644 /data/search/*.db"

# 2. Images (bygget med docker compose build) ind i minikube - eller push til DockerHub
minikube image load search-api:1.0
minikube image load search-web:1.0

# 3. Deploy
kubectl apply -f k8s/search-api.yaml -f k8s/websearch.yaml
kubectl rollout status deployment/search-api

# 4. Prøv det
minikube service websearch --url
minikube service search-api --url        # brug URL'en: <url>/api/info og <url>/api/search?query=gas
for i in {1..20}; do curl -s <url>/api/info | grep -o '"instance":"[^"]*"'; done

# 5. Prometheus (kræver kube-prometheus-stack fra M9.02)
kubectl apply -f k8s/servicemonitor.yaml
```

Testet på minikube: 3 pods kører, og 30 kald fra en pod i clusteret blev fordelt 9/11/10.

Sharded variant (opgave 6.1): kopiér også `searchDB-shardA.db` og `searchDB-shardB.db` ind, og
skift env-variablerne i `search-api.yaml` (se kommentaren dér).
