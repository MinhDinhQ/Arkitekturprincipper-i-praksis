# Eksamensprojekt – E-discovery hos et advokatfirma

Projektet startede fra **underviserens oprindelige søgemaskine** – advokatfirmaets "nuværende system" – og er
derefter skaleret trin for trin. Hvert valg er begrundet med før-målingerne.

> Ugeopgaverne (LoadBalancer, Blazor, shards, Docker, Kubernetes, UML) ligger på branchen `ugeopgaver`.

## Udgangspunktet (før)

| Komponent | Hvad den gjorde | Problem i casen |
|---|---|---|
| `indexer` | Gennemlæste alle `.txt`-filer og byggede et omvendt indeks i én database | Slettede og genopbyggede **alt** hver gang · kun én instans · ved crash vidste ingen, hvad der manglede |
| `ConsoleSearch` | Søgte direkte i databasen | Søgelogik og brugerflade i samme program |

Før-systemet er målt (se `docs/Maalinger.md`), og resultaterne begrunder skaleringen. Den gamle `indexer`
er derfor fjernet fra projektet og erstattet af `Intake` + kø + `IndexWorker`.
Koden kan stadig ses i git-historikken: `git show a323787:indexer/Crawler.cs`.

## Plan: fra før til efter

| Trin | Ændring | Akse / princip | Krav |
|---|---|---|---|
| 0 | Mål udgangspunktet | – | Før-tal for K1, K2, K3, B1 |
| 1 | Kun nye mails indekseres | Nul-alternativ | K1 |
| 2 | Kø mellem "ny mail" og indeksering | Asynkront design | K1 |
| 3 | Flere indexer-workers | X-skalering · tilstandsløse komponenter | K2 |
| 4 | Bekræftelser, fejl-kø, optælling | Fejlisolering | K3 |
| 5 | Én database pr. sag | Z-skalering | B1 |
| 6 | Kubernetes + Grafana | Design til overvågning | K1, B1 i drift |

Kravene (K1–K3, B1) står i projektdefinitionen. Målinger noteres i `docs/Maalinger.md`.

## Skaleret indeksering (S2 – X-skalering)

```
Intake ──► RabbitMQ-kø ──► IndexWorker × N ──► Postgres  ◄── søgning
```

| Projekt | Rolle |
|---|---|
| `Indexing` | Fælles bibliotek: besked, ordudtræk, databaselag (`IndexStore`), køforbindelse |
| `Intake` | Finder mails i en udlevering og lægger én besked pr. mail i køen |
| `IndexWorker` | Henter mails fra køen og indekserer dem. Start flere for at skalere. |

```bash
docker compose up -d                                     # Postgres (5433) + RabbitMQ (5673, overblik på :15673)
dotnet run --project Intake -- Data/sag/medium           # læg en udlevering i køen
dotnet run --project IndexWorker -- w1                   # start én worker ...
dotnet run --project IndexWorker -- w2                   # ... og flere i nye terminaler

# Søg i det nye indeks med den eksisterende søgning (vælg 2 = Postgres)
POSTGRES_DATABASE="Host=localhost;Port=5433;Username=search;Password=search;Database=search" \
  dotnet run --project ConsoleSearch

./scripts/maaling/k2-efter-workers.sh 4                  # mål hastigheden med 4 workers
```

Hvorfor det kan skaleres: databasen tildeler ord- og dokument-id'er (før skete det i indexerens hukommelse),
så indexeren er tilstandsløs og kan klones. Køen fordeler mailene, så hver mail behandles af én worker.

## Statusliste og overvågning (S3 + observability)

**Statuslisten** (tabellen `delivery` i Postgres) har én række pr. afleveret mail: *afleveret → indekseret* eller *fejlet*.
En mail, der fejler 3 gange, markeres *fejlet* og flyttes til køen `index-files.fejlet`.

```bash
dotnet run --project Intake -- --udlevering "Udlevering 1" Data/sag/medium/allen-p   # navngiv udleveringen
dotnet run --project Intake -- --status      # status pr. udlevering, K3-regnestykket og fejlede mails
dotnet run --project Intake -- --genoptag    # send mails, der sidder fast i "afleveret", igen
#  (sker også automatisk hvert 2. min: servicen "genoptager" i compose / CronJob "genoptag" i Kubernetes)
```

**Overvågning** (startes med `docker compose up -d`):

| | Adresse | Viser |
|---|---|---|
| Grafana | http://localhost:3000 | Dashboardet "Søgemaskine · Indeksering": status, mails/s pr. worker, kølængde, tid til søgbar (K1), fejlede mails, logs |
| Prometheus | http://localhost:9090 | Metrikker fra workers (`/metrics` på port 9100+N) og RabbitMQ |
| Loki | via Grafana | Logs fra workers (NLog) |
| RabbitMQ | http://localhost:15673 | Køerne `index-files` og `index-files.fejlet` |

Hver worker har `/metrics` (Prometheus) og `/health` på port 9100+N, fx http://localhost:9101/metrics for `w1`.

| Metrik | Bruges til |
|---|---|
| `mails_indexed_total{worker}` | K2: mails pr. sekund pr. worker |
| `mails_failed_total{worker,final}` | K3: genforsøg og endelige fejl |
| `delivery_lag_seconds` (histogram) | K1: tid fra aflevering til søgbar |
| `index_duration_seconds` (histogram) | Tid pr. mail |
| `rabbitmq_queue_messages_ready{queue}` | Kølængde |

Mål K1 efter: `./scripts/maaling/k1-efter.sh 4` (afleverer udlevering 1–4 til 4 workers og måler tid til søgbar).

## Z-skalering – søgeindekset delt op pr. person

```
                          Katalog (postgres:5433): statusliste + shard_map (person → shard)
                                ▲
Intake ──► kø ──► IndexWorker × N ──► shard-1 (5441) │ shard-2 (5442) │ shard-3 (5443)
                                                        ▲
WebSearch / ConsoleSearch ── søger i alle shards parallelt og fletter resultaterne
```

- Personen findes i hver mail (`X-Origin`). Kataloget placerer en ny person i den shard med færrest personer.
- En mail gemmes først i sin shard og derefter i statuslisten. Crasher workeren imellem, gentages beskeden og
  mailen springes over i shard'en (idempotens i stedet for en fælles transaktion).
- `ShardedSearchLogic` (Shared, bruges af både ConsoleSearch og WebSearch) søger alle shards samtidig med den oprindelige `SearchLogic` og fletter.

```bash
SearchMode=shards dotnet run --project WebSearch       # websiden søger i shards (standard: sqlite = før)
dotnet run --project ConsoleSearch                     # vælg 3 = shards
dotnet run --project Intake -- --status                # viser også personer og mails pr. shard

SHARD_COUNT=1 ./scripts/maaling/k1-efter.sh 4          # alt i én shard (til sammenligning)
SHARD_COUNT=3 ./scripts/maaling/s5-soegning-shards.sh  # søgetid i den store sag
```

## Hele systemet i Docker

### Første gang (ny maskine, eller efter `docker compose down -v`)

Kræver: .NET 10 SDK, Docker Desktop (startet) og datasættet `seData copy` på skrivebordet.

```bash
git pull
./scripts/opsaetning.sh
```

Scriptet kopierer udlevering 1–4 fra `seData copy/large` ind i `Data/sag`, starter Docker og indekserer alle
50.850 mails med 4 workers (ca. 2–3 minutter). Derefter:

| | Adresse |
|---|---|
| Websiden (advokater, søger i shards) | http://localhost:5200 |
| Grafana | http://localhost:3000 |
| RabbitMQ | http://localhost:15673 |

Ligger datasættet et andet sted: `SEDATA_SRC="/sti/til/seData copy" ./scripts/opsaetning.sh`.
Windows: kør scriptet i Git Bash.

### Bagefter

```bash
docker compose up -d       # start igen - data er der stadig
docker compose down        # stop - BEHOLDER data
docker compose down -v     # stop og SLET alle databaser og køer (kør opsaetning.sh igen bagefter)
```

- `docker compose up` starter også **4 IndexWorkers**, så mails, der afleveres på siden *Udleveringer*,
  bliver indekseret med det samme. Flere workers: `docker compose up -d --scale indexworker=8`.
- Er websiden tom, så kør `./scripts/opsaetning.sh` (det springer allerede indekserede mails over).
- Websiden læser selve mailene fra disk. Stierne i databasen er stier på værtsmaskinen, så `Data`-mappen monteres
  under samme sti (`${PWD}/Data`). Kør derfor `docker compose` fra repo-roden.

## Caching

To caches i søgningen – se [docs/Caching.md](docs/Caching.md):
- **Ordbogs-cache** (fælles for alle brugere): kendte ord huskes for evigt, "findes ikke" kun i 30 s → nye ord fra
  nye udleveringer kan findes uden at genindlæse siden (S8).
- **Resultat-cache** (decorator om søgningen): samme søgning inden for 30 s besvares fra cachen.

Grafana viser søgetiden (B1) og hvor stor en andel af søgningerne, der kom fra cachen.

## Kubernetes

Hele systemet kan køre i minikube: katalog + 3 shards (StatefulSets), RabbitMQ, Redis, IndexWorker × 4,
WebSearch × 3 (sticky sessions, fælles Redis-cache) og overvågning via Helm. Se [k8s/README.md](k8s/README.md).

```bash
docker compose down && minikube start --cpus 6 --memory 6g
./k8s/deploy.sh && ./k8s/aflever.sh
```
