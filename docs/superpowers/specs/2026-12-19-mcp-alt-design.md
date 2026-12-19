# Alt fra MCP

19. december 2026. Godkendt i samtalen samme dag ("Ja lav det hele").

## Formål

Claude skal kunne gøre alt via MCP, som man kan i appen, inklusive at slette og fortryde. Derudover skal det, som
appen har lært, og som ingen i dag kan rydde op i, kunne ses og glemmes. API-nøgler og login holdes ude af MCP: en nøgle
må ikke kunne lave nye nøgler.

## Værktøjer

Ét værktøj pr. handling, som de eksisterende. Hvert værktøj kalder samme handler som HTTP-endpointet. Sletninger er
markeret `Destructive = true`.

| Område | Værktøj | Bag ved |
|---|---|---|
| Liste | `remove_from_shopping_list(itemIds)` | `RemoveItems.Handler.RemoveAsync` (ny handler, `DELETE /api/shopping-list/items/{id}`) |
| Liste | `set_item_bought(itemId, bought, storeId?)` | `SetBought.Handler` |
| Liste | `clear_bought()` | `RemoveItems.Handler.ClearBoughtAsync` |
| Liste | `get_bought(skip, take)` | `GetBought.Handler` |
| Faste varer | `list_pinned_staples`, `pin_staple(name, defaultQuantity?)`, `unpin_staple(name)`, `snooze_staple(name)` | `ManageStaples.Handler` (ny) |
| Basisvarer | `list_pantry`, `add_to_pantry(name)`, `remove_from_pantry(name)` | `ManagePantry.Handler` (ny) |
| Madplan | `get_meal_settings`, `save_meal_settings(template?, repeatAfterDays?, breadDay?)` | `MealSettings.Handler` |
| Ture | `list_trips(skip, take)`, `add_trip_items_to_list(tripId, tripItemIds)` | `ListTrips.Handler`, `AddTripItemsToList.Handler` |
| Tilbud | `reset_offer_mapping(offerId)` | ny `ResetOfferMapping` (`DELETE /api/offers/{id}/mapping`) |
| Det lærte | `list_learned`, `forget_learned(kind, name)` | ny `Learned` (`GET /api/learned`, `DELETE /api/learned`) |

- **`reset_offer_mapping`**: fjerner "koblet i hånden", og matcheren vælger ingredienser igen for netop det tilbud.
  Lokale tilbud afvises, fordi deres ingrediens er fast.
- **`list_learned`** viser husstandens lærte kategorier (ord → kategori), faste butikker (vare → butik) og huskede
  mærker (vare → variant).
- **`forget_learned(kind, name)`**: `kind` er `category`, `store` eller `variant`. Navnet sammenlignes normaliseret,
  og et ukendt navn giver en fejl. Delte (ikke-lærte) kategoriregler kan ikke slettes.

## Ikke-mål

- API-nøgler, login og logout.
- Forslag til varenavne under indtastning (`/api/shopping-list/suggestions`). Det hjælper kun skrivning i appen.
- Ændringer i appens skærme.

## Tilgange

- **Ét værktøj pr. handling (valgt).** Følger de eksisterende 34 værktøjer, og en sletning kan markeres destructive
  for sig.
- **Samlede `manage_*`-værktøjer med en `action`.** Færre værktøjer, men læse og slette får samme markering, og
  beskrivelserne bliver lange. Fravalgt.
