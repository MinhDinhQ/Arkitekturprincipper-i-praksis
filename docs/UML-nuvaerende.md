# UML – det nuværende system (før skalering)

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
    direction LR

    class Crawler {
        -words: Dictionary
        +IndexFilesIn(mappe)
    }
    class IndexerDatabase["DatabaseSqlite (indexer)"] {
        +InsertDocument(doc)
        +InsertAllWords(words)
    }

    class Home {
        <<WebSearch>>
        -SearchAsync()
    }
    class SearchLogic {
        +Search(query, maxAmount) SearchResult
    }
    class SearchDatabase["DatabaseSqlite (søgning)"] {
        -mWords: Dictionary
        +GetWordIds(query)
        +GetDocuments(wordIds)
    }
    class SearchResult {
        +Hits: int
        +DocumentHits: List
    }
    class BEDocument {
        +mUrl: string
    }

    Crawler --> IndexerDatabase
    Home --> SearchLogic
    SearchLogic --> SearchDatabase
    SearchLogic ..> SearchResult : returnerer
    SearchResult --> BEDocument
```

</details>

- **Indeksering:** `Crawler` læser filerne og gemmer dem via databaseklassen.
- **Søgning:** `Home` (websiden) kalder `SearchLogic`, som slår op i databasen og returnerer et `SearchResult`.
- Begge sider har både en SQLite- og en Postgres-version af databaseklassen. Kun SQLite er vist.

**Problemer:**
- `Crawler` holder ord-id'er i hukommelsen (`words`), så der kun kan køre én indexer.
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
