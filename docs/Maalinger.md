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

## K2 – Skalerbar indeksering  · krav: 2× kapacitet giver ≥ 1,6× hastighed

| | Før | Efter: 1 indexer | 2 | 4 |
|---|---|---|---|---|
| Hastighed (mails/s) | 130–138 ved 7.932 · 92 ved 19.762 · 97 ved 29.116 · 66 ved 50.850 mails | | | |
| To indexere samtidig | **Crasher** efter 5 s. Kun 416 af 7.932 mails kom med. ¹ | | | |

Fejlene bekræfter årsagen: `UNIQUE constraint failed: word.id`. Hver indexer tildeler ord-id'er i
sin egen hukommelse, så to indexere giver samme id til forskellige ord.

## K3 – Ingen tabte mails  · krav: 0 tabte, også ved crash

| | Før | Efter |
|---|---|---|
| Crash efter 10 s: indekseret | 1.434 af 7.932 ¹ | |
| Mangler | 6.498 ¹ | |
| Halvt indekseret (dokument uden ord) | 1 ¹ | |
| Crash efter 30 s på hele sagen (50.850) | 46.117 mangler, 1 halvt indekseret | |
| Registrerer systemet selv, hvad der mangler? | **Nej** – listen kunne kun findes ved at sammenligne filer og database udefra | |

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

---

¹ Pilotkørsel 14.11.2026 på udviklerens MacBook Pro, én kørsel – skal gentages 3 gange.
² Kun 10 søgninger; den første søgning indlæser hele ordbogen og trækker p95 op. Kør med `SEKUNDER=60` for et mere retvisende tal.

## Konklusion på før-målingerne

| Krav | Opfyldt før? | Hvorfor ikke |
|---|---|---|
| K1 | **Nej** fra udlevering 4 (12,9 min) – udlevering 3 var lige på grænsen (299 s) | Hele sagen indekseres forfra, og indexeren bliver langsommere jo større databasen er |
| K2 | **Nej** | To indexere crasher – id'er tildeles i hukommelsen |
| K3 | **Nej** | 6.498 mails manglede, og intet registrerede det |
| B1 | **Nej** | Under indeksering: p95 op til 8 s og ufuldstændige svar, fordi indexeren sletter tabellerne. På hele sagen er p95 3,8 s **selv uden** indeksering. |
