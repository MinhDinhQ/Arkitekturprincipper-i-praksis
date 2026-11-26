# Søgemaskinen i Kubernetes (minikube)

> AI (Claude): manifesterne er markeret `# AI`. Gennemgå og forklar hver linje (jf. ejerskab i M7.03/M8.02).

## Arkitektur

```
namespace soegemaskine
├── katalog       StatefulSet (Postgres)            statusliste + shard-kort
├── shard         StatefulSet × 3 (Postgres)        Z-skalering: shard-0/1/2, hver sin disk (PVC)
├── rabbitmq      Deployment                        køen (servicebus)
├── redis         Deployment                        fælles resultat-cache for web-pods
├── indexworker   Deployment × 4                    X-skalering af indekseringen
├── websearch     Deployment × 3 (sticky sessions)  X-skalering af søgningen
└── intake        værktøjs-pod                      afleverer udleveringer (kubectl exec)
namespace monitoring (Helm)
└── kube-prometheus-stack (Prometheus + Grafana) + loki-stack
```

| Fil | Indhold |
|---|---|
| `00-namespace-config.yaml` | Namespace, ConfigMap (indstillinger), Secret (adgangskoder og forbindelsesstrenge) |
| `10-databaser.yaml` | Katalog + 3 shards som StatefulSets med egne diske |
| `20-rabbitmq-redis.yaml` | RabbitMQ (med Prometheus-plugin) og Redis |
| `30-indeksering.yaml` | IndexWorker × 4 og intake-værktøjet |
| `40-websearch.yaml` | Websiden × 3 med sticky sessions |
| `50-overvaagning.yaml` | ServiceMonitors: hvor Prometheus henter metrikker |
| `monitoring-values.yaml` | Helm-værdier til Prometheus + Grafana (datakilder, dashboard) |

## Kør det

```bash
docker compose down                       # docker-compose og minikube kan ikke køre samtidig (RAM)
minikube start --cpus 6 --memory 6g       # første gang
./k8s/deploy.sh                           # bygger images, kopierer mails, installerer alt (~10 min første gang)
./k8s/aflever.sh                          # afleverer udlevering 1-4 og venter, til alt er indekseret
```

Kræver at `Data/sag` findes (kør `./scripts/opsaetning.sh` eller `./scripts/maaling/deliver.sh 1..4` først).

| | |
|---|---|
| Websiden | `minikube service websearch -n soegemaskine --url` |
| Grafana (admin / admin) | `kubectl port-forward -n monitoring svc/kube-prometheus-stack-grafana 3001:80` → http://localhost:3001 |
| Status | `./k8s/aflever.sh status` |

## Demo: skalering og selvheling

```bash
kubectl scale deployment indexworker -n soegemaskine --replicas=6     # X-skalering: flere workers
kubectl delete pod -n soegemaskine <en indexworker-pod>               # Kubernetes starter selv en ny
kubectl get pods -n soegemaskine -w                                   # se det ske
```

**Testet 17.11.2026:** alle fire udleveringer afleveret, workers skaleret fra 4 til 6 undervejs, og én worker-pod
dræbt midt i. Resultat efter 100 s: `afleveret 50.850 = indekseret 50.850 + fejlet 0 ✓`, præcis 50.850 dokumenter
i shards og ingen mail i mere end én shard. Redis testet på tværs af pods: en søgning beregnet på pod 1 kom
fra cachen på pod 2.

## Fejl fundet i Kubernetes (og rettet)

Kubernetes-testen afslørede fejl, der ikke viste sig i docker-compose:

| Fejl | Årsag | Rettelse |
|---|---|---|
| RabbitMQ crashede | Kubernetes sætter selv `RABBITMQ_PORT=tcp://…` o.l. for tjenesten `rabbitmq` | `enableServiceLinks: false` på alle pods |
| Shards løb tør for forbindelser (100) | Websiden åbnede 3 forbindelser pr. sidevisning og lukkede dem aldrig – sundhedstjekket ramte siden hvert 5. s | Forbindelser åbnes først ved søgning og lukkes (`IDisposable`); sundhedstjek på `/health` |
| 9 mails i to shards | Workers huskede shard-kortet; efter en nulstilling fordelte kataloget personerne anderledes | Shard slås op i kataloget ved hver mail |
| 6 korrekt indekserede mails markeret "fejlet" | En fejlet bekræftelse (ack) ved nedlukning blev talt som indekseringsfejl | Ack-fejl er ikke en fejl; "indekseret" kan aldrig blive til "fejlet" |
| `._1.txt` m.fl. blev til "mails" | macOS' `tar` pakker skjulte metadatafiler med | `COPYFILE_DISABLE=1` og Intake ignorerer `._`-filer |

## Begrænsninger

- **RabbitMQ bruger `emptyDir`:** genstartes RabbitMQ-pod'en, mistes beskeder i køen. Mails, der var afleveret,
  står dog stadig som "afleveret" i statuslisten, og CronJob'et `genoptag` sender dem automatisk igen inden for
  ca. 2–4 minutter. En PVC til RabbitMQ ville undgå forsinkelsen.
- **Mails på noden (`hostPath`):** virker med én minikube-node. Med flere noder skal mailene ligge på delt lager
  (fx en ReadWriteMany-volume eller objektlager).
- **Alt på én maskine:** Z-skaleringens fulde gevinst kræver shards på flere noder.
- Én database-replica pr. shard: dør en shard-pod, er dens personers mails ikke søgbare, til Kubernetes har startet den igen.
