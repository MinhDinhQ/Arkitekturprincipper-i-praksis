# Søgemaskinen – arkitektur og opgaveløsninger

## Overblik

```
                        ┌──────────────┐
 ConsoleSearch ──┐      │ LoadBalancer │      ┌─ SearchAPI #1 ─┐
                 ├────► │   (API)      │ ───► ├─ SearchAPI #2 ─┼──► SQLite: medium
 WebSearch ──────┘      │ strategi:    │      └─ SearchAPI #3 ─┘    (eller shard A + shard B)
 (Blazor)               │ RR/random/LC │
                        └──────────────┘
 Indexer ─────────────────────────────────────────────────────────► SQLite-filer i Data/
```

| Projekt | Rolle |
|---|---|
| `Shared` | Kontrakten `ISearchLogic`, DTO'erne (`SearchResult`, `DocumentHit`, `BEDocument`) og `SearchApiProxy` |
| `SearchAPI` | Søgelogikken som tilstandsløst Web API (`GET /api/search`, `GET /api/info`, `GET /metrics`) |
| `LoadBalancer` | x-skalering af SearchAPI med udskiftelig skeduleringsstrategi |
| `ConsoleSearch` | Konsol-klient – kun brugerflade + factory + proxy |
| `WebSearch` | Blazor Server web-app – samme proxy som konsollen |
| `indexer` | Uændret logik; kan nu tage database-fil og foldere som argumenter |

Porte lokalt: LoadBalancer **5100**, SearchAPI **5101–5103**, WebSearch **5200**.

---

## Opgave 3 – y-skalering af ConsoleSearch

Fulgt roadmap'en fra slides (*Modul 3 – en roadmap for y-scale*):

1. **Interface + factory:** `Shared/ISearchLogic.cs` og `ConsoleSearch/SearchLogicFactory.cs`.
   `App` kender kun `ISearchLogic`.
2. **Kopier koden og byg et API:** `SearchLogic`, `IDatabase` og databaseklasserne er flyttet
   (med `git mv`) til `SearchAPI`. `SearchController` udstiller `GET /api/search?query=...&maxAmount=...`.
3. **Proxy:** `Shared/Proxy/SearchApiProxy.cs` implementerer `ISearchLogic` med HTTP-kald.
   Factoryen returnerer proxyen.

Undervejs:
- `DatabaseSqlite` og `DatabasePostgres` var identiske bortset fra connection-typen. De er slået
  sammen til `SqlDatabase` (ADO.NET `DbConnection`) + `DatabaseFactory`.
- Databaseklassen er gjort **trådsikker** (en pooled connection pr. kald, ordbogen caches med
  `Lazy<T>`), da API'et betjener mange samtidige forespørgsler.
- `BEDocument` har fået properties i stedet for public fields, så den kan serialiseres som JSON.

## Opgave 4 – web-app (Blazor)

`WebSearch` er en Blazor Web App (Interactive Server). Siden `Components/Pages/Home.razor` viser
hits, score (andel af søgeordene i dokumentet, jf. kravene i casen), manglende ord og hvilken
SearchAPI-instans der svarede. Den bruger samme `SearchApiProxy` som konsollen. URL'en sættes
med `SearchApiUrl` i `appsettings.json`.

## Opgave 1 – x-skalering med LoadBalancer

Forudsætning: SearchAPI er **tilstandsløs**. Den eneste tilstand er en read-only cache af
ordbogen, og hver instans kan bygge den selv. Derfor kan den klones frit.

`LoadBalancer` er et API, der videresender alt under `/api/*` til en instans:

- **Skeduleringsstrategier** (`Strategies.cs`, Strategy-pattern + factory):
  - `roundrobin` – skiftevis (default)
  - `random` – tilfældig
  - `leastconnections` – færrest igangværende kald. God til søgemaskinen, fordi søgninger på
    almindelige ord er langt dyrere end søgninger på sjældne.
- **Failover:** svarer en instans ikke, markeres den syg, og kaldet prøves på en anden.
- **Health check:** `GET /api/info` hvert 5. sekund. Syge instanser kommer selv tilbage i rotation.

**Sådan ser man at det virker:**

| | |
|---|---|
| `GET /loadbalancer/status` | strategi + antal kald, aktive kald, fejl og helbred pr. instans |
| `PUT /loadbalancer/strategy/{navn}` | skift strategi i drift |
| `POST /loadbalancer/services` `{"url": "..."}` / `DELETE /loadbalancer/services?url=...` | tilføj/fjern instanser i drift |
| Response headers | `X-LoadBalancer-Backend`, `X-LoadBalancer-Strategy`, `X-Instance-Id` |
| `servedBy` i resultatet | vises i både konsol og web-app |

I Kubernetes er det Kubernetes' Service, der loadbalancerer mellem pods (se `k8s/`). Vores egen
LoadBalancer bruges i docker-compose og lokalt.

## Opgave 6.1 – opsplitning af data (én database pr. dokument)

> Opgaven kalder det y-skalering af data. I skaleringskuben fra slides (*split på rækkeniveau,
> samme skema – forskelligt indhold*) er det en **z-skalering** (sharding).

**Data:** `seData copy/medium` indeholder kun én bruger (`allen-p`, 3.034 mails). Der splittes
derfor på mail-mapper i stedet for brugere (`scripts/index-shards.sh`):

| Shard | Mapper | Dokumenter |
|---|---|---|
| A | `_sent_mail`, `all_documents`, `contacts`, `deleted_items`, `discussion_threads` | 2.005 |
| B | `inbox`, `notes_inbox`, `sent`, `sent_items`, `straw` | 1.029 |

Hvert dokument er i præcis én database (2.005 + 1.029 = 3.034). Indexerens logik er ikke ændret.

### Overvejede arkitekturløsninger

Fælles for alle: kravet om **100 % recall** betyder, at en søgning skal ramme *alle* shards.
Der findes ingen partitionsnøgle i en fritekst-søgning at route på.

**A. Fletning i SearchAPI (scatter–gather i logiklaget)** – *implementeret*
`ShardedSearchLogic` holder én `SearchLogic` pr. database, spørger dem parallelt og fletter.
- + Ingen ny komponent. Klienter og LoadBalancer er uændrede, og API'et kan stadig x-skaleres.
- − Alle instanser skal kende og have forbindelse til alle shards. Svartiden bestemmes af den langsomste shard.

**B. Én SearchAPI pr. shard + en "reception"/aggregator-service**
Som z-scale-figuren i slides: Reception → (Logic → Data A), (Logic → Data B).
- + Shards er uafhængige og kan x-skaleres hver for sig (fx flere instanser af den store shard).
- − Ekstra netværkshop og én komponent mere at drifte.
- *Bemærk:* `ShardedSearchLogic` tager en liste af `ISearchLogic`. Giver man den
  `SearchApiProxy`-objekter i stedet for lokale `SearchLogic`, er det løsning B. Fletningen
  genbruges uændret.

**C. Fletning i databaselaget** (fx Postgres-partitionering / Citus)
- + Gennemsigtigt for koden.
- − Leverandørspecifikt, og dokument- og ord-id'er skal være globalt unikke. Det er de ikke i dag,
  da hver indexer-kørsel starter forfra.

**Valg: A**, fordi den er enklest og passer med at søgningen altid skal ramme alle shards. B er
det naturlige næste skridt, hvis shards skal skaleres uafhængigt (fx i eksamensprojektet).

### Fletningen

Ord- og dokument-id'er er lokale for hver shard, så der flettes på `SearchResult`-niveau:
- `Hits` = summen (et dokument findes kun ét sted)
- `DocumentHits` = de samlet set bedste `maxAmount`. Det er nok, at hver shard leverer sine top-`maxAmount`.
- `Ignored` = **fællesmængden**: et ord er kun ignoreret, hvis ingen shard kender det.

**Verificeret:** For flere forespørgsler (også med ord, der kun findes i én shard) giver sharded
søgning *præcis* samme hits, dokumenter, scorer og manglende ord som søgning i den samlede database.

---

## Drift, monitorering og test (understøtter M7–M9)

| Fil | Indhold |
|---|---|
| `*/Dockerfile`, `docker-compose.yml` | 3× SearchAPI + LoadBalancer + WebSearch. Netværk: `frontend` (web↔LB) og `backend` (LB↔API). Databaserne mountes read-only. |
| `docker-compose.sharded.yml` | Override til opgave 6.1 |
| `k8s/` | Deployment/Service til SearchAPI (3 replicas, readinessProbe, rolling update) og WebSearch + ServiceMonitor til Prometheus |
| `SearchAPI/SearchMetrics.cs` | OpenTelemetry-metrikker: `search_requests_total`, `search_failures_total`, `search_duration` (histogram), `search_hits` + ASP.NET Core- og runtime-metrikker på `/metrics` |
| `scripts/load-test.sh` | Stress-test: antal kald, HTTP-koder, gns./p50/p95/max svartid |

Verificeret: summen af `search_requests_total` på instanserne (99 + 101) = antal kald fra
load-testen (200).

**Kendte begrænsninger**
- Blazor Server holder tilstand pr. bruger (SignalR-circuit). Skal WebSearch køre i flere
  replicas, kræver det sticky sessions.
- LoadBalanceren er selv et single point of failure. Den kan x-skaleres bag en DNS/ingress.
- SQL'en bygges med strengsammensætning (som i den oprindelige kode). Kun heltal indsættes, så
  der er ingen injection-risiko lige nu, men parametre ville være mere robust.

---

## Opsætning på en ny maskine (gruppemedlemmer)

Data og databaser ligger **ikke** i git. Hver person gør én gang:

1. `git clone https://github.com/MinhDinhQ/Arkitekturprincipper-i-praksis.git`
2. Hent datasættet `seData` (fra kurset, eller en zip af `seData copy/medium` fra en i gruppen), og læg det som
   `~/Desktop/seData copy/medium`. Ligger det et andet sted, sæt `SEDATA` til mappen der *indeholder* `medium`:
   `export SEDATA="/sti/til/seData"`
3. Byg databaserne (ca. 15 sek. pr. stk.) – de havner i `<repo>/Data/`:
   ```bash
   ./scripts/index-medium.sh
   ./scripts/index-shards.sh
   ```
   På Windows (uden Git Bash):
   `dotnet run --project indexer -- Data/searchDBmedium.db "C:\sti\til\seData\medium"`
4. Kør som beskrevet nedenfor, fx `docker compose up --build`, og åbn http://localhost:5200.

*Genvej:* I stedet for trin 2–3 kan man få de færdige `.db`-filer fra en i gruppen og lægge dem i `<repo>/Data/`.
Søgningen virker, men stierne i resultaterne peger på den maskine, der indekserede.

## Sådan kører du det

```bash
# 1. Byg indekset (kun første gang) - læser ~/Desktop/seData copy/medium
./scripts/index-medium.sh          # -> Data/searchDBmedium.db
./scripts/index-shards.sh          # -> Data/searchDB-shardA.db + shardB.db (opgave 6.1)

# 2a. Alt i Docker
docker compose up --build
docker compose -f docker-compose.yml -f docker-compose.sharded.yml up --build   # sharded

# 2b. Eller lokalt i hver sin terminal
dotnet run --project SearchAPI                                    # :5101
dotnet run --project SearchAPI --urls http://localhost:5102       # flere instanser
ASPNETCORE_ENVIRONMENT=Sharded dotnet run --project SearchAPI --urls http://localhost:5103
dotnet run --project LoadBalancer                                 # :5100
dotnet run --project WebSearch                                    # :5200

# 3. Klienter og test
dotnet run --project ConsoleSearch                  # via LoadBalanceren
dotnet run --project ConsoleSearch -- http://localhost:5101/   # direkte til én instans
curl localhost:5100/loadbalancer/status
./scripts/load-test.sh http://localhost:5100 200 10
```


docker compose up --build

dotnet run --project SearchAPI        # terminal 1 – søge-API på :5101
dotnet run --project LoadBalancer     # terminal 2 – på :5100
dotnet run --project WebSearch        # terminal 3 – web-appen, åbner selv browseren på :5200
