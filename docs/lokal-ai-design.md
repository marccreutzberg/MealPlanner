# Lokal AI – kravspecifikation

30. november 2026 · aftalt med Marc i chatten, skrevet af Claude

Filen kan læses for sig selv, fx på AI-maskinen eller i en ny session. Al kode, navne, kommentarer og commits på
engelsk. Brugerfladetekster på dansk i `web/src/app/i18n/da.json`, servertekster i `.resx` som i dag.

## 1. Baggrund

MealPlanner er Marc og Pias fælles indkøbsliste med ugens tilbud fra REMA 1000, Netto, Kvickly, Løvbjerg, Lidl,
Coop 365, Jem & Fix og Thansen i Odder. Den er en ASP.NET Core 10-app med en Angular PWA, hostet i IIS på Marcs NUC
mod SQL Server og nået udefra via Cloudflare Tunnel. Claude bruger appen via MCP (`/mcp`) til madplaner og forslag.

Appen har i dag **ingen AI indbygget**. Det kloge sker med ordregler:

| Del | Hvor | Sådan virker det i dag |
| --- | --- | --- |
| Kategori | `Common/Categories/CategoryClassifier.cs` | Husstandens lærte regel for navnet → fælles regel → råvare-match → længste ord i navnet, også som slutning af sammensat ord ("rugbrød" → "brød"). Intet fundet: **"Andet"**. |
| Tilbud til en vare | `Common/Offers/OfferLookup.cs`, `Common/Matching/IngredientMatcher.cs` | Nøgleord og udelukkelsesord pr. råvare matches mod tilbuddets overskrift. Korte ord skal være hele ord, lange må sidde i sammensatte ord. |
| Pakkestørrelse | `Common/Offers/PackageSize.cs` | Faste mønstre ("150 cl", "200-240 g"). Kilo- og literpriser sammenlignes endnu ikke på tværs (står i `StoreSelector`). |
| Butiksplan | `Common/Trips/StoreSelector.cs` | REMA altid, stoppet der sparer mest som nr. 2, nr. 3 kun over husstandens grænse. |

Marc har nu adgang til en **AI-maskine på det lokale netværk**, hvor vi selv kan køre modeller bag et endpoint.

## 2. Mål

1. **Kategorier:** varer, som reglerne ikke kan placere (de ender i "Andet"), får en rigtig kategori af modellen.
2. **Tilbudstjek:** modellen vurderer, om et tilbud, reglerne har fundet, faktisk passer til varen. Dårlige match
   (5 kg-pakke til "Pesto, 1 glas", multipak, dyrefoder, et fælles ord uden fælles vare) bruges ikke på turen.
3. **Enhedspriser:** modellen læser størrelse og enhed ud af tilbudstekster, som de faste mønstre ikke kan, så
   tilbud kan sammenlignes pr. kg og liter.
4. **Turgennemgang:** når en tur oprettes, giver modellen et kort sæt advarsler, fx "Kogt skinke har intet tilbud i
   REMA, men Lidl har den til 10 kr." eller "Mængden passer ikke til pakken".

## 3. Principper (gælder alle dele)

- **Reglerne først, modellen bagefter.** Modellen er en backup og et tjek, aldrig den eneste vej. Er AI-maskinen
  slukket eller langsom, virker appen præcis som i dag.
- **Brugeren vinder altid.** En kategori rettet i hånden eller et tilbud valgt i hånden overskrives aldrig af
  modellen.
- **Svar gemmes.** Hvert svar caches (vare + tilbud, eller varenavn), så modellen kun spørges én gang om det samme.
  Det gør appen hurtig og forudsigelig.
- **Aldrig i brugerens vej.** Kald sker i baggrunden (Hangfire eller fire-and-forget), ikke mens brugeren venter på
  at tilføje en vare eller krydse af. Resultater kommer ud via realtid som i dag.
- **Fast JSON.** Modellen svarer altid i et fast JSON-skema; ugyldige svar kasseres og logges.
- **Data bliver lokalt.** Kun lokale kald til AI-maskinen; intet sendes til eksterne tjenester.
- **Til at se efter i sømmene.** Det gemmes, hvilken model der gav et svar og hvornår, så et modelskift kan
  genberegne og sammenlignes.

## 4. Ikke-mål (nu)

- At modellen vælger butikker eller ændrer `StoreSelector`'s regler.
- At turen ændrer sig af sig selv, mens man står i butikken (handleture-design, afsnit 4). Tilbudstjekket bruges,
  når turen oprettes eller fordeles igen, ikke midt i en tur.
- Madplaner og opskrifter fra den lokale model. Det kreative bliver hos Claude via MCP.
- Chat eller fri tekst-svar i brugerfladen.

## 5. Maskine og modeller

**Maskinen:** NVIDIA GeForce RTX 5070 Ti med 16 GB VRAM og en Intel-CPU med 20 kerner.

16 GB rækker til en sprogmodel på 12–14B (kvantiseret, Q4) med plads til kontekst, plus den lille embedding-model
ved siden af. Større modeller (27B+) passer ikke helt i grafikkortet og bliver for langsomme, når en del skal køre
på CPU'en.

**Sprogmodel** til kategorier, tilbudstjek, enhedspriser og turgennemgang. God til dansk, kan svare i JSON.
Kandidater, der afgøres i afprøvningen (afsnit 7):

- `gemma3:12b`: typisk bedst til dansk.
- `qwen3:14b`: stærk til fast JSON og regler.

**Embedding-model** til "ligner hinanden" (senere, se afsnit 8): `bge-m3` (flersproget, ca. 1 GB). Kan også køre på
CPU'en, hvis grafikkortet skal være fri til sprogmodellen.

Med Ollama:

```powershell
ollama pull gemma3:12b
ollama pull qwen3:14b
ollama pull bge-m3
```

Installér to sprogmodeller, så de kan sammenlignes på vores egne data (afsnit 7) før valget.

## 6. Adfærd

### 6.1 Forbindelse

- OpenAI-kompatibelt endpoint (Ollama `/v1`, vLLM og LM Studio har det). Kaldes via `Microsoft.Extensions.AI`
  (`IChatClient`), så modellen kan skiftes uden kodeændringer.
- Opsætning i `appsettings.Production.json` under `LocalAi`: `Enabled`, `BaseUrl`, `ChatModel`, `EmbeddingModel`,
  `ApiKey` (valgfri), `TimeoutSeconds`. `Enabled: false` slår alt fra.
- Kort timeout. Fejl og timeouts logges og betyder "intet svar" – aldrig en fejl for brugeren.
- Health-check, der viser, om AI-maskinen kan nås.

### 6.2 Kategorier

- Når `CategoryClassifier` lander på "Andet" for en ny vare, lægges varen i kø til modellen.
- Modellen får varens navn (og variant) og listen over kategorier med en linjes forklaring hver. Svar:
  `{ "category": "Pålæg", "confidence": 0.0-1.0 }`.
- Kendt kategori med høj nok sikkerhed: varen flyttes, og navnet gemmes som husstandens `CategoryRule` med en markering
  af, at den kommer fra AI (fx `Source = Ai`). Næste gang går samme vare direkte uden at spørge.
- Retter brugeren kategorien, erstattes reglen af en almindelig lært regel (som i dag, spec 4 punkt 3).
- Lav sikkerhed eller ukendt kategori: varen bliver i "Andet".

### 6.3 Tilbudstjek

- For hvert par (vare, tilbud), som `OfferLookup` finder, og som ikke er tjekket før, spørges modellen om tilbuddet
  passer. Input: varens navn, variant og mængde; tilbuddets overskrift, beskrivelse, størrelse og pris. Svar:
  `{ "fits": true|false, "reason": "kort dansk begrundelse" }`.
- Svaret gemmes i en ny tabel (fx `OfferMatchCheck`: normaliseret varenavn, variant, mængde, tilbuds-id, svar,
  begrundelse, model, tidspunkt).
- `fits: false` springes over, når turen planlægges, og vises nederst i tilbudsvalget ("Vælg tilbud") med
  begrundelsen, så det stadig kan vælges i hånden.
- Tilbud uden svar endnu bruges som i dag.

### 6.4 Enhedspriser

- Når `PackageSize` ikke finder en størrelse, spørges modellen. Svar: `{ "amount": 500, "unit": "g"|"ml"|"stk",
  "count": 1 }` eller `null`.
- Svaret gemmes på tilbuddet, så det kun spørges én gang pr. tilbud. Bruges til at sammenligne pris pr. kg eller liter
  i tilbudsvalget og i butiksplanen.

### 6.5 Turgennemgang

- Når en tur oprettes, får modellen turen som tekst (samme format som `TripText`) plus alternative tilbud i andre
  butikker. Svar: en liste af højst fem advarsler `{ "itemId": 123, "text": "…" }`.
- Advarslerne vises som et lille felt øverst på turen og kan lukkes. De ændrer ikke turen.
- Ingen advarsler eller intet svar: intet felt.

## 7. Afprøvning før indbygning

Et lille testsæt fra vores egne data, kørt mod hver kandidatmodel:

- **Kategorier:** alle varenavne, der i dag ligger i "Andet" eller er flyttet i hånden, med den rigtige kategori som
  facit.
- **Tilbudstjek:** par fra tidligere ture, hvor tilbuddet er valgt eller fravalgt i hånden ("Vælg tilbud", "Intet
  tilbud", flyttede varer), plus kendte dårlige match fra spec 12.4.

Krav for at gå videre: mindst 90 % rigtige kategorier, ingen gode tilbud afvist i testsættet, og svar på under to
sekunder i gennemsnit. Resultatet skrives ind i denne fil.

## 8. Senere idéer

- **Madplan mod liste:** "I har pizza på planen, men ingen revet ost på listen."
- **Opskriftslinjer:** linjer fra en opskrift omsat til råvarer og varer, når en opskrift gemmes.
- **Fri tekst:** "2 pk hakket oksekød 8-12%" delt op i navn, mængde og variant, når en vare tilføjes.
- **Embeddings:** vare ↔ tilbud og nye varer ↔ tidligere varer via `bge-m3`, som supplement til nøgleordene.

## 9. Åbne spørgsmål

| Spørgsmål | Hvorfor det betyder noget |
| --- | --- |
| Ollama, vLLM, LM Studio eller andet? | Afgør URL og hvordan modeller installeres. |
| Kan NUC'en nå maskinen (IP, port), og kræves en nøgle? | Appen kalder fra NUC'en. |
| Er maskinen altid tændt? | Hvis ikke, skal køen kunne vente og prøve igen. |
| Hvilken model vinder afprøvningen? | Afgøres i afsnit 7. |

## 10. Faseplan

1. **Forbindelse og afprøvning:** installer modeller, `LocalAi`-opsætning, health-check og testsættet fra afsnit 7.
2. **Kategorier** (6.2).
3. **Tilbudstjek** (6.3).
4. **Enhedspriser** (6.4).
5. **Turgennemgang** (6.5).

Hver fase deployes og bruges en uges tid, før den næste starter.
