# MCP-vedligehold runde 1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Claude kan via MCP gøre lokale tilbud permanente, se/flette/slette ingredienser og fjerne ord, og læse/slette/omdøbe opskrifter.

**Architecture:** Hver handling er en fil i `src/MealPlanner.Api/Features/<Område>/` med `Command`/`Response`, en `Handler` og en `Map` (HTTP-endpoint), registreret i områdets `<Område>Module`. MCP-værktøjet i `src/MealPlanner.Api/Mcp/` kalder handleren og pakker `Result<T>` ud med `Unwrap`. Fælles efterarbejde efter ingrediensændringer (genmatch af tilbud, genkobling af opskriftslinjer) samles i én hjælper.

**Tech Stack:** .NET 10, ASP.NET Core minimal APIs, EF Core (SQL Server, migrationer i `Common/Data/Migrations`), Hangfire, ModelContextProtocol, xUnit v3 mod `TestDb` (SQLite in-memory).

**Spec:** `docs/superpowers/specs/2026-12-12-mcp-vedligehold-design.md`

## Global Constraints

- Kode, kommentarer og værktøjsbeskrivelser på engelsk med danske eksempler, som de eksisterende værktøjer.
- Hvert nyt MCP-værktøj sætter `Title`, og `ReadOnly`/`Destructive`/`Idempotent` som de eksisterende.
- Ingen ændring af matchreglerne eller af hvad `OffersRematched` tæller (runde 2).
- Migration: `dotnet ef migrations add <Name> --project src/MealPlanner.Api --output-dir Common/Data/Migrations`.
- Fremmednøgler til `Ingredient` håndteres eksplicit i koden (sæt null / fjern rækker) – stol ikke på cascade.
- Tests: `dotnet test tests/MealPlanner.Tests` skal være grøn efter hver task (372 tests før start).
- Commit kun de filer, tasken rører (`git add -- <paths>`); `Features/ShoppingList/AddItems.cs` har en løs ændring, der ikke skal med.

## Review Focus

- Flet en ingrediens ind i sig selv (`from` = `into`) → afvises med en læsbar fejl, intet ændres.
- Flet hvor et håndmappet tilbud allerede har både `from` og `into` → tilbuddet ender med `into` én gang (ingen dobbelt nøgle i `OfferIngredient`).
- Slet en ingrediens, der er matchet på Tjek-tilbud og lokale tilbudsrækker → ingen FK-fejl; tilbuddene mister kun den ingrediens.
- `add_recipe` med `recipeId` fra en anden husstand → NotFound, ikke overskrivning.
- `add_local_offer` uden `isPermanent` i to butikker, hvor kun den ene havde et permanent tilbud → kun den butiks nye tilbud er permanent.

---

### Task 1: Permanente lokale tilbud og `update_local_offer`

**Files:**
- Modify: `src/MealPlanner.Api/Domain/LocalOffer.cs`
- Modify: `src/MealPlanner.Api/Features/LocalOffers/LocalOfferView.cs`
- Modify: `src/MealPlanner.Api/Features/LocalOffers/AddLocalOffer.cs`
- Create: `src/MealPlanner.Api/Features/LocalOffers/UpdateLocalOffer.cs`
- Modify: `src/MealPlanner.Api/Features/LocalOffers/LocalOffersModule.cs`
- Modify: `src/MealPlanner.Api/Mcp/LocalOfferTools.cs`
- Create: migration `LocalOfferPermanent` in `src/MealPlanner.Api/Common/Data/Migrations/`
- Test: `tests/MealPlanner.Tests/Domain/LocalOfferTests.cs`, `tests/MealPlanner.Tests/Features/LocalOffers/LocalOfferHandlerTests.cs`

**Interfaces:**
- Produces: `LocalOffer.IsPermanent` (bool); `LocalOfferDto.IsPermanent` (sidste positionelle parameter);
  `AddLocalOffer.Command(..., bool? IsPermanent = null)`;
  `UpdateLocalOffer.Command(int Id, bool? IsPermanent = null, string? Note = null)`,
  `UpdateLocalOffer.Handler(AppDbContext db, TimeProvider clock).HandleAsync(Command, CancellationToken) : Task<Result<LocalOfferDto>>`;
  `PATCH /api/local-offers/{id}`; MCP `update_local_offer(id, isPermanent?, note?)`.

- [ ] **Step 1: Write the failing tests**

```csharp
// LocalOfferTests
[Fact] public void Permanent_offer_is_never_stale()
{   var offer = new LocalOffer { LastConfirmedUtc = Now.AddDays(-400), IsPermanent = true };
    Assert.False(offer.IsStale(Now)); }

// LocalOfferHandlerTests
[Fact] public async Task New_price_inherits_permanent_from_the_offer_it_replaces_in_that_store()
{   // add rema+løvbjerg 7.99; update the REMA one to IsPermanent=true; add rema+løvbjerg 6.95 without IsPermanent
    // → REMA's new offer IsPermanent, Løvbjerg's not
}
[Fact] public async Task Explicit_isPermanent_false_overrides_the_replaced_offer() { /* ... Added.All(!IsPermanent) */ }
[Fact] public async Task Update_sets_permanent_and_note_without_ending_or_confirming()
{   // clock +40 days, update(id, true, "Altid 7,99") → IsPermanent, Note == "Altid 7,99", !IsStale, !IsEnded,
    // LastConfirmedUtc unchanged
}
[Fact] public async Task Update_leaves_fields_it_is_not_given() { /* update(id, Note: "x") keeps IsPermanent */ }
[Fact] public async Task Update_of_an_ended_offer_is_invalid() { /* Error message contains "ended" */ }
[Fact] public async Task Update_of_an_unknown_offer_is_not_found() { }
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/MealPlanner.Tests --filter "FullyQualifiedName~LocalOffer"`
Expected: build errors (`IsPermanent`, `UpdateLocalOffer` unknown).

- [ ] **Step 3: Implement**

`IsPermanent` with xml doc; `IsStale` returns false when permanent. `AddLocalOffer`: per store, `IsPermanent = command.IsPermanent ?? replaced.Any(r => r.StoreId == storeId && r.IsPermanent)`.
`UpdateLocalOffer` mirrors `ConfirmLocalOffer` (NotFound / Invalid when ended); empty note string clears the note; trims.
Register handler, map `PATCH /api/local-offers/{id:int}` with `.RequireAuthorization()`. MCP: `add_local_offer` gets
`isPermanent` ("true for a price that never needs checking, e.g. milk always 7.99; left out, a new price keeps the
replaced offer's setting"); `update_local_offer` (`Destructive = false, Idempotent = true`); `list_local_offers`
description mentions that permanent offers are never stale. Then add the migration (`bool`, default false).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test tests/MealPlanner.Tests`
Expected: all pass.

- [ ] **Step 5: Commit** — "Let a local offer be permanent and update it in place"

---

### Task 2: `list_ingredients` og advarsler i `add_ingredient`

**Files:**
- Create: `src/MealPlanner.Api/Features/Offers/ListIngredients.cs`
- Create: `src/MealPlanner.Api/Common/Matching/IngredientWords.cs`
- Modify: `src/MealPlanner.Api/Features/Offers/AddIngredient.cs`, `OffersModule.cs`, `src/MealPlanner.Api/Mcp/OfferTools.cs`
- Test: `tests/MealPlanner.Tests/Features/Offers/IngredientUpkeepTests.cs` (new; used by tasks 2–4)

**Interfaces:**
- Produces: `IngredientWords.Conflicts(IEnumerable<IngredientAlias> aliases) : List<string>` (ord der både er keyword og
  exclusion af en af slagsene); `ListIngredients.Query(string? Text = null)`;
  `ListIngredients.IngredientDto(int Id, string Name, string Category, bool IsShared, List<string> Keywords, List<string> Exclusions, List<string> OfferExclusions, int OffersThisWeek, int RecipeLines, int ActiveLocalOffers, List<string> Conflicts)`;
  `ListIngredients.Response(int Total, List<IngredientDto> Ingredients)`;
  `ListIngredients.Handler(AppDbContext db, TimeProvider clock).HandleAsync(Query, int householdId, CancellationToken) : Task<Result<Response>>`;
  `GET /api/ingredients?text=`; MCP `list_ingredients(text?)`;
  `AddIngredient.Response` gets a last parameter `List<string> Warnings`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Lists_words_and_usage_sorted_by_name()
{   // Skiveost (keywords skiveost; exclusion "smøreost"), Skæreost; one current offer matched to Skiveost,
    // one recipe line linked to Skæreost
    // → names ["Skiveost","Skæreost"] (da-DK order), Skiveost.Exclusions == ["smøreost"], OffersThisWeek 1,
    //   Skæreost.RecipeLines 1
}
[Fact] public async Task Text_filters_on_name_and_keywords() { /* text "skive" → Skiveost only */ }
[Fact] public async Task Other_households_ingredients_are_left_out() { }
[Fact] public async Task Add_warns_when_a_word_is_both_keyword_and_exclusion()
{   // add Kaffe keywords ["kaffekapsler"], then exclusions ["kaffekapsler"]
    // → Warnings == ["'kaffekapsler' is both a keyword and an exclusion"]; Conflicts in list_ingredients the same word
}
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/MealPlanner.Tests --filter "FullyQualifiedName~IngredientUpkeep"`; expected build errors.

- [ ] **Step 3: Implement** — "this week" = same window as `SearchOffers` `Period.Week` (valid on one of the next seven days, household's active stores); fuzzy filter with `FuzzySearch.Score` on name and each keyword (> 0); order by name with `StringComparer.Create(da-DK, true)`. MCP `list_ingredients` (`ReadOnly = true, Idempotent = true`): "Use before add_ingredient to avoid duplicates; conflicts should be fixed with remove_ingredient_words." Warning text exactly as in the test.

- [ ] **Step 4: Run tests** — all pass.

- [ ] **Step 5: Commit** — "List ingredients with their words and warn about conflicting words"

---

### Task 3: Fælles efterarbejde og `remove_ingredient_words`

**Files:**
- Create: `src/MealPlanner.Api/Common/Matching/IngredientChanges.cs`
- Create: `src/MealPlanner.Api/Features/Offers/RemoveIngredientWords.cs`
- Modify: `AddIngredient.cs` (use the helper), `OffersModule.cs`, `Mcp/OfferTools.cs`
- Test: `IngredientUpkeepTests.cs`

**Interfaces:**
- Produces: `IngredientChanges.AfterChangeAsync(AppDbContext db, int householdId, CancellationToken ct) : Task<(int OffersRematched, int RecipeLinesLinked)>` (calls `OfferRematcher.RematchAllAsync` then `RecipeRelinker.RelinkAsync`);
  `RemoveIngredientWords.Command(string Name, List<string>? Keywords = null, List<string>? Exclusions = null, List<string>? OfferExclusions = null)`;
  `RemoveIngredientWords.Response(string Name, List<string> Keywords, List<string> Exclusions, List<string> OfferExclusions, List<string> NotFound, int OffersRematched, int RecipeLinesLinked)`;
  `Handler(AppDbContext db).HandleAsync(Command, int householdId, CancellationToken) : Task<Result<Response>>`;
  `POST /api/ingredients/remove-words`; MCP `remove_ingredient_words`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Removes_an_exclusion_and_rematches()
{   // Kaffe with keyword+exclusion "kaffekapsler"; offer "Kaffekapsler 10 stk" unmatched
    // remove exclusions ["kaffekapsler"] → Exclusions empty, offer now matched to Kaffe
}
[Fact] public async Task Words_that_are_not_there_are_reported() { /* NotFound == ["xyz"] */ }
[Fact] public async Task The_last_keyword_cannot_be_removed() { /* error contains "last keyword" */ }
[Fact] public async Task Unknown_ingredient_is_not_found() { }
```

- [ ] **Step 2: Run to verify they fail.**

- [ ] **Step 3: Implement** — words normalized with `IngredientMatcher.Normalize`, matched against aliases of the
  right kind (keyword / exclusion part-only / exclusion whole-offer); remove the alias rows explicitly. MCP
  `Destructive = true, Idempotent = true`.

- [ ] **Step 4: Run tests** — all pass.

- [ ] **Step 5: Commit** — "Remove keywords and exclusions from an ingredient"

---

### Task 4: `merge_ingredient` og `delete_ingredient`

**Files:**
- Create: `src/MealPlanner.Api/Features/Offers/MergeIngredient.cs`, `src/MealPlanner.Api/Features/Offers/DeleteIngredient.cs`
- Modify: `OffersModule.cs`, `Mcp/OfferTools.cs`
- Test: `IngredientUpkeepTests.cs`

**Interfaces:**
- Consumes: `IngredientChanges.AfterChangeAsync` (task 3), `MaterializeLocalOffersJob.Enqueue(IBackgroundJobClient)`.
- Produces: `MergeIngredient.Command(string From, string Into)`;
  `MergeIngredient.Response(string Into, List<string> Keywords, List<string> Exclusions, List<string> OfferExclusions, int RecipeLinesMoved, int ListItemsMoved, int LocalOffersMoved, int LocalOffersEnded, int OffersRematched, int RecipeLinesLinked)`;
  `MergeIngredient.Handler(AppDbContext db, IBackgroundJobClient jobs, TimeProvider clock)`;
  `DeleteIngredient.Command(string Name)`;
  `DeleteIngredient.Response(string Name, int RecipeLinesUnlinked, int ListItemsUnlinked, int OffersUnmapped, int OffersRematched, int RecipeLinesLinked)`;
  `DeleteIngredient.Handler(AppDbContext db, IBackgroundJobClient jobs)`;
  both `HandleAsync(Command, int householdId, CancellationToken) : Task<Result<Response>>`;
  `POST /api/ingredients/merge`, `DELETE /api/ingredients?name=`; MCP `merge_ingredient(from, into)`, `delete_ingredient(name)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Merge_moves_words_lines_items_and_offers_then_deletes_the_source()
{   // Skæreost (keyword skæreost, exclusion "smøre"), Skiveost; recipe line + list item + manually mapped offer
    // on Skæreost; active local offer in REMA on Skæreost
    // → Skiveost.Keywords contains "skæreost", Exclusions contains "smøre"; line, item, local offer point at
    //   Skiveost; manual offer has [Skiveost]; Skæreost gone; MaterializeLocalOffersJob queued once
}
[Fact] public async Task Merge_ends_the_source_local_offer_where_the_target_already_has_one_in_that_store() { }
[Fact] public async Task Merge_keeps_one_mapping_when_an_offer_had_both() { }
[Fact] public async Task Merge_into_itself_is_invalid() { }
[Fact] public async Task Delete_unlinks_lines_and_items_but_keeps_their_text() { }
[Fact] public async Task Delete_removes_the_ingredient_from_matched_and_local_offer_rows() { }
[Fact] public async Task Delete_is_refused_while_an_active_local_offer_uses_it() { /* message names end_local_offer and merge_ingredient */ }
[Fact] public async Task Delete_takes_ended_local_offers_along() { }
```

- [ ] **Step 2: Run to verify they fail.**

- [ ] **Step 3: Implement** — both resolve names among shared + household ingredients (case-insensitive; NotFound
  otherwise). `OfferIngredient` rows for `from`: merge adds `into` when missing, then removes `from`'s row; delete just
  removes. Set `RecipeIngredient.IngredientId`/`ShoppingListItem.IngredientId` explicitly (to `into` or null). Remove
  aliases explicitly. One `SaveChangesAsync` before `AfterChangeAsync`, then `MaterializeLocalOffersJob.Enqueue`.
  MCP: merge `Destructive = true, Idempotent = false`; delete `Destructive = true, Idempotent = true`; descriptions say
  to check `list_ingredients` first and that merging is preferred for duplicates.

- [ ] **Step 4: Run tests** — all pass.

- [ ] **Step 5: Commit** — "Merge and delete ingredients"

---

### Task 5: Opskrifter – `get_recipe`, `delete_recipe`, omdøb via id

**Files:**
- Modify: `src/MealPlanner.Api/Features/Recipes/GetRecipes.cs` (handler for one recipe), `DeleteRecipe.cs` (handler), `AddRecipe.cs`, `RecipesModule.cs`, `src/MealPlanner.Api/Mcp/MealTools.cs`
- Modify: `README.md` (MCP tool list in phase lines / "After v1": the new tools), `SPEC.md` §6 if it lists tools
- Test: `tests/MealPlanner.Tests/Features/Recipes/RecipeUpkeepTests.cs` (new)

**Interfaces:**
- Produces: `GetRecipes.Handler(AppDbContext db).GetOneAsync(int? id, string? name, int householdId, CancellationToken) : Task<Result<RecipeViews.RecipeDto>>`;
  `DeleteRecipe.Response(int Id, string Name, int DaysRemoved)`;
  `DeleteRecipe.Handler(AppDbContext db).HandleAsync(int id, int householdId, CancellationToken) : Task<Result<Response>>`
  (HTTP keeps returning 204/404);
  `AddRecipe.Command(..., int? RecipeId = null)`; MCP `get_recipe(id?, name?)`, `delete_recipe(id)`, `add_recipe(recipeId?)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Get_returns_every_line_and_the_method_by_id_or_name() { }
[Fact] public async Task Get_without_id_or_name_is_invalid() { }
[Fact] public async Task Delete_removes_the_recipe_and_its_plan_days() { /* DaysRemoved == 2 */ }
[Fact] public async Task Delete_of_another_households_recipe_is_not_found() { }
[Fact] public async Task Save_with_recipeId_renames_the_recipe() { /* "Frikadeller og agurkesalat" → "Frikadeller", same Id, Replaced */ }
[Fact] public async Task Save_with_recipeId_to_a_name_another_recipe_has_is_invalid() { }
[Fact] public async Task Save_with_another_households_recipeId_is_not_found() { }
```

- [ ] **Step 2: Run to verify they fail.**

- [ ] **Step 3: Implement** — `GetRecipes` single endpoint and MCP call `GetOneAsync`. `DeleteRecipe` endpoint maps
  NotFound → 404, success → 204. MCP: `get_recipe` (`ReadOnly`), `delete_recipe` (`Destructive = true, Idempotent = true`,
  "removes it from the meal plan days too; use get_recipes to find the id"), `add_recipe` describes `recipeId`
  ("replace exactly this recipe, also its name; use to rename or fix a duplicate"). Register handlers.

- [ ] **Step 4: Run tests** — `dotnet test tests/MealPlanner.Tests`; all pass. Also `dotnet build src/MealPlanner.Api -c Release` with no new warnings.

- [ ] **Step 5: Commit** — "Read, delete and rename recipes through MCP"
