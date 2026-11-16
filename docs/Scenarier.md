# Scenarier – grundlag for skalering af søgemaskinen

> AI (Claude): udkast bygget på casen og før-målingerne i `Maalinger.md`. Tilpas tal og formuleringer, så de er jeres.

Hvert scenarie er et **kvalitetsscenarie**: en konkret situation fra advokatfirmaets hverdag, hvad systemet skal gøre,
og hvordan vi måler det. Scenarierne er grundlaget for vores valg af skaleringsakse. Vi skalerer kun der, hvor et
scenarie kræver det.

Formatet:
- **Kilde:** hvem eller hvad der udløser situationen
- **Stimulus:** det, der sker
- **Miljø:** under hvilke forhold
- **Respons:** hvad systemet skal gøre
- **Måling:** hvordan vi ved, om det lykkedes (koblet til kravene K1–K3 og B1)

---

## Kernescenarier

### S1 · Den store udlevering lige før fristen
| | |
|---|---|
| **Kilde** | Modparten |
| **Stimulus** | Afleverer 11.830 mails på én gang (udlevering 2) |
| **Miljø** | Sagen indeholder allerede 7.932 mails. Retsmøde om få dage. |
| **Respons** | De nye mails indekseres, uden at de gamle indekseres igen |
| **Måling** | Alle nye mails er søgbare inden for **5 min** (K1) |
| **Før** | 3,6 min, men kun fordi sagen stadig var lille. Ved udlevering 4 tog det **12,9 min**. |

**Hvad scenariet viser:** tiden må afhænge af *udleveringens* størrelse, ikke af *sagens*.
**Skaleringsbehov:** indeksér kun nye filer (nul-alternativet). Er det ikke hurtigt nok, så flere indexere (X).

### S2 · Udleveringen er for stor til én indexer
| | |
|---|---|
| **Kilde** | Modparten |
| **Stimulus** | Afleverer 21.734 mails på én gang (udlevering 4) |
| **Miljø** | Normal drift |
| **Respons** | Arbejdet fordeles på flere indexere, der kører samtidig |
| **Måling** | Dobbelt så mange indexere giver mindst **1,6× så mange mails/s** (K2). 21.734 mails søgbare inden for 5 min. |
| **Før** | Én indexer: 66–138 mails/s. To indexere **crashede efter 5 s** (`UNIQUE constraint failed: word.id`). |

**Hvad scenariet viser:** selv kun-nye-mails kræver ca. 21.734 ÷ 100 ≈ 3,6 min med én indexer. Det er for tæt på grænsen og vokser med næste udlevering.
**Skaleringsbehov:** **X-skalering** – flere ens indexere. Det kræver, at indexeren bliver **tilstandsløs**, så ord-id'er tildeles af databasen og ikke i hukommelsen.

### S3 · En indexer crasher midt i en udlevering
| | |
|---|---|
| **Kilde** | Infrastrukturen (strømsvigt, container genstartes, fejl i en mailfil) |
| **Stimulus** | En indexer dør efter 30 sekunder |
| **Miljø** | Under indeksering af en stor udlevering |
| **Respons** | Arbejdet fortsætter på en anden indexer. Det registreres, hvilke mails der er indekseret, og hvilke der fejlede. |
| **Måling** | **0 tabte mails**: afleveret = indekseret + registreret som fejlet (K3) |
| **Før** | **46.117 af 50.850** mails manglede, og systemet registrerede det ingen steder |

**Hvad scenariet viser:** det er ikke nok at kunne genstarte. Systemet skal *vide*, hvilke mails der mangler.
**Skaleringsbehov:** **asynkront design** med en kø, hvor en mail først er "færdig", når den er gemt (bekræftelse). Dertil en liste over afleverede mails og deres status.

### S4 · Advokaterne søger, mens der indekseres
| | |
|---|---|
| **Kilde** | Advokat |
| **Stimulus** | Søger på "california contract" |
| **Miljø** | Mens en udlevering indekseres |
| **Respons** | Søgningen svarer hurtigt og med **alle** de mails, der var søgbare i forvejen |
| **Måling** | p95 under **1 s**, og samme søgning giver mindst lige så mange hits som før indekseringen startede (B1) |
| **Før** | p95 op til **8 s**, og søgningen gav **54 hits i stedet for 394**, fordi indexeren sletter tabellerne |

**Hvad scenariet viser:** indeksering og søgning påvirker hinanden, fordi de deler samme tabeller.
**Skaleringsbehov:** **fejlisolering**: indeksering må aldrig slette eller låse data, som søgningen bruger. Overvej **Y-skalering**, hvor søgning og indeksering bliver separate tjenester med hver deres ressourcer.

---

## Scenarier, der udfordrer søgningen

### S5 · Sagen bliver stor
| | |
|---|---|
| **Kilde** | Advokat |
| **Stimulus** | Søger i en sag med 50.850 mails |
| **Miljø** | Normal drift (**ingen** indeksering i gang) |
| **Respons** | Søgningen svarer inden for kravet |
| **Måling** | p95 under 1 s (B1) |
| **Før** | p95 **3,8 s** – for langsomt selv uden indeksering |

**Hvad scenariet viser:** søgningen skalerer heller ikke med datamængden. Det er et nyt problem, som før-målingerne afslørede.
**Skaleringsbehov:** **Z-skalering** – én database pr. sag, så en søgning kun går gennem den aktuelle sags mails. Alternativt eller supplerende: et bedre databaseindeks eller caching.

### S6 · Flere sager får udleveringer samme dag
| | |
|---|---|
| **Kilde** | To modparter i to forskellige sager |
| **Stimulus** | Begge afleverer store mængder mails samme dag |
| **Miljø** | Advokater arbejder i begge sager |
| **Respons** | Indekseringen af den ene sag gør ikke den anden langsommere, og en fejl i den ene påvirker ikke den anden |
| **Måling** | B1 og K1 holder i begge sager samtidig |
| **Før** | Ikke målt – alle sager deler én database og én indexer |

**Hvad scenariet viser:** i dag er alle sager filtret sammen.
**Skaleringsbehov:** **Z-skalering pr. sag** + **fejlisolering (swim lanes)**: hver sag har sin egen database og kan få sine egne indexere.

### S7 · Mange advokater søger samtidig før et retsmøde
| | |
|---|---|
| **Kilde** | 10–20 advokater |
| **Stimulus** | Søger samtidig, fx aftenen før et retsmøde |
| **Miljø** | Normal drift |
| **Respons** | Svartiden holder, selvom mange søger på én gang |
| **Måling** | p95 under 1 s med 20 samtidige brugere |
| **Før** | **Ikke målt.** Søgningen kører i samme proces som websiden, så den kan ikke load-testes separat. |

**Hvad scenariet viser:** søgningen kan ikke skaleres uafhængigt af brugerfladen.
**Skaleringsbehov:** **Y-skalering** (søgningen ud i et API) og derefter **X-skalering** (flere ens søge-API'er bag en loadbalancer). Det kræver, at søgningen er tilstandsløs.

---

## Bonusscenarie

### S8 · En ny udlevering indeholder ord, der ikke fandtes før
| | |
|---|---|
| **Kilde** | Advokat |
| **Stimulus** | Søger på et navn, der kun står i den nye udlevering |
| **Miljø** | Websiden har været åben, siden før udleveringen blev indekseret |
| **Respons** | Mailene med det nye ord findes |
| **Måling** | Nye ord kan findes inden for samme frist som K1 |
| **Før** | Ordet "findes ikke i sagen", fordi søgningen cacher hele ordbogen og aldrig opdaterer den |

**Skaleringsbehov:** cachen skal opdateres, fx ved at indexeren sender en hændelse, når der kommer nye ord, eller ved at ukendte ord slås op i databasen.

---

## Oversigt: scenarie → skalering → princip

| Scenarie | Krav | Akse | Arkitekturprincip | Prioritet |
|---|---|---|---|---|
| S1 Stor udlevering før frist | K1 | Nul-alternativ, evt. X | Asynkront design | **Kerne** |
| S2 For stor til én indexer | K2 | **X** | Tilstandsløse komponenter | **Kerne** |
| S3 Indexer crasher | K3 | X (kø) | Asynkront design, design til overvågning | **Kerne** |
| S4 Søgning under indeksering | B1 | Y | Fejlisolering | **Begrænsning** |
| S5 Sagen bliver stor | B1 | **Z** | Mindst to skaleringsakser | Skal afklares |
| S6 Flere sager samme dag | K1, B1 | **Z** | Fejlisolering (swim lanes) | Udvidelse |
| S7 Mange advokater søger | B1 | Y → X | Tilstandsløse komponenter | Udvidelse |
| S8 Nye ord | (bonus) | – | – | Bonus |

**Det mønster, scenarierne tegner:**
- **Indeksering** kræver **X-skalering**: flere tilstandsløse indexere, der deler arbejdet via en kø (S1–S3).
- **Data** kræver **Z-skalering**: én database pr. sag (S5–S6).
- **Søgning** kræver **Y-skalering**: adskilt fra indeksering og brugerflade (S4, S7).

Det opfylder princippet om at designe til **mindst to skaleringsakser**. Kernen (S1–S4) kan klares med X og fejlisolering.
S5–S7 viser, hvor systemet skal hen bagefter, og S5 bør afklares med underviseren, fordi før-målingerne viste, at
søgningen er for langsom selv uden indeksering.

## Hvordan scenarierne bruges videre
1. **Beslutningslog:** for hver akse, hvilke scenarier begrunder den, og hvilke alternativer blev fravalgt.
2. **Efter-diagrammer:** hvert scenarie skal kunne følges gennem arkitekturen, fx S3 som sekvensdiagram med crash og ny worker.
3. **Test:** hvert scenarie har en måling, som måle-scriptene kan gentage efter skaleringen.
4. **Eksamen:** "Vi valgte X til indeksering på grund af S2, hvor to indexere crashede efter 5 sekunder …"
