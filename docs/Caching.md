# Caching i søgemaskinen

> AI (Claude): udkast. Gennemgå og tilpas, så I kan forklare hvert valg.

Eksamenskravet: *"Det forventes at I forholder jer til brug af caching i jeres delsystem – ved at inkludere en
caching-komponent, eller ved på arkitekturniveau at anvise hvor og hvorfor en caching-komponent kan anvendes."*

Vi har **bygget to caches** i søgningen og **anviser tre** andre steder.

## Grundprincip: en cache må ikke skjule nye mails for længe

Systemets vigtigste krav er løbende søgbarhed (K1: nye mails søgbare inden for 5 minutter). En cache gemmer gamle
svar, så den skal kunne blive forældet på en **kontrolleret** måde. Vi har valgt en **udløbstid (TTL) på 30 sekunder**:
et svar kan højst være 30 s gammelt. Det er eventual consistency med en øvre grænse, og 30 s er langt under kravet
på 5 minutter.

## 1. Ordbogs-cachen (bygget) – løser scenarie S8

**Problemet før:** søgningen indlæste hele ordbogen (ord → id) første gang, en bruger søgte, og opdaterede den aldrig.
- Med 3 shards er det **390.164 ord pr. bruger-session** – hver bruger sin egen kopi.
- Ord fra nye udleveringer blev **aldrig** fundet, før siden blev genindlæst (S8).

**Løsningen** (`ConsoleSearch/WordCache.cs`):

| Ord | Behandling | Hvorfor |
|---|---|---|
| Kendt ord | Huskes **for evigt** | Et ords id ændrer sig aldrig |
| Ukendt ord | Slås op i databasen. Svaret "findes ikke" huskes i **30 s** | Så nye ord kan findes kort efter, de er indekseret |

- **Fælles for alle brugere** (én cache pr. shard i processen) i stedet for én kopi pr. bruger.
- Kun de ord, der faktisk søges på, hentes – efter vores test lå der **6 ord** i cachen i stedet for 390.164.
- **Nulstilles en shard** (nye id'er), skifter dens "generation" (tabellen `meta`). Cachen tjekker generationen hvert
  30. sekund og tømmer sig selv. *Ikke testet endnu.*

**Testet (S8)** – én browser-session, uden at genindlæse siden:

| Tid | Søgning på et helt nyt ord | Resultat |
|---|---|---|
| 10 s | før mailen er afleveret | ikke fundet (korrekt) |
| 15 s | lige efter mailen er indekseret | ikke fundet – "findes ikke" huskes i op til 30 s |
| 48 s | efter de 30 s | **fundet** |

Før: ordet blev aldrig fundet uden genindlæsning.

## 2. Resultat-cachen (bygget)

**Idé:** mange advokater søger på de samme ting. Samme søgning inden for 30 s besvares fra cachen uden at spørge
databaserne (`WebSearch/Services/CachedSearchLogic.cs`).

- Bygget som en **decorator**: implementerer samme `ISearchLogic` og lægger sig uden om den rigtige søgning –
  hverken søgningen eller websiden skulle ændres.
- Nøgle: søgeordene + antal resultater. TTL: 30 s. Delt af alle brugere.
- Websiden viser "fra cache", når svaret kommer derfra.

**Testet:** "california contract" tog 286 ms første gang; anden gang kom svaret **fra cache**.

**Afvejning:** længere TTL giver flere cache-hits men ældre svar; kortere TTL giver friskere svar men flere
databasekald. 30 s er valgt, fordi det holder sig langt under K1.

## Overvågning

Websiden har `/metrics`, og Grafana viser:
- **B1 · Søgetid (p95)** med kravet på 1 s – med og uden cache
- **Cache · andel af søgninger fra cachen** – resultat-cachen og ordbogs-cachen

## Anvisninger (ikke bygget)

**3. Mailtekst.** Websiden læser hver mailfil igen, hver gang den vises. En mail ændrer sig aldrig efter aflevering,
så den kan caches **uden udløbstid** (kun begrænset af størrelse, fx de mindst brugte smides ud først). Bliver vigtig i
Kubernetes, hvor mailteksten må hentes over netværket i stedet for fra disk.

**4. Fælles cache (Redis), når søgningen X-skaleres.** I dag har hver web-instans sin egen cache. Kører der flere
instanser (scenarie S7), har de hver deres cache med hver deres indhold og lavere hit-rate. En fælles cache som
Redis deler resultater og ordbog mellem alle instanser.

**5. Tømning ved hændelse i stedet for TTL.** I stedet for at vente 30 s kan en IndexWorker sende en besked via
RabbitMQ ("nye mails indekseret"), som alle søge-instanser lytter på (publish/subscribe) og tømmer deres cache.
Giver friskere svar, men flere beskeder og mere kompleksitet. Bruger servicebussen til mere end én arbejdskø.

**Databasens egen cache.** Postgres holder ofte brugte data i hukommelsen (`shared_buffers`). Det forklarer, hvorfor
den første søgning efter en genstart er langsommere end de næste ("opvarmning"). Kan justeres i Postgres-konfigurationen.

## Hvor cachen ligger i arkitekturen

```
Advokat ──► WebSearch ──► [ Resultat-cache 30 s ] ──► ShardedSearchLogic ──► [ Ordbogs-cache pr. shard ] ──► shard-1/2/3
                                (decorator)                                     (kendte ord: evigt
                                                                                 ukendte ord: 30 s)
```
