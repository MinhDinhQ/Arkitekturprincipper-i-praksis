# UML – det nuværende system (før skalering)

> **3-lagsarkitektur — før og nu:** [101-arkitektur.mmd](uml-nuvaerende/101-arkitektur.mmd). Grå viser basisarkitekturen; blå viser videreudviklingen. X = flere workers, Y = opdeling i programmer, Z = søgedata fordelt på shards.

> AI (Claude): lavet ud fra koden på `main`. Gennemgå diagrammerne, så I kan forklare hvert element.
> Billederne ligger i `docs/uml-nuvaerende/`. Mermaid-kilden står sammenklappet under hvert billede.

Systemet består af tre programmer, der kører på én maskine og deler én database:

| Program | Rolle |
|---|---|
| `indexer` | Læser alle mails og bygger søgeindekset |
| `ConsoleSearch` | Søgelogikken + en konsol til at søge |
| `WebSearch` | Websiden til advokaterne. Bruger søgelogikken fra ConsoleSearch. |

## 1. Klassediagram

![klassediagram](uml-nuvaerende/1-klassediagram.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
classDiagram
    direction TB

    %% ---------- Indeksering ----------
    class Crawler {
        -words: Dictionary~string,int~
        -documentCounter: int
        +IndexFilesIn(mappe)
    }
    class IndexerIDatabase["IDatabase (indexer)"] {
        <<interface>>
        +InsertDocument(doc)
        +InsertAllWords(words)
        +InsertAllOcc(docId, wordIds)
    }
    class IndexerDatabase["DatabaseSqlite (indexer)"] {
        -connection: SqliteConnection
    }

    %% ---------- Søgning ----------
    class Home {
        <<WebSearch>>
        -SearchAsync()
    }
    class SearchLogic {
        +Search(query, maxAmount) SearchResult
    }
    class SearchIDatabase["IDatabase (søgning)"] {
        <<interface>>
        +GetWordIds(query)
        +GetDocuments(wordIds)
    }
    class SearchDatabase["DatabaseSqlite (søgning)"] {
        -mWords: Dictionary
    }
    class SearchResult {
        +Hits: int
        +DocumentHits: List
    }
    class BEDocument {
        +mUrl: string
    }

    Crawler --> IndexerIDatabase : bruger
    IndexerIDatabase <|.. IndexerDatabase : implementerer
    Home --> SearchLogic : bruger
    SearchLogic --> SearchIDatabase : bruger
    SearchIDatabase <|.. SearchDatabase : implementerer
    SearchLogic ..> SearchResult : returnerer
    SearchResult --> BEDocument

    note for Crawler "Ord- og dokument-id'er tælles op i RAM<br>→ kun én indexer ad gangen"
    note for IndexerDatabase "Starter med DROP TABLE → alt indekseres forfra<br>3 separate inserts pr. mail → halve dokumenter ved crash"
```

</details>

- **Indeksering:** `Crawler` læser filerne og gemmer dem via databaseklassen.
- **Søgning:** `Home` (websiden) kalder `SearchLogic`, som slår op i databasen og returnerer et `SearchResult`.
- Begge sider kender kun interfacet `IDatabase`. Der findes både en SQLite- og en Postgres-version; kun SQLite er vist. Det er derfor, vi senere kunne skifte til Postgres uden at røre `SearchLogic` (strategy-mønstret).

**Problemer:**
- `Crawler` holder ord-id'er (`words`) og dokument-id'er (`documentCounter`) i hukommelsen, så der kun kan køre én indexer (K2).
- `DatabaseSqlite (indexer)` starter med `DROP TABLE`, så hele sagen indekseres forfra ved hver udlevering (K1).
- Hver mail gemmes med tre separate kald (`InsertDocument`, `InsertAllWords`, `InsertAllOcc`) uden fælles transaktion, så et crash giver halve dokumenter (K3).
- `mWords` er en cache af hele ordbogen, som aldrig opdateres.

## 2. Databaseskema

![databaseskema](uml-nuvaerende/2-databaseskema.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
erDiagram
    document ||--o{ Occ : "indeholder"
    word ||--o{ Occ : "forekommer i"
    document {
        int id PK
        text url
    }
    word {
        int id PK
        text name
    }
    Occ {
        int wordId FK
        int docId FK
    }
```

</details>

Et omvendt indeks: `Occ` gør det hurtigt at finde "hvilke dokumenter indeholder ordet X?".

## 3. Objektdiagram – en advokat har søgt

![objektdiagram](uml-nuvaerende/3-objektdiagram.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
classDiagram
    direction LR

    class home["home : Home"] {
        query = "gas price"
    }
    class logic["logic : SearchLogic"]
    class db["db : DatabaseSqlite"] {
        mWords = 31.079 ord
    }
    class result["result : SearchResult"] {
        Hits = 486
    }

    home --> logic
    logic --> db
    home --> result
```

</details>

## 4. Deploymentdiagram

![deploymentdiagram](uml-nuvaerende/4-deploymentdiagram.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart LR
    browser["«device»<br/>Advokatens browser"]

    subgraph server["«device» Server"]
        web["WebSearch"]
        indexer["indexer"]
        db[("SQLite-database")]
        files[("Mails (.txt)")]
    end

    browser -- HTTP --> web
    web --> db
    indexer -- "sletter og skriver alt forfra" --> db
    indexer -- læser --> files
```

</details>

Alt kører på én server, og indexer og websiden deler samme databasefil.

## 5. Sekvensdiagram – indeksering

![sekvens indeksering](uml-nuvaerende/5-sekvens-indeksering.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
sequenceDiagram
    actor Drift
    participant Indexer
    participant DB as Database
    participant Filer

    Drift->>Indexer: start
    Indexer->>DB: slet alle tabeller
    loop for alle filer (også gamle)
        Indexer->>Filer: læs fil
        Indexer->>DB: gem dokument og ord
    end
    Indexer-->>Drift: færdig
```

</details>

Hver ny udlevering kræver, at **alt** indekseres forfra. Crasher indexeren undervejs, ved ingen hvilke filer der mangler.

## 6. Sekvensdiagram – søgning

![sekvens søgning](uml-nuvaerende/6-sekvens-soegning.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
sequenceDiagram
    actor Advokat
    participant Web as WebSearch
    participant Logic as SearchLogic
    participant DB as Database

    Advokat->>Web: søg "gas price"
    Web->>Logic: Search(ord)
    Logic->>DB: find dokumenter
    DB-->>Logic: dokumenter
    Logic-->>Web: SearchResult
    Web-->>Advokat: resultater
```

</details>

## 7. 3-lagsarkitektur

![3-lagsarkitektur](uml-nuvaerende/7-tre-lag.png)

<details><summary>Mermaid-kilde</summary>

```mermaid
flowchart TB
    p["<b>Præsentationslag</b><br/>WebSearch · ConsoleSearch"]
    b["<b>Forretningslag</b><br/>SearchLogic · Crawler"]
    d["<b>Dataadgangslag</b><br/>DatabaseSqlite / DatabasePostgres"]
    data[("<b>Data</b><br/>SQLite · mails på disk")]

    p --> b --> d --> data
```

</details>

**Lagbrud i koden:**
1. ConsoleSearch og indexer opretter selv databaseklassen. Præsentationen kender altså dataadgangslaget.
2. WebSearch læser mailfiler direkte fra disk og springer de to nederste lag over.
3. Crawler tildeler id'er selv, selvom det hører til i databasen.

Alle lag kører i **samme proces**. Skal de kunne skaleres hver for sig, skal de deles ud i separate processer (y-skalering).

## 8. Systemdiagram – Kubernetes-deployment

Diagrammet er bygget op som deploymentbilledet: brugere og sagsfiler står til venstre, systemets
applikationer, indeksering og data ligger i adskilte grupper, og overvågning står for sig. De få pile viser
kun hovedvejene gennem systemet.

Den redigerbare Mermaid-kilde ligger i [8-system.mmd](uml-nuvaerende/8-system.mmd) og vises her:

```mermaid
flowchart LR
    browser["<b>Advokat</b><br/>Browser"]
    files[("<b>Sagsfiler</b><br/>Mails")]
    subgraph machine["SØGESYSTEM · MINIKUBE"]
      direction LR
      subgraph application["APPLIKATION"]
        direction TB
        web["<b>WebSearch</b><br/>3 instanser<br/><small>Søgning og udleveringer</small>"]
        intake["<b>Intake</b><br/><small>Modtager nye mails</small>"]
      end
      subgraph processing["INDEKSERING"]
        direction TB
        queue[["<b>RabbitMQ</b><br/><small>Arbejdskø</small>"]]
        workers["<b>IndexWorker</b><br/>4 instanser"]
        queue --> workers
      end
      subgraph storage["SAGSDATA"]
        direction TB
        subgraph shards["SØGEINDEKS · 3 SHARDS"]
          direction LR
          shard0[("Shard 1<br/>Postgres")]
          shard1[("Shard 2<br/>Postgres")]
          shard2[("Shard 3<br/>Postgres")]
        end
        catalog[("Katalog<br/><small>Status og shard-kort</small>")]
      end
      subgraph observability["DRIFT"]
        direction TB
        prometheus["Prometheus"]
        grafana["Grafana"]
        prometheus --> grafana
      end
      web --> shards
      workers --> shards
      intake --> queue
      workers --> catalog
    end
    browser --> web
    files --> intake
    classDef person fill:#e9f2f8,stroke:#477b9e,color:#18394f,stroke-width:1.5px
    classDef service fill:#e8f0fa,stroke:#557da9,color:#203b5c,stroke-width:1.2px
    classDef queue fill:#fff0df,stroke:#bd8050,color:#56371f,stroke-width:1.5px
    classDef database fill:#e7f1e9,stroke:#63876b,color:#294331,stroke-width:1.2px
    classDef monitoring fill:#f0ebf7,stroke:#8772a1,color:#45365d,stroke-width:1px
    class browser,files person
    class web,intake,workers service
    class queue queue
    class shard0,shard1,shard2,catalog database
    class prometheus,grafana monitoring
    style machine fill:#ffffff,stroke:#737980,stroke-width:1.5px
    style application fill:#f4f8fc,stroke:#b9cbe0,stroke-width:1px
    style processing fill:#fff8f1,stroke:#e0c5a9,stroke-width:1px
    style storage fill:#f3f8f4,stroke:#bfd0c2,stroke-width:1px
    style observability fill:#f7f4fa,stroke:#d1c8dc,stroke-width:1px
    style shards fill:#eaf3ec,stroke:#9fb9a4,stroke-width:1px
    linkStyle default stroke:#5e646b,stroke-width:1.4px
```

**Skaleringsakser:** WebSearch og IndexWorker kan replikeres horisontalt (X). Søgeindekset er fordelt på tre
selvstændige shards (Z). Kataloget holder styr på afleveringer og hvilken shard hver person tilhører.

**Begrænsning:** diagrammet viser et undervisnings-/minikube-miljø på én node. Mails ligger på `hostPath`, og
RabbitMQ bruger midlertidigt lager; løsningen kræver derfor delt fillager og persistent kø-storage, før den kan
flyttes til et reelt multi-node driftsmiljø.
