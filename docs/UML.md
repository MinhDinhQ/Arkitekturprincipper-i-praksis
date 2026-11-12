# UML-diagrammer – søgemaskinen

> AI (Claude): diagrammerne er genereret ud fra koden. Gennemgå dem, så I kan forklare hvert element.
> Billederne ligger i `docs/uml/`. Retter I i Mermaid-kilden, så gendan billederne med
> `npx @mermaid-js/mermaid-cli -i docs/UML.md -o docs/uml/out.md -e png` (eller se dem direkte
> med VS Code-udvidelsen *Markdown Preview Mermaid Support*).

## 1. Klassediagram – søgning (Shared, SearchAPI og klienterne)

![1-klasse-soegning](uml/1-klasse-soegning.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
classDiagram
    direction TB

    namespace Shared {
        class ISearchLogic {
            <<interface>>
            +SearchAsync(query: string[], maxAmount: int) Task~SearchResult~
        }
        class SearchApiProxy {
            -_http: HttpClient
            +SearchAsync(query, maxAmount) Task~SearchResult~
        }
        class SearchResult {
            +Query: string[]
            +Hits: int
            +DocumentHits: List~DocumentHit~
            +Ignored: List~string~
            +TimeUsed: TimeSpan
            +ServedBy: string
        }
        class DocumentHit {
            +Document: BEDocument
            +NoOfHits: int
            +Missing: List~string~
        }
        class BEDocument {
            +mId: int
            +mUrl: string
            +mIdxTime: string
            +mCreationTime: string
        }
    }

    namespace ConsoleSearch {
        class App {
            -mSearchLogic: ISearchLogic
            +Run()
        }
        class ConsoleSearchLogicFactory["SearchLogicFactory"] {
            <<static>>
            +Create(args: string[]) ISearchLogic
        }
    }

    namespace WebSearch {
        class Home {
            <<Razor component>>
            -SearchLogic: ISearchLogic
            -SearchAsync()
            -Score(hit) double
        }
    }

    namespace SearchAPI {
        class SearchController {
            -_searchLogic: ISearchLogic
            -_instance: InstanceInfo
            -_metrics: SearchMetrics
            +Search(query: string, maxAmount: int) SearchResult
            +Info() object
        }
        class SearchLogicFactory {
            <<static>>
            +Create(databases: List~DatabaseOptions~) ISearchLogic
        }
        class SearchLogic {
            -mDatabase: IDatabase
            +SearchAsync(query, maxAmount) Task~SearchResult~
            +Search(query, maxAmount) SearchResult
        }
        class ShardedSearchLogic {
            -_shards: IReadOnlyList~ISearchLogic~
            +SearchAsync(query, maxAmount) Task~SearchResult~
            +Merge(query, maxAmount, results, timeUsed)$ SearchResult
        }
        class IDatabase {
            <<interface>>
            +Name: string
            +GetWordIds(query, out ignored) List~int~
            +GetDocuments(wordIds) List~KeyValuePair~
            +GetDocDetails(docId) BEDocument
            +getMissing(docId, wordIds) List~int~
            +WordsFromIds(wordIds) List~string~
        }
        class SqlDatabase {
            -_connectionFactory: Func~DbConnection~
            -_words: Lazy~Dictionary~
        }
        class DatabaseFactory {
            <<static>>
            +Create(options: DatabaseOptions) IDatabase
        }
        class DatabaseOptions {
            +Name: string
            +Type: string
            +Connection: string
        }
        class InstanceInfo {
            +Id: string
            +Version: string
            +Started: DateTime
        }
        class SearchMetrics {
            +Searched(duration, hits)
            +Failed()
        }
    }

    ISearchLogic <|.. SearchApiProxy
    ISearchLogic <|.. SearchLogic
    ISearchLogic <|.. ShardedSearchLogic
    IDatabase <|.. SqlDatabase

    App --> ISearchLogic
    ConsoleSearchLogicFactory ..> SearchApiProxy : «create»
    Home --> ISearchLogic

    SearchController --> ISearchLogic
    SearchController --> InstanceInfo
    SearchController --> SearchMetrics
    SearchLogicFactory ..> SearchLogic : «create»
    SearchLogicFactory ..> ShardedSearchLogic : «create»
    SearchLogicFactory ..> DatabaseFactory
    ShardedSearchLogic o-- "1..*" ISearchLogic : shards
    SearchLogic --> IDatabase
    DatabaseFactory ..> SqlDatabase : «create»
    DatabaseFactory ..> DatabaseOptions

    SearchResult *-- "0..*" DocumentHit
    DocumentHit --> BEDocument
    ISearchLogic ..> SearchResult
```

</details>

**Pointer:**
- `ISearchLogic` er kontrakten mellem klienter og søgelogik (y-skaleringen). Klienterne kender kun interfacet og får en `SearchApiProxy` fra deres factory.
- `ShardedSearchLogic` er en **Composite**: den er selv en `ISearchLogic` og består af flere `ISearchLogic`-shards. Giver man den `SearchApiProxy`-objekter i stedet for `SearchLogic`, bliver det til løsning B (én API pr. shard).

## 2. Klassediagram – LoadBalancer

![2-klasse-loadbalancer](uml/2-klasse-loadbalancer.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
classDiagram
    direction TB

    class LoadBalancerService {
        -_registry: ServiceRegistry
        -_http: HttpClient
        +Strategy: ILoadBalancerStrategy
        +ForwardAsync(context: HttpContext) Task
    }
    class ServiceRegistry {
        +All: IReadOnlyList~ServiceInstance~
        +Healthy: IReadOnlyList~ServiceInstance~
        +Add(url: string) bool
        +Remove(url: string) bool
    }
    class ServiceInstance {
        +Url: string
        +Healthy: bool
        +LastError: string
        +ActiveConnections: int
        +TotalRequests: long
        +Failures: long
        +RequestStarted()
        +RequestEnded()
        +RequestFailed()
    }
    class ILoadBalancerStrategy {
        <<interface>>
        +Name: string
        +Next(healthy: IReadOnlyList~ServiceInstance~) ServiceInstance
    }
    class RoundRobinStrategy {
        -_counter: int
    }
    class RandomStrategy
    class LeastConnectionsStrategy
    class StrategyFactory {
        <<static>>
        +Names: string[]
        +Create(name: string) ILoadBalancerStrategy
    }
    class HealthCheckService {
        <<BackgroundService>>
        -_registry: ServiceRegistry
        -_interval: TimeSpan
        #ExecuteAsync(ct) Task
    }

    ILoadBalancerStrategy <|.. RoundRobinStrategy
    ILoadBalancerStrategy <|.. RandomStrategy
    ILoadBalancerStrategy <|.. LeastConnectionsStrategy
    LoadBalancerService --> ILoadBalancerStrategy : strategy
    LoadBalancerService --> ServiceRegistry
    ServiceRegistry o-- "0..*" ServiceInstance
    HealthCheckService --> ServiceRegistry
    StrategyFactory ..> ILoadBalancerStrategy : «create»
```

</details>

**Pointe:** Skeduleringen er et **Strategy-pattern**. Strategien kan skiftes i drift (`PUT /loadbalancer/strategy/{navn}`), og en ny strategi kræver kun en ny klasse.

## 3. Klassediagram – Indexer

![3-klasse-indexer](uml/3-klasse-indexer.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
classDiagram
    class IndexerApp["App"] {
        +Run(args: string[])
        -GetDatabase() IDatabase
    }
    class Crawler {
        -words: Dictionary~string,int~
        -documentCounter: int
        +IndexFilesIn(dir: DirectoryInfo, extensions: List~string~)
        -ExtractWordsInFile(f: FileInfo) ISet~string~
    }
    class IndexerIDatabase["IDatabase"] {
        <<interface>>
        +DocumentCounts: int
        +GetAllWords() Dictionary~string,int~
        +InsertDocument(doc: BEDocument)
        +InsertAllWords(words: Dictionary~string,int~)
        +InsertAllOcc(docId: int, wordIds: ISet~int~)
    }
    class DatabaseSqlite
    class DatabasePostgres

    IndexerApp --> Crawler
    Crawler --> IndexerIDatabase
    IndexerIDatabase <|.. DatabaseSqlite
    IndexerIDatabase <|.. DatabasePostgres
```

</details>

## 4. Objektdiagram – sharded søgning i drift

Et øjebliksbillede af objekterne i kørende tilstand med `docker-compose.sharded.yml`. Notation: `objektnavn : Klasse`.

![4-objekt-sharded](uml/4-objekt-sharded.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
classDiagram
    direction LR

    class web["web : SearchApiProxy"] {
        BaseAddress = "http://loadbalancer:8080/"
    }
    class lb["lb : LoadBalancerService"] {
        Strategy = rr
    }
    class rr["rr : RoundRobinStrategy"] {
        _counter = 41
    }
    class registry["registry : ServiceRegistry"]
    class i1["i1 : ServiceInstance"] {
        Url = "http://search-api-1:8080"
        Healthy = true
        TotalRequests = 14
    }
    class i2["i2 : ServiceInstance"] {
        Url = "http://search-api-2:8080"
        Healthy = true
        TotalRequests = 14
    }
    class i3["i3 : ServiceInstance"] {
        Url = "http://search-api-3:8080"
        Healthy = false
        LastError = "Connection refused"
    }

    class api1["api1 : ShardedSearchLogic"]
    class logicA["logicA : SearchLogic"]
    class logicB["logicB : SearchLogic"]
    class dbA["dbA : SqlDatabase"] {
        Name = "shard-a"
        Connection = "/data/searchDB-shardA.db"
    }
    class dbB["dbB : SqlDatabase"] {
        Name = "shard-b"
        Connection = "/data/searchDB-shardB.db"
    }

    web --> lb : HTTP
    lb --> rr
    lb --> registry
    registry --> i1
    registry --> i2
    registry --> i3
    i1 ..> api1 : HTTP (søgelogik i search-api-1)
    api1 --> logicA
    api1 --> logicB
    logicA --> dbA
    logicB --> dbB
```

</details>

**Pointer:** Instansen `i3` er markeret syg, så round robin springer den over (failover). `api1` har én `SearchLogic` pr. shard. search-api-2 og -3 har hver deres tilsvarende objektgraf, fordi de er kloner (x-skalering).

## 5. Deploymentdiagram – Docker Compose

![5-deployment-docker](uml/5-deployment-docker.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
flowchart TB
    subgraph mac["«device» Udviklerens Mac"]
    browser["«execution environment»<br/>Browser"]
    console["«artifact»<br/>ConsoleSearch.dll"]
    indexer["«artifact» indexer.dll"]
    sedata[("«folder» seData copy/medium")]

    subgraph host["«execution environment» Docker"]
        subgraph fe["«network» frontend"]
            web["«container» websearch<br/>search-web:1.0<br/>WebSearch.dll<br/>:8080 → host :5200"]
        end
        subgraph be["«network» backend"]
            api1["«container» search-api-1<br/>search-api:1.0"]
            api2["«container» search-api-2<br/>search-api:1.0"]
            api3["«container» search-api-3<br/>search-api:1.0"]
        end
        lb["«container» loadbalancer<br/>search-loadbalancer:1.0<br/>:8080 → host :5100<br/>(på begge netværk)"]
        vol[("«volume» ./Data → /data (read-only)<br/>searchDBmedium.db<br/>searchDB-shardA.db<br/>searchDB-shardB.db")]
    end
    end

    browser -- "HTTP :5200 (SignalR)" --> web
    console -- "HTTP :5100" --> lb
    web -- "HTTP /api/search" --> lb
    lb -- HTTP --> api1
    lb -- HTTP --> api2
    lb -- HTTP --> api3
    api1 -. SQLite .-> vol
    api2 -. SQLite .-> vol
    api3 -. SQLite .-> vol
    sedata --> indexer
    indexer -- "skriver .db-filer" --> vol
```

</details>

**Pointer:** SearchAPI-instanserne ligger kun på `backend` og kan ikke nås udefra. Kun loadbalanceren og web-appen har porte ud til værten. Databaserne er det eneste med tilstand, og de mountes read-only.

## 6. Deploymentdiagram – Kubernetes (minikube)

![6-deployment-kubernetes](uml/6-deployment-kubernetes.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
flowchart TB
    browser["«device» Browser"]

    subgraph node["«device» minikube node"]
        subgraph ns["«namespace» default"]
            svcWeb["«service» websearch<br/>NodePort"]
            podWeb["«pod» websearch<br/>search-web:1.0"]
            svcApi["«service» search-api<br/>NodePort :8080<br/>(loadbalancerer mellem pods)"]
            subgraph dep["«deployment» search-api (replicas: 3)"]
                p1["«pod» search-api-xxxx-1"]
                p2["«pod» search-api-xxxx-2"]
                p3["«pod» search-api-xxxx-3"]
            end
        end
        subgraph mon["«namespace» monitoring"]
            prom["«pod» Prometheus"]
            graf["«pod» Grafana"]
            sm["«ServiceMonitor» search-api"]
        end
        hp[("«hostPath» /data/search<br/>searchDBmedium.db")]
    end

    browser -- "minikube service websearch" --> svcWeb --> podWeb
    podWeb -- "http://search-api:8080/" --> svcApi
    svcApi --> p1 & p2 & p3
    p1 & p2 & p3 -. "volume /data (read-only)" .-> hp
    sm -. "vælger app=search-api" .-> svcApi
    prom -- "scrape /metrics" --> p1 & p2 & p3
    graf -- PromQL --> prom
```

</details>

**Pointe:** I Kubernetes erstatter `Service` vores egen LoadBalancer, og `Deployment` sørger for at der altid kører 3 pods (selvhelende).

## 7. Sekvensdiagram – en søgning fra web-appen (sharded)

![7-sekvens-soegning](uml/7-sekvens-soegning.png)

<details><summary>Mermaid-kilde (rediger her)</summary>

```mermaid
sequenceDiagram
    actor Bruger
    participant Web as WebSearch (Home)
    participant Proxy as SearchApiProxy
    participant LB as LoadBalancer
    participant API as SearchAPI (SearchController)
    participant Sh as ShardedSearchLogic
    participant A as SearchLogic (shard A)
    participant B as SearchLogic (shard B)

    Bruger->>Web: skriver "gas price" + Søg
    Web->>Proxy: SearchAsync(["gas","price"], 10)
    Proxy->>LB: GET /api/search?query=gas price&maxAmount=10
    LB->>LB: Strategy.Next(healthy) → search-api-2
    LB->>API: GET /api/search?...
    API->>Sh: SearchAsync(query, 10)
    par scatter
        Sh->>A: SearchAsync(query, 10)
        A-->>Sh: SearchResult (top 10 fra A)
    and
        Sh->>B: SearchAsync(query, 10)
        B-->>Sh: SearchResult (top 10 fra B)
    end
    Sh->>Sh: Merge: sum hits, top 10, fællesmængde af ignored
    Sh-->>API: SearchResult
    API-->>LB: 200 OK (ServedBy = search-api-2)
    LB-->>Proxy: 200 OK + X-LoadBalancer-Backend
    Proxy-->>Web: SearchResult
    Web-->>Bruger: viser hits, score og "Besvaret af"
```

</details>
