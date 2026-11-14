# Eksamensprojekt – E-discovery hos et advokatfirma

Denne branch (`eksamen`) starter fra **underviserens oprindelige søgemaskine** – det er advokatfirmaets
"nuværende system". Herfra skalerer vi trin for trin og dokumenterer hvert valg.

> Ugeopgaverne (LoadBalancer, Blazor, shards, Docker, Kubernetes, UML) ligger på branchen `main`.
> Brug dem som opslagsværk: `git switch main` – eller hent en enkelt fil: `git checkout main -- <sti>`.

## Udgangspunktet (før)

| Komponent | Hvad den gør | Problem i casen |
|---|---|---|
| `indexer` | Gennemlæser alle `.txt`-filer og bygger et omvendt indeks i én database | Sletter og genopbygger **alt** hver gang · kun én instans · ved crash ved ingen hvad der mangler |
| `ConsoleSearch` | Søger direkte i databasen | Søgelogik og brugerflade i samme program |
| `Shared` | `BEDocument` og stien til databasen | |

Eneste ændring i forhold til underviserens kode: stierne i `Shared/Paths.cs` og `indexer/Config.cs`
peger nu på vores data i stedet for underviserens maskine.

## Kør det

```bash
# Kræver datasættet i ~/Desktop/seData copy/medium (ellers: export SEDATA=/sti/til/seData)
dotnet run --project indexer          # vælg 1 (SQLite) -> Data/searchDBmedium.db
dotnet run --project ConsoleSearch    # vælg 1, søg fx på: gas price
```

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
