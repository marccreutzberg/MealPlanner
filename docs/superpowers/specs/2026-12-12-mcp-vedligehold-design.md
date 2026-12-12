# MCP-værktøjer til at vedligeholde data – runde 1

12. december 2026. Godkendt i samtalen samme dag.

## Formål

Claude vedligeholder MealPlanners data via MCP, men kan i dag kun tilføje: ingredienser kan ikke ses, slettes eller
lægges sammen, ord kan ikke fjernes, opskrifter kan ikke læses hele, slettes eller omdøbes, og en fast lokal pris
bliver ved med at blive markeret som forældet. Det giver gætteri, dubletter (Skæreost/Skiveost) og modsigelser
("kaffekapsler" både keyword og exclusion på Kaffe). Målet er, at Claude selv kan holde data rene.

Runde 1 dækker ønskelistens punkt 1, 2–4 og 8–9. Runde 2 (prøvekørsel og rigtigt `offersRematched`, matchregler,
bladring i `search_offers`, rester på madplanen) kommer bagefter.

## Mål

1. **Lokale tilbud, der aldrig bliver forældede.** `add_local_offer` får `isPermanent`. Et nyt værktøj
   `update_local_offer` sætter `isPermanent` og/eller `note` på et eksisterende tilbud uden at afslutte det.
2. **`list_ingredients`** viser ingredienser med keywords, exclusions og offerExclusions og hvor meget der bruger dem.
3. **`merge_ingredient`** og **`delete_ingredient`**.
4. **`remove_ingredient_words`**, og `add_ingredient` advarer om ord, der både er keyword og exclusion.
5. **`get_recipe`** læser en hel opskrift via id eller navn.
6. **`delete_recipe`**, og `add_recipe` kan erstatte en opskrift via id, så navnet kan ændres.

## Ikke-mål

- Ændring af matchreglerne og af `offersRematched` (runde 2).
- Nye skærme i appen. HTTP-endpoints følger med, hvor det er naturligt (handlerne deles), men appen bruger dem ikke.

## Tilgange

- **Valgt: få, målrettede værktøjer** (et pr. handling) oven på de eksisterende handlere. Passer til projektets
  mønster (én fil pr. handling i `Features/<Område>/`, MCP-tools kalder handleren) og giver Claude klare navne.
- Fravalgt: ét stort `update_ingredient` med add/remove/rename/merge i ét kald – sværere at beskrive og at bruge rigtigt.
- Fravalgt: `staleAfterDays` i stedet for `isPermanent` – ønsket var "aldrig forældet"; et antal dage kan komme senere.

## Design

### Lokale tilbud

- `LocalOffer.IsPermanent` (bool, standard false, migration). `IsStale` er altid false for et permanent tilbud.
  `LocalOfferDto` får `IsPermanent`.
- `add_local_offer(isPermanent?)`: udeladt arver det nye tilbud værdien fra det tilbud i samme butik, det erstatter
  (en ny mælkepris forbliver permanent); ellers false.
- `update_local_offer(id, isPermanent?, note?)`: ændrer kun de felter, der er givet. Prisændringer går fortsat
  gennem `add_local_offer`. Et afsluttet tilbud kan ikke ændres.

### Ingredienser

- `list_ingredients(text?)`: husstandens og de fælles ingredienser, filtreret med fuzzy søgning på navn og keywords.
  Pr. ingrediens: id, navn, kategori, `isShared`, keywords, exclusions, offerExclusions, antal tilbud denne uge,
  antal opskriftslinjer, antal aktive lokale tilbud, og `conflicts` (ord der både er keyword og exclusion).
- `merge_ingredient(from, into)`: flytter keywords, exclusions og offerExclusions (uden dubletter), opskriftslinjer,
  varer på indkøbslisten, lokale tilbud og håndmappede tilbud fra `from` til `into` og sletter `from`. Har `into`
  allerede et aktivt lokalt tilbud i samme butik, afsluttes `from`s tilbud dér i stedet for at blive flyttet.
  Bagefter matches tilbud og opskriftslinjer igen, og lokale tilbud publiceres igen.
- `delete_ingredient(name)`: afvises, hvis et aktivt lokalt tilbud bruger ingrediensen (afslut det eller brug
  merge). Afsluttede lokale tilbud slettes med. Opskriftslinjer og listevarer mister koblingen men beholder teksten;
  håndmappede tilbud mister ingrediensen. Bagefter matches der igen (linjer kan finde en anden ingrediens).
- `remove_ingredient_words(name, keywords?, exclusions?, offerExclusions?)`: fjerner ordene; ord der ikke findes,
  nævnes i svaret. Det sidste keyword kan ikke fjernes (så matcher ingrediensen intet). Bagefter matches der igen.
- `add_ingredient` får `warnings` i svaret, fx "'kaffekapsler' er både keyword og exclusion".
- Fælles ingredienser (HouseholdId null) kan flettes og slettes af husstanden; der er én husstand i dag.

### Opskrifter

- `get_recipe(id?, name?)`: alle linjer med mængde, hovedingrediens og matchet ingrediens samt fremgangsmåden
  (`RecipeViews.RecipeDto`).
- `delete_recipe(id)`: samme regler som `DELETE /api/recipes/{id}` (fjernes fra madplanens dage, varer på listen
  bliver), flyttet ind i en handler som MCP og endpoint deler. Svarer med navnet og antal dage, den blev fjernet fra.
- `add_recipe(recipeId?)`: med id erstattes netop den opskrift, også navnet. Bruger en anden opskrift allerede det
  nye navn, afvises kaldet. Uden id virker det som i dag (efter navn).

## Overladt til den, der bygger

Navne på handlere og DTO'er, beskrivelsestekster til værktøjerne (engelsk, med danske eksempler som de andre),
og tests i `tests/MealPlanner.Tests/Features/` mod `TestDb`.
