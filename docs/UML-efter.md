# UML – det skalerede system (efter)

> AI (Claude): lavet ud fra `k8s/`, `docker-compose.yml` og koden. Gennemgå diagrammerne, så I kan forklare hvert element.
> Billederne ligger i `docs/uml-efter/`. Mermaid-kilden står sammenklappet under hvert billede.

Systemet har **to spor**, der er adskilt fra hinanden:

- **Aflevering** (blå): nye mails kommer ind og bliver søgbare – asynkront via en kø.
- **Søgning** (grøn): advokaten søger i alle mails – synkront, svar på under 1 s.

Diagram 1 viser sporene uden tekniske detaljer. Diagram 2 og 3 viser, hvor delene kører.

| Farve | Lag |
|---|---|
| Lilla | Brugerflade – det, advokaten bruger |
| Orange | Indeksering – kø og workers |
| Gul | Data – databaser og mails |
| Grå | Overvågning |

## 1. Overblik – de to spor

![overblik](uml-efter/1-overblik.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart LR
    adv(["👤 Advokat"])

    subgraph ui["Brugerflade"]
      udl["Siden<br/>Udleveringer"]
      sog["Siden<br/>Søgning"]
    end

    subgraph idx["Indeksering"]
      mq[["Kø<br/>(RabbitMQ)"]]
      worker["IndexWorker × N"]
    end

    subgraph data["Data"]
      katalog[("Katalog<br/>statusliste")]
      shards[("Shard 1 · 2 · 3<br/>søgeindeks")]
      cache[("Cache<br/>30 s")]
    end

    adv -- "aflevér" --> udl
    udl -- "① registrér" --> katalog
    udl -- "② læg i kø" --> mq
    mq -- "③ hent" --> worker
    worker -- "④ gem mail" --> shards
    worker -- "⑤ markér indekseret" --> katalog

    adv -- "søg" --> sog
    sog -- "Ⓐ svar i cache?" --> cache
    sog -- "Ⓑ søg i alle shards samtidig" --> shards

    classDef ui fill:#ede7f6,stroke:#5e35b1,color:#1a1a1a
    classDef idx fill:#fff3e0,stroke:#ef6c00,color:#1a1a1a
    classDef data fill:#fffde7,stroke:#f9a825,color:#1a1a1a
    classDef person fill:#ffffff,stroke:#333,color:#1a1a1a
    class udl,sog ui
    class mq,worker idx
    class katalog,shards,cache data
    class adv person
    style ui fill:#f7f4fb,stroke:#5e35b1
    style idx fill:#fffaf3,stroke:#ef6c00
    style data fill:#fffef5,stroke:#f9a825

    linkStyle 0,1,2,3,4,5 stroke:#1565c0,stroke-width:2px,color:#1565c0
    linkStyle 6,7,8 stroke:#2e7d32,stroke-width:2px,color:#2e7d32
```

</details>

**Aflevering (①–⑤):** mailene registreres først i statuslisten (①), så ingen mail kan gå tabt, selv hvis noget
crasher bagefter. Derefter lægges de i køen (②). Workers henter dem (③), gemmer dem i den shard, hvor personen
hører til (④), og markerer dem som indekseret (⑤). Først derefter fjernes beskeden fra køen (ack).

**Søgning (Ⓐ–Ⓑ):** er samme søgning lavet inden for 30 s, kommer svaret fra cachen (Ⓐ). Ellers spørges alle
shards samtidig, og svarene flettes (Ⓑ). Svarer en shard ikke inden for 2 s, vises resten med en advarsel.

## 2. Deploymentdiagram – Kubernetes

![deployment kubernetes](uml-efter/2-deployment-kubernetes.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart TB
    adv(["«device»<br/>Advokatens browser"])

    subgraph node["«device» Kubernetes-node – minikube"]
      direction TB
      subgraph ns["«namespace» soegemaskine"]
        direction TB
        subgraph lag1["Brugerflade"]
          direction LR
          web["«deployment»<br/><b>websearch × 3</b><br/>Søgning + Udleveringer"]
          intake["«pod»<br/>intake<br/>(kommandolinje)"]
        end
        subgraph lag2["Indeksering"]
          direction LR
          mq[["«deployment»<br/><b>rabbitmq</b><br/>kø + fejl-kø"]]
          worker["«deployment»<br/><b>indexworker × 4</b>"]
          genoptag["«cronjob»<br/><b>genoptag</b><br/>hvert 2. min"]
        end
        subgraph lag3["Data"]
          direction LR
          redis[("«deployment»<br/><b>redis</b><br/>fælles cache")]
          shards[("«statefulset»<br/><b>shard × 3</b><br/>søgeindeks")]
          katalog[("«statefulset»<br/><b>katalog</b><br/>statusliste")]
          mails[("«hostPath»<br/><b>/data/sag</b><br/>mails")]
        end
      end
      subgraph mon["«namespace» monitoring"]
        direction LR
        prom["Prometheus"] ~~~ graf["Grafana"] ~~~ loki["Loki"]
      end
    end

    adv -- "HTTP" --> web
    web -- "AMQP" --> mq
    intake -. "AMQP" .-> mq
    mq -- "AMQP" --> worker
    worker -- "SQL" --> shards
    worker -- "SQL" --> katalog
    worker -- "læser" --> mails
    web -- "SQL, alle samtidig" --> shards
    web -- "cache" --> redis
    genoptag -. "SQL: sidder noget fast?" .-> katalog
    genoptag -. "AMQP: send igen" .-> mq
    lag3 ~~~ mon

    classDef ui fill:#ede7f6,stroke:#5e35b1,color:#1a1a1a
    classDef idx fill:#fff3e0,stroke:#ef6c00,color:#1a1a1a
    classDef data fill:#fffde7,stroke:#f9a825,color:#1a1a1a
    classDef mon fill:#eceff1,stroke:#607d8b,color:#1a1a1a
    classDef person fill:#ffffff,stroke:#333,color:#1a1a1a
    class web,intake ui
    class mq,worker,genoptag idx
    class redis,shards,katalog,mails data
    class prom,graf,loki mon
    class adv person
    style lag1 fill:#f7f4fb,stroke:#5e35b1
    style lag2 fill:#fffaf3,stroke:#ef6c00
    style lag3 fill:#fffef5,stroke:#f9a825
    style mon fill:#f5f7f8,stroke:#607d8b
    style ns fill:#ffffff,stroke:#999
    style node fill:#fafafa,stroke:#666

    linkStyle 3,5,6,7,8 stroke:#1565c0,stroke-width:2px,color:#1565c0
    linkStyle 4 stroke:#1565c0,stroke-width:1px,color:#1565c0
    linkStyle 9,10 stroke:#2e7d32,stroke-width:2px,color:#2e7d32
    linkStyle 11,12 stroke:#c62828,stroke-width:1.5px,color:#c62828
```

</details>

- **Blå pile = aflevering, grønne = søgning, røde stiplede = automatisk genoptagelse.** Websiden skriver også til katalog og læser mails (udeladt for
  overskuelighedens skyld).
- `genoptag` (CronJob) kører hvert 2. minut: står der mails i `afleveret` i kataloget i over 2 min, mens køen er
  tom, er de gået tabt fra køen – og sendes igen. Kataloget er sandheden, køen er kun transport.
- `intake` er et alternativ til siden Udleveringer: samme kode, men fra kommandolinjen (`kubectl exec`).
- Overvågning: Prometheus henter `/metrics` fra websearch, indexworker og rabbitmq. Workers sender logs til Loki.
  Grafana viser begge dele. Installeret med Helm.

## 3. Deploymentdiagram – Docker Compose

![deployment docker compose](uml-efter/3-deployment-docker-compose.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart TB
    adv(["«device»<br/>Advokatens browser"])

    subgraph mac["«device» Udviklerens Mac"]
      direction TB
      subgraph docker["«execution environment» Docker Compose"]
        direction TB
        subgraph lag1["Brugerflade"]
          direction LR
          web["«container»<br/><b>websearch</b><br/>:5200"]
        end
        subgraph lag2["Indeksering"]
          direction LR
          mq[["«container»<br/><b>rabbitmq</b><br/>:5673"]]
          worker["«container»<br/><b>indexworker × 4</b>"]
          genoptager["«container»<br/><b>genoptager</b><br/>hvert 2. min"]
        end
        subgraph lag3["Data"]
          direction LR
          shards[("«container»<br/><b>shard-1 · 2 · 3</b><br/>:5441–5443")]
          katalog[("«container»<br/><b>postgres</b> (katalog)<br/>:5433")]
        end
        subgraph mon["Overvågning"]
          direction LR
          prom["prometheus :9090"] ~~~ graf["grafana :3000"] ~~~ loki["loki :3100"]
        end
      end
      mails[("«folder»<br/><b>Data/sag</b><br/>mails")]
    end

    adv -- "HTTP" --> web
    web -- "AMQP" --> mq
    mq -- "AMQP" --> worker
    worker -- "SQL" --> shards
    worker -- "SQL" --> katalog
    worker -- "læser" --> mails
    web -- "SQL, alle samtidig" --> shards
    genoptager -. "SQL: sidder noget fast?" .-> katalog
    genoptager -. "AMQP: send igen" .-> mq
    lag3 ~~~ mon

    classDef ui fill:#ede7f6,stroke:#5e35b1,color:#1a1a1a
    classDef idx fill:#fff3e0,stroke:#ef6c00,color:#1a1a1a
    classDef data fill:#fffde7,stroke:#f9a825,color:#1a1a1a
    classDef mon fill:#eceff1,stroke:#607d8b,color:#1a1a1a
    classDef person fill:#ffffff,stroke:#333,color:#1a1a1a
    class web ui
    class mq,worker,genoptager idx
    class shards,katalog,mails data
    class prom,graf,loki mon
    class adv person
    style lag1 fill:#f7f4fb,stroke:#5e35b1
    style lag2 fill:#fffaf3,stroke:#ef6c00
    style lag3 fill:#fffef5,stroke:#f9a825
    style mon fill:#f5f7f8,stroke:#607d8b
    style docker fill:#ffffff,stroke:#999
    style mac fill:#fafafa,stroke:#666

    linkStyle 3,4,5,6,7 stroke:#1565c0,stroke-width:2px,color:#1565c0
    linkStyle 8 stroke:#2e7d32,stroke-width:2px,color:#2e7d32
    linkStyle 9,10 stroke:#c62828,stroke-width:1.5px,color:#c62828
```

</details>

**Forskelle fra Kubernetes:**

| | Kubernetes | Docker Compose |
|---|---|---|
| websearch | 3 kopier | 1 kopi |
| Resultat-cache | Redis (fælles for alle web-kopier) | i websidens hukommelse |
| indexworker | 4 kopier, `kubectl scale` | 4 kopier, `docker compose up --scale indexworker=N` |
| Dør en del | startes automatisk igen (selvheling) | `restart: unless-stopped` – kun ved crash |
| Genoptagelse af tabte mails | CronJob `genoptag` hvert 2. min | service `genoptager` (løkke hvert 2. min) |
| Bruges til | driftsmiljøet | udvikling og hurtig opstart |

## Hvad diagrammerne viser

| Element | Akse / princip | Hvorfor |
|---|---|---|
| `indexworker × N` | **X-skalering** | Ens, tilstandsløse workers deler køen (competing consumers) |
| `websearch × 3` | **X-skalering** | Flere advokater kan søge samtidig |
| `shard × 3` | **Z-skalering** | Hver shard er sin egen database med nogle af personernes mails |
| `katalog` adskilt fra shards | **Y-skalering (data)** | Statusliste og shard-kort er adskilt fra søgeindekset |
| Aflevering og søgning er to spor | **Y-skalering + asynkront design** | Indeksering kører via en kø og påvirker ikke søgningen |
| `redis` | **Caching** | Fælles resultat-cache, så web-kopierne ikke har hver sin |
| Timeout pr. shard | **Fejlisolering** | En shard, der hænger, stopper ikke hele søgningen |
| `genoptag` (CronJob) / `genoptager` | **Selvheling (K3)** | Mails, der mistes i køen, findes via kataloget og sendes igen automatisk |
| Overvågning | **Design til overvågning** | Prometheus henter metrikker, Loki samler logs, Grafana viser dem |

### Kommunikation

| Fra → til | Protokol | Hvorfor |
|---|---|---|
| Browser → websearch | HTTP + SignalR (Blazor) | |
| websearch / intake → rabbitmq → indexworker | **AMQP** | Asynkront. Ack sikrer, at en besked først slettes, når mailen er gemt |
| indexworker / websearch → databaser | SQL (Postgres) | |
| Prometheus → indexworker / websearch / rabbitmq | HTTP, `/metrics` hvert 5. s | |
| indexworker → Loki | HTTP (NLog) | |

### Begrænsninger

- **Én maskine:** begge miljøer kører på én maskine. Z-skaleringens fulde gevinst kræver shards på flere noder.
- **Mails på disken (`hostPath` / `Data/sag`):** virker kun med én node. Med flere skal mailene ligge på delt lager.
- **Én database pr. shard:** dør en shard, er dens personers mails ikke søgbare, til den er startet igen.
  Søgningen fortsætter dog med de andre shards og viser en advarsel.
- **RabbitMQ i Kubernetes gemmer ikke køen på disk (`emptyDir`):** genstarter den, mistes beskederne i køen.
  Statuslisten har dem stadig, og `genoptag` sender dem automatisk igen inden for ca. 2–4 minutter.
  Det kan altså forsinke enkelte mails, men ingen går tabt. En PersistentVolume til RabbitMQ ville undgå forsinkelsen.
