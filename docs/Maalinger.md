# Målinger – før og efter skalering

Alle målinger køres med scriptene i `scripts/maaling/`. Hver måling skriver automatisk en linje i
[`maalinger/resultater.csv`](maalinger/resultater.csv). Kør hver måling **3 gange**, og brug medianen.

## Testmiljø

| | |
|---|---|
| Maskine | _(fx MacBook Pro M-chip, 16 GB RAM)_ |
| Datasæt | `seData copy/large`, afleveret i portioner med `deliver.sh` |
| Database | SQLite (`Data/sag-test.db`) |
| Dato | |

**Udleveringer** (`./scripts/maaling/deliver.sh <nr>`):

| Nr | Mailbokse | Mails | Sagen i alt |
|---|---|---|---|
| 1 | allen-p, arnold-j | 7.932 | 7.932 |
| 2 | beck-s | 11.830 | 19.762 |
| 3 | bass-e, arora-h, badeer-r | 9.354 | 29.116 |
| 4 | de resterende 9 | 21.734 | 50.850 |

## Grafer

Interaktiv udgave med tooltips og tabeller: [`maalinger/grafer.html`](maalinger/grafer.html) (åbn i en browser).
Alle seks grafer på én side: [`maalinger/grafer/alle-grafer.png`](maalinger/grafer/alle-grafer.png).

Grafana-dashboardet under K1-målingen (efter): ![Grafana](maalinger/grafer/grafana-dashboard.png)

| | |
|---|---|
| ![K1](maalinger/grafer/k1.png) | ![K2 hastighed](maalinger/grafer/k2-speed.png) |
| ![K2 to indexere](maalinger/grafer/k2-parallel.png) | ![K3](maalinger/grafer/k3.png) |
| ![B1 søgetid](maalinger/grafer/b1.png) | ![B1 forskellige svar](maalinger/grafer/b1-hits.png) |

## Sådan køres målingerne

```bash
./scripts/maaling/deliver.sh reset          # start med en tom sag
./scripts/maaling/deliver.sh 1              # første udlevering
./scripts/maaling/k1-tid-til-soegbar.sh     # K1: tid til søgbar (+ hastighed til K2)
./scripts/maaling/b1-soegning.sh            # B1: normal søgetid
./scripts/maaling/b1-soegning.sh --med-indeksering   # B1: søgning under indeksering
./scripts/maaling/k3-crash.sh 10            # K3: crash efter 10 s
./scripts/maaling/k2-to-indexere.sh         # K2: to indexere samtidig
./scripts/maaling/k1-tid-til-soegbar.sh     # genopbyg databasen efter K2/K3

./scripts/maaling/deliver.sh 2 && ./scripts/maaling/k1-tid-til-soegbar.sh   # næste udlevering ...
```

---

## K1 – Tid fra udlevering til søgbar  · krav: under 5 minutter

| Efter udlevering | Mails i sagen | Før: kørsel 1 | 2 | 3 | **Før (median)** | Efter |
|---|---|---|---|---|---|---|
| 1 | 7.932 | 57,4 s ¹ | 60,9 s ¹ | | | |
| 2 | 19.762 | 214,6 s | | | | |
| 3 | 29.116 | 299,0 s | | | | |
| 4 | 50.850 | 772,1 s (12,9 min) | | | | |

**Forventet før:** tiden vokser for hver udlevering, fordi hele sagen indekseres forfra.

### Efter (S1: løbende indeksering · 4 workers)
Udleveringerne afleveret efter hinanden til et kørende system med `./scripts/maaling/k1-efter.sh 4`.
Tiden måles af statuslisten: første mail afleveret → sidste mail indekseret.

| Udlevering | Nye mails | Mails i sagen | Før | **Efter** |
|---|---|---|---|---|
| 1 | 7.932 | 7.932 | 57 s | **13,6 s** |
| 2 | 11.830 | 19.762 | 3,6 min | **21,7 s** |
| 3 | 9.354 | 29.116 | 5,0 min | **16,5 s** |
| 4 | 21.734 | 50.850 | 12,9 min | **45,1 s** |

Tiden afhænger nu af **udleveringens** størrelse og ikke af sagens, fordi kun nye mails indekseres.
Alle fire udleveringer er langt under kravet på 5 minutter. Afleveres en udlevering igen, sendes 0 mails
videre ("3.034 var afleveret tidligere").

## K2 – Skalerbar indeksering  · krav: 2× kapacitet giver ≥ 1,6× hastighed

### Før
| | Før |
|---|---|
| Hastighed, 1 indexer (mails/s) | 130–138 ved 7.932 · 92 ved 19.762 · 97 ved 29.116 · 66 ved 50.850 mails |
| To indexere samtidig | **Crasher** efter 5 s. Kun 416 af 7.932 mails kom med. ¹ |

Fejlene bekræfter årsagen: `UNIQUE constraint failed: word.id`. Hver indexer tildeler ord-id'er i
sin egen hukommelse, så to indexere giver samme id til forskellige ord.

### Efter (scenarie S2: X-skalering med kø + workers)
Udlevering 4 (21.734 mails) indekseret med `./scripts/maaling/k2-efter-workers.sh <N>` ³

| Workers | Tid | Hastighed | Forhold til halvt så mange workers | Krav (≥ 1,6×) |
|---|---|---|---|---|
| 1 | 114,5 s | 190 mails/s | – | |
| 2 | 60,0 s | 362 mails/s | 1,91× | ✅ |
| 4 | 39,2 s | 555 mails/s | 1,53× | ❌ (lige under) |
| 8 | 35,6 s | 611 mails/s | 1,10× | ❌ |

- Ingen workers havde fejl, og alle 21.734 mails kom med hver gang.
- Én worker er allerede hurtigere end den gamle indexer (190 mod 66–138 mails/s), fordi hver mail gemmes i én transaktion.
- **Flaskehalsen er databasen:** med 8 workers brugte Postgres ca. 590 % CPU (næsten 6 af 10 kerner), mens de 8 workers
  tilsammen kun brugte 62 %. Workerne venter på den fælles database. Det begrunder næste skridt: Z-skalering med én
  database pr. sag (scenarie S6), så indekseringen af forskellige sager ikke deler database.
- Udlevering 4 er søgbar på 39 s med 4 workers mod 12,9 min før (hvor hele sagen blev indekseret forfra).

³ Kørt 16.11.2026 på udviklerens MacBook Pro (10 kerner), Postgres 17 og RabbitMQ 4 i Docker. Én kørsel pr. antal.

## K3 – Ingen tabte mails  · krav: 0 tabte, også ved crash

| | Før | Efter |
|---|---|---|
| Crash efter 10 s: indekseret | 1.434 af 7.932 ¹ | |
| Mangler | 6.498 ¹ | |
| Halvt indekseret (dokument uden ord) | 1 ¹ | |
| Crash efter 30 s på hele sagen (50.850) | 46.117 mangler, 1 halvt indekseret | |
| Registrerer systemet selv, hvad der mangler? | **Nej** – listen kunne kun findes ved at sammenligne filer og database udefra | |

### Efter (kø + workers fra S2) – worker-crash
Udlevering 4 (21.734 mails), 2 workers. Worker 1 dræbt med `kill -9` efter 3.042 mails; worker 2 fortsatte.

| | Før (indexer-crash) | Efter (worker-crash) |
|---|---|---|
| Tabte mails | 46.117 af 50.850 | **0** af 21.734 |
| Dubletter | – | **0** |
| Halvt indekserede | 1 | **0** |
| Registrerer systemet selv, hvad der mangler? | Nej | **Ja** – statuslisten (`Intake --status`, Grafana) |

Køen bekræfter først en mail, når den er gemt i databasen, og hver mail gemmes i én transaktion. Dør en worker,
sender RabbitMQ dens ubekræftede mails videre til en anden worker. Unik `url` forhindrer dubletter.

### Efter – statusliste og fejl-kø (S3)
Hver mail registreres som *afleveret*, når Intake finder den, og som *indekseret* eller *fejlet* i samme
transaktion som indekseringen. En mail, der fejler 3 gange, markeres *fejlet* og flyttes til fejl-køen.

Test: udlevering 1 + én mail, der slettes efter aflevering (kan ikke læses):

```
Udlevering                    Afleveret  Indekseret  Fejlet  Venter  Tid til søgbar
Udlevering 1                      3.035       3.034       1       0  7,5 s

K3: afleveret 3.035 = indekseret 3.034 + fejlet 1  ✓

Fejlede mails:
  .../Data/fejltest/forsvundet.txt  (3 forsøg: Could not find file '...forsvundet.txt'.)
```

Hele sagen (K1-målingen): `afleveret 50.850 = indekseret 50.850 + fejlet 0 ✓`.

**Verifikation af metrikkerne (M9.03):** Prometheus' tæller `mails_indexed_total` viste 49.826, mens statuslisten
viste 50.850. Forskellen skyldes, at Prometheus henter metrikker hvert 5. sekund, og workerne blev stoppet lige
efter sidste mail – den sidste opdatering blev aldrig hentet. Scriptet venter nu 6 s, før workerne stoppes.

## B1 – Søgning under indeksering  · krav: under 1 s (p95)

| | Uden indeksering | Med indeksering (før) | Med indeksering (efter) |
|---|---|---|---|
| Median | 145 ms ¹ | 202–310 ms ¹ | |
| p95 | 668 ms ¹ ² | 5.627–6.893 ms ¹ | |
| Max | 668 ms ¹ | 7.571–15.755 ms ¹ | |
| Komplette svar? | Ja | **Nej** – alle 6 søgeord gav forskelligt antal hits undervejs ¹ | |
| **Hele sagen (50.850 mails): p95** | **3.811 ms** | **8.052 ms**, ufuldstændige svar | |

Eksempel fra pilotkørslen: søgningen *"california contract"* gav 394 hits før indeksering, men 54, 136 og
170 hits under indeksering. En advokat ville få færre beviser at se uden nogen advarsel.

## Z-skalering – søgeindekset delt op pr. person (løsning B)

Hver person (mailboks) placeres i én af 3 shards – hver sin Postgres-container. Et katalog (`shard_map`) gemmer,
hvilken shard hver person ligger i; nye personer går til den shard med færrest personer. En søgning spørger alle
shards parallelt og fletter resultaterne. Målt 16.11.2026 på udviklerens MacBook Pro (10 kerner), én kørsel pr. måling.

### Søgning i den store sag (S5) – 50.850 mails
`./scripts/maaling/s5-soegning-shards.sh` – 6 søgeord × 5 runder efter en opvarmningsrunde.

| | 1 shard | 3 shards |
|---|---|---|
| Median | 73,7 ms | 58 ms (første kørsel 49,8 ms) |
| **p95** | **327,5 ms** | **122 ms** (første kørsel 75,4 ms) |
| Max | 335 ms | 165 ms |
| Hits pr. søgeord | 6.493 · 2.029 · 7.767 · 4.735 · 48.105 · 5.286 | **præcis de samme** ✅ |

- Fletningen er korrekt: 1 og 3 shards giver nøjagtig samme antal hits for alle søgeord.
- p95 falder ca. 2,7×, fordi de tre mindre shards søges samtidig.
- **Vigtigt:** allerede med én Postgres-database er søgningen langt hurtigere end før-systemets SQLite (p95 3,8 s).
  Det skyldes sandsynligvis mest Postgres og et ekstra indeks på `occ(docId)`, som søgningens opslag af
  manglende ord bruger – ikke selve opdelingen. Det er ikke undersøgt isoleret.

### Indeksering (K2) – 8 workers, udlevering 4 (21.734 mails)
`SHARD_COUNT=<1|3> ./scripts/maaling/k2-efter-workers.sh 8`

| | Hastighed | CPU i databaserne midt i kørslen |
|---|---|---|
| 1 shard | 527 mails/s | shard-1: 548 % |
| 3 shards, mails i mappe-rækkefølge | 517 mails/s | shard-2: 515 %, de andre ≈ 0 % (**hotspot**) |
| 3 shards, mails i tilfældig rækkefølge | 557 mails/s | 246 % · 159 % · 141 % |
| 3 shards, 16 workers | 518 mails/s | maskinen 0,4 % ledig CPU |

- **Hotspot:** Intake lagde mailene i køen person for person, så alle workers skrev til samme shard samtidig.
  Løst ved at blande rækkefølgen, så mails fra forskellige personer (og shards) ligger spredt i køen.
- Med blandet rækkefølge fordeles belastningen på alle tre databaser – men den **samlede** hastighed stiger næsten ikke,
  fordi alt kører på én bærbar: med 16 workers var maskinen 100 % optaget. Z-skaleringen fjerner flaskehalsen i
  den enkelte database; gevinsten i hastighed kræver, at shards kører på **hver sin maskine** (fx noder i Kubernetes).

---

¹ Pilotkørsel 14.11.2026 på udviklerens MacBook Pro, én kørsel – skal gentages 3 gange.
² Kun 10 søgninger; den første søgning indlæser hele ordbogen og trækker p95 op. Kør med `SEKUNDER=60` for et mere retvisende tal.

## Konklusion på før-målingerne

| Krav | Opfyldt før? | Hvorfor ikke |
|---|---|---|
| K1 | **Nej** fra udlevering 4 (12,9 min) – udlevering 3 var lige på grænsen (299 s). **Efter S1: ja – 13,6–45,1 s** | Hele sagen indekseres forfra, og indexeren bliver langsommere jo større databasen er |
| K2 | **Nej** | To indexere crasher – id'er tildeles i hukommelsen. **Efter S2: ja fra 1 til 2 workers (1,91×)**, men databasen begrænser fra 4 workers |
| K3 | **Nej** | 6.498 mails manglede, og intet registrerede det. **Efter S3: ja** – 0 tabt ved worker-crash, fejlede mails registreres |
| B1 | **Nej** | Under indeksering: p95 op til 8 s og ufuldstændige svar, fordi indexeren sletter tabellerne. På hele sagen er p95 3,8 s **selv uden** indeksering. |
