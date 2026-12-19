# Se og vælg varianter fra indkøbslisten

19. december 2026. Tilgang A valgt i samtalen samme dag.

## Formål

Appen viser det billigste tilbud på en vare, men husstanden vælger ofte en anden variant. Rugbrød: det billigste er
Lidls MADVÆRKET, men vi køber Schulstad. På handleturen kan man allerede trykke på en vare og se alle tilbud; det skal
også kunne gøres fra indkøbslisten, og appen skal huske valget til næste gang varen kommer på listen.

## Mål

1. **Tryk på priskassen på listen** åbner et tilbudsvindue med alle tilbud, der passer på varen: butik, størrelse,
   pris og kilopris, billigst pr. kilo først. Det er samme visning som på handleturen. Valget gemmes med det samme
   (`PUT /api/shopping-list/items/{id}/offer`), og listen opdateres. Trykker man på varenavnet, åbnes
   rediger-vinduet som før.
2. **Varianter ud over den faste.** Har varen en variant ("Schulstad"), viser vinduet først de tilbud, der passer på
   den. Under overskriften "Andre varianter" kommer de tilbud, der passer på varen uden variant. Så kan man altid
   skifte.
3. **Appen husker mærket.** Når man vælger et tilbud, bliver mærket varens variant, og husstanden husker det for
   varens navn. Mærket er det første ord i tilbuddets overskrift ("SCHULSTAD Rugbrød…" → "Schulstad"). En afkrydsning
   "Husk mærket til næste gang" er slået fra som standard (ændret 19/12: de fleste varer er ligegyldige med mærket). Kommer varen på listen igen uden en variant, får den det
   huskede mærke.
4. **Glemme igen.** Ændrer man varianten i rediger-vinduet, følger det huskede mærke med. Tømmer man feltet, glemmer
   appen mærket.

## Ikke-mål

- Ingen blød præference (tilgang B): har mærket intet tilbud, viser varen ingen tilbudspris.
- Den automatiske prisvalg-logik og turplanlæggeren ændres ikke.
- MCP-værktøjet `choose_item_offer` husker ikke mærker (uændret).

## Tilgange

- **A. Mærket som fast variant (valgt).** Bygger på variant-feltet, som matcheren allerede respekterer, og på listen
  kan man se, hvad appen har husket.
- **B. Blød præference.** Mærket vælges, når det er på tilbud, ellers det billigste. Fravalgt, fordi det kræver
  ændringer i det automatiske valg, som listen, turen og planlæggeren deler.

## Hvordan

- **Ny tabel** `ItemVariantPreferences` (husstand, normaliseret varenavn, variant), på samme måde som
  `ItemStorePreferences`. `ShoppingListWriter` sætter den huskede variant, når der ikke er angivet en.
- **`GetItemOffers`** får `OtherOffers`: tilbud fra `ForItem(…, variant: null, …)`, som ikke allerede er i `Offers`.
  Listen er kun udfyldt, når varen har en variant.
- **`ChooseItemOffer`** får `RememberBrand`. Er det slået til, sættes `item.Variant` til mærket, og præferencen
  gemmes. Mærket afvises og huskes ikke, hvis første ord slutter med "-", er kortere end 3 tegn eller allerede står i
  varens navn. Ord med kun store bogstaver omskrives, så kun første bogstav er stort ("MADVÆRKET" → "Madværket").
- **`UpdateItem`**: ændres varianten, opdateres eller slettes præferencen.
- **Web**: tilbudslisten flyttes ud af `move-sheet` til en delt komponent, som både handleturen og et nyt
  `offers-sheet` på listen bruger. På listen bliver priskassen sin egen knap ved siden af varens tekst.
  Varer med tilbud, men uden priskasse (fx "intet tilbud" valgt), får en lille "Tilbud"-knap.

## Overladt til den, der bygger

Den præcise placering og tapflade for priskasse-knappen i to-kolonne-listen, og ordlyden på de nye tekster.
