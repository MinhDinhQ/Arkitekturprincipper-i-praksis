# UML – det skalerede system (efter)

> AI (Claude): lavet ud fra `k8s/`, `docker-compose.yml` og koden. Gennemgå diagrammerne, så I kan forklare hvert element.
> Billederne ligger i `docs/uml-efter/`. Mermaid-kilden står sammenklappet under hvert billede.

Systemet kan køre i to miljøer:

| Miljø | Bruges til | Start |
|---|---|---|
| **Kubernetes** (minikube) | Driftsmiljøet – skalering, selvheling, overvågning | `./k8s/deploy.sh` |
| **Docker Compose** | Udvikling og hurtig opstart | `docker compose up -d` |

## 1. Deploymentdiagram – Kubernetes

![deployment kubernetes](uml-efter/1-deployment-kubernetes.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart TB
    adv["«device» Advokatens browser"]
    drift["«device» Drift (kubectl)"]

    subgraph node["«device» Kubernetes-node (minikube på udviklerens Mac)"]
      direction TB
      subgraph ns["«namespace» soegemaskine"]
        direction TB
        web["«deployment» websearch × 3<br/>søgning + brugerflade"]
        intake["«pod» intake<br/>afleverer udleveringer"]
        redis["«deployment» redis<br/>resultat-cache"]
        mq["«deployment» rabbitmq<br/>kø + fejl-kø"]
        worker["«deployment» indexworker × 4<br/>indeksering"]
        shards[("«statefulset» shard × 3<br/>søgeindeks pr. person")]
        katalog[("«statefulset» katalog<br/>statusliste + shard-kort")]
        mails[("«hostPath» /data/sag<br/>udleverede mails")]
      end
      subgraph mon["«namespace» monitoring (Helm)"]
        direction LR
        prom["Prometheus"] --- graf["Grafana"] --- loki["Loki"]
      end
    end

    adv -- "HTTP (sticky session)" --> web
    drift -- "kubectl exec" --> intake
    web --> redis
    web -- "SQL, alle shards parallelt" --> shards
    intake -- AMQP --> mq
    mq -- AMQP --> worker
    worker -- SQL --> shards
    worker -- SQL --> katalog
    intake -- SQL --> katalog
    worker -. læser .-> mails
    ns -. "metrikker (/metrics) og logs" .-> mon
```

</details>

## 2. Deploymentdiagram – Docker Compose

![deployment docker compose](uml-efter/2-deployment-docker-compose.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart TB
    adv["«device» Advokatens browser"]

    subgraph mac["«device» Udviklerens Mac"]
      direction TB
      subgraph net[".NET (dotnet run)"]
        direction LR
        intake["«artifact» Intake.dll"]
        worker["«artifact» IndexWorker.dll × N<br/>/metrics på 9100+N"]
      end
      subgraph docker["«execution environment» Docker Compose"]
        direction TB
        web["«container» websearch<br/>:5200"]
        mq["«container» rabbitmq<br/>:5673"]
        shards[("«container» shard-1 · shard-2 · shard-3<br/>:5441–5443")]
        katalog[("«container» postgres (katalog)<br/>:5433")]
        subgraph mon["Overvågning"]
          direction LR
          prom["prometheus :9090"] --- graf["grafana :3000"] --- loki["loki :3100"]
        end
      end
      mails[("«folder» Data/sag<br/>udleverede mails")]
    end

    adv -- HTTP --> web
    intake -- AMQP --> mq
    mq -- AMQP --> worker
    worker -- SQL --> shards
    worker -- SQL --> katalog
    intake -- SQL --> katalog
    web -- "SQL, parallelt" --> shards
    worker -. læser .-> mails
    web -. "læser (monteret)" .-> mails
```

</details>

Prometheus henter `/metrics` fra websearch, rabbitmq og IndexWorkers (via `host.docker.internal`), og
IndexWorkers sender logs til Loki. Pilene er udeladt for overskuelighedens skyld.

**Forskelle fra Kubernetes:** Intake og IndexWorker kører med `dotnet run` uden for Docker, der er ingen Redis
(resultat-cachen ligger i websidens hukommelse), kun én web-instans, og intet starter automatisk igen, hvis det dør.

## Hvad diagrammerne viser

| Element | Akse / princip | Hvorfor |
|---|---|---|
| `indexworker × N` | **X-skalering** | Ens, tilstandsløse workers deler køen |
| `websearch × 3` (Kubernetes) | **X-skalering** | Flere advokater kan søge samtidig. Sticky sessions, da Blazor holder tilstand pr. bruger |
| `shard × 3` | **Z-skalering** | Hver shard er sin egen database med nogle af personernes mails |
| `katalog` adskilt fra shards | **Y-skalering (data)** | Statusliste og shard-kort er adskilt fra søgeindekset |
| `intake` → `rabbitmq` → `indexworker` | **Y + asynkront design** | Aflevering og indeksering er adskilt med en kø imellem |
| `redis` (Kubernetes) | **Caching** | Fælles resultat-cache, så web-pods ikke har hver sin |
| Overvågning | **Design til overvågning** | Prometheus henter metrikker, Loki samler logs, Grafana viser dem |

### Kommunikation

| Fra → til | Protokol |
|---|---|
| Browser → websearch | HTTP + SignalR (Blazor) |
| intake → rabbitmq → indexworker | AMQP |
| indexworker / websearch / intake → databaser | SQL (Postgres) |
| Prometheus → indexworker / websearch / rabbitmq | HTTP, `/metrics` hvert 5. s |
| indexworker → Loki | HTTP (NLog) |

### Begrænsninger

- **Én maskine:** begge miljøer kører på én maskine. Z-skaleringens fulde gevinst kræver shards på flere noder.
- **Mails på disken (`hostPath` / `Data/sag`):** virker kun med én node. Med flere skal mailene ligge på delt lager.
- **Én database pr. shard:** dør en shard, er dens personers mails ikke søgbare, til den er startet igen.
