# Se og vælg varianter fra indkøbslisten – implementeringsplan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Tryk på priskassen på listen viser alle tilbud på varen; et valgt tilbuds mærke bliver varens variant og huskes til næste gang.

**Architecture:** En ny tabel `ItemVariantPreferences` og en hjælper `VariantMemory` (mærke fra overskrift, husk/glem, slå op) bruges af `ChooseItemOffer`, `UpdateItem` og `ShoppingListWriter`. `GetItemOffers` får `OtherOffers` (varen uden variant). I web flyttes tilbudslisten fra `move-sheet` til en delt komponent, som et nyt `offers-sheet` på listen også bruger.

**Tech Stack:** .NET 10 minimal API, EF Core (Postgres; SQLite i tests), xunit v3; Angular (signals, standalone).

**Spec:** `docs/superpowers/specs/2026-12-19-tilbud-paa-listen-design.md`

## Global Constraints

- Mærket er første ord i tilbudsoverskriften; afvises hvis det slutter med "-", er kortere end 3 tegn, eller (normaliseret) står i varens navn. Ord i kun store bogstaver omskrives, så kun første bogstav er stort ("MADVÆRKET" → "Madværket").
- "Husk mærket til næste gang" er slået til som standard.
- Varenavn i præferencen normaliseres med `IngredientMatcher.Normalize`, ligesom `ItemStorePreferences`.
- MCP `choose_item_offer` husker ikke mærker.
- Brugerens ucommittede ændring i `AddItems.cs` må ikke røres eller committes.

## Review Focus

1. Mærket afvises (fx "Softkerne- eller græskar…"): valget gemmes stadig, men varianten og præferencen ændres ikke.
2. Rediger-vinduet sender altid `variant`: præferencen må kun ændres, når varianten faktisk ændres.
3. Et valgt tilbud fra "Andre varianter" skifter varianten, så det nye mærkes tilbud står øverst næste gang vinduet åbnes.
4. Varen tilføjes med en variant: den huskede variant må ikke overskrive den.
5. En vare med "intet tilbud" valgt har ingen priskasse, men skal stadig kunne åbne vinduet.

---

### Task 1: Husk mærket (backend)

**Files:**
- Create: `src/MealPlanner.Api/Domain/ItemVariantPreference.cs`, `src/MealPlanner.Api/Common/Lists/VariantMemory.cs`, migration `ItemVariantPreferences`
- Modify: `AppDbContext.cs`, `HouseholdConfigurations.cs`, `ShoppingListWriter.cs`, `UpdateItem.cs`
- Test: `tests/MealPlanner.Tests/Common/VariantMemoryTests.cs`

**Interfaces – Produces:**
- `ItemVariantPreference { Id, HouseholdId, Household, ItemName (max 200), Variant (max 200) }`, unique (HouseholdId, ItemName).
- `static string? VariantMemory.BrandOf(string heading, string itemName)`
- `static Task VariantMemory.RememberAsync(AppDbContext db, int householdId, string itemName, string? variant, CancellationToken ct)`: null/blank variant sletter præferencen. Gemmer ikke.
- `static Task<Dictionary<string,string>> VariantMemory.LoadAsync(AppDbContext db, int householdId, CancellationToken ct)`: normaliseret navn → variant.

- [ ] Test `BrandOf`: "SCHULSTAD Rugbrød, boller eller sandwichbrød" → "Schulstad"; "Schulstad Det Gode brød" → "Schulstad"; "MADVÆRKET Solsikkerugbrød" → "Madværket"; "Softkerne- eller græskar-solsikke rugbrød" → null; "Rugbrød fra bageren" (vare "Rugbrød") → null; "Irma rugbrød" → "Irma".
- [ ] Test: `RememberAsync` + `ShoppingListWriter.AddAsync([new("rugbrød")])` giver varen variant "Schulstad"; `AddAsync([new("Rugbrød", Variant: "Kohberg")])` beholder "Kohberg"; `RememberAsync(…, null)` og derefter tilføjelse giver ingen variant.
- [ ] Kør testene: fejler (typer findes ikke).
- [ ] Implementér entity, config, DbSet, `VariantMemory`, writeren (`variant ??= memory[Normalize(name)]`, før `SameItem`), og `UpdateItem`: når `c.Variant` ændrer varens variant → `RememberAsync`.
- [ ] `dotnet ef migrations add ItemVariantPreferences --project src/MealPlanner.Api --output-dir Common/Data/Migrations`
- [ ] Kør `dotnet test`: alt grønt. Commit (uden `AddItems.cs`).

### Task 2: Andre varianter og husk ved valg (backend)

**Files:**
- Modify: `GetItemOffers.cs`, `ChooseItemOffer.cs`
- Test: `tests/MealPlanner.Tests/Features/ShoppingList/ItemOfferChoiceTests.cs`

**Interfaces:**
- Consumes: `VariantMemory.BrandOf`, `VariantMemory.RememberAsync`.
- Produces: `GetItemOffers.Response` får sidste felt `List<Alternative> OtherOffers` (samme sortering; tom uden variant). `ChooseItemOffer.Command`/`Body` får `bool RememberBrand = false`. `static Task ChooseItemOffer.RememberBrandAsync(AppDbContext db, int householdId, ShoppingListItem item, OfferLookup.CurrentOffer offer, CancellationToken ct)` (sætter `item.Variant` og præferencen, når `BrandOf` giver et mærke).

- [ ] Test: vare "Skyr" med variant "Cheasy" → `Offers` = [Coop], `OtherOffers` = [Lidl, Løvbjerg]; uden variant er `OtherOffers` tom.
- [ ] Test: `RememberBrandAsync` med Lidl-tilbuddet → varens variant "Madværket", præference gemt; med Løvbjerg-tilbuddet ("Dr. Oetker dessert…") → "Dr." afvist (under 3 tegn), intet ændret.
- [ ] Kør: fejler. Implementér; `Build` beregner `OtherOffers` via `offers.ForItem(item.IngredientId, item.Name, null, item.Quantity)` minus `candidates`. `IsCurrent` gælder også i `OtherOffers`.
- [ ] `dotnet test` grønt. Commit.

### Task 3: Tilbudsvindue på listen (web)

**Files:**
- Create: `web/src/app/shared/offer-choices.ts`, `web/src/app/pages/list/offers-sheet.ts`
- Modify: `move-sheet.ts`, `list-page.ts`, `list-page.scss`, `models.ts`, `api.ts`, i18n-filen

**Interfaces:**
- `OfferChoices` (`app-offer-choices`): input `offers: ItemOffers`, input `placedOfferId: number | null | undefined` (turens eget valg ved Automatic), output `chosen: OfferChosen`. Viser `offers` og, hvis ikke tom, overskriften "Andre varianter" + `otherOffers`; derefter "Intet tilbud" og "Vælg automatisk".
- `Api.chooseItemOffer(id, offerId, noOffer = false, rememberBrand = false)`.
- `OffersSheet` (`app-offers-sheet`): input `item: ListItem | null`, output `closed`. Henter `itemOffers`, viser afkrydsningen "Husk mærket til næste gang" (til) og `OfferChoices`; ved valg: `chooseItemOffer(…, remember)`, `ListStore.reload()`, luk.

- [ ] Flyt tilbudslisten fra `move-sheet` til `OfferChoices`; handleturen opfører sig som før.
- [ ] Listen: rækken bliver et grid (tekst-knap, pris-knap under, afkrydsning i højre side over begge rækker). Pris-knappen vises ved `bestOffer` eller `offerCount > 0` (så en lille "Tilbud"-knap) og åbner `OffersSheet`.
- [ ] `npm run build` i `web`: ingen fejl. Commit.

### Task 4: Verificér i appen

- [ ] Start API og web lokalt. På listen: tryk på priskassen for en vare med flere tilbud, vælg en anden variant, og se at varen får mærket og ny pris. Tilføj den samme vare igen efter at have købt den, og se at mærket kommer på automatisk.
