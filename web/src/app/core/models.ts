// Mirrors the API's DTOs (camelCase JSON). Dates are "yyyy-MM-dd" strings.

export interface CurrentUser {
  email: string;
  displayName: string;
  householdId: number;
  householdName: string;
}

/** 'Offer': an offer chosen for the item; 'NoOffer': "Intet tilbud" chosen by hand. */
export type FlagSource = 'Manual' | 'Offer' | 'Preference' | 'NoOffer';

export interface OfferBadge {
  offerId: number;
  store: string;
  heading: string;
  price: number;
  lastValidDay: string;
  requiresAppOrMembership: boolean;
  /** The price without the app, when price is a cheaper app or member price. */
  priceWithoutApp?: number | null;
  /** "Lidl Plus", "Netto+" or "medlemspris" when price needs the app or membership. */
  appLabel?: string | null;
  /** 2 for "2 for 15"; price is then one piece's price. */
  buyCount?: number;
}

export interface StoreFlag {
  storeId: number;
  store: string;
  source: FlagSource;
  lastValidDay: string | null;
}

export interface ListItem {
  id: number;
  name: string;
  quantity: string | null;
  variant: string | null;
  tag: string | null;
  categoryId: number | null;
  ingredient: string | null;
  isBought: boolean;
  flag: StoreFlag | null;
  bestOffer: OfferBadge | null;
  offerCount: number;
  isPinned: boolean;
  /** Other variants are on offer ("rugbrød Schulstad": MADVÆRKET), also when offerCount is 0. */
  hasOtherVariants: boolean;
}

export interface StapleSuggestion {
  name: string;
  quantity: string | null;
  reason: 'Pinned' | 'Rhythm';
  rhythmDays: number | null;
  daysSinceLast: number | null;
  lastBought: string | null;
  bestOffer: OfferBadge | null;
}

export interface Category {
  id: number;
  name: string;
  color: string;
  items: ListItem[];
}

export interface Store {
  id: number;
  name: string;
  color: string;
  isHomeStore: boolean;
  stopGroup: string | null;
}

export interface CategoryRef {
  id: number;
  name: string;
  color: string;
}

export interface ShoppingList {
  id: number;
  name: string;
  /** Only items still to buy; bought items are fetched with BoughtPage. */
  categories: Category[];
  stores: Store[];
  allCategories: CategoryRef[];
  boughtCount: number;
}

export interface BoughtPage {
  items: ListItem[];
  total: number;
}

export interface NewItem {
  name: string;
  quantity?: string | null;
  variant?: string | null;
  tag?: string | null;
  store?: string | null;
  offerId?: number | null;
}

export interface ItemUpdate {
  name?: string;
  quantity?: string;
  variant?: string;
  tag?: string;
  categoryId?: number;
  flaggedStoreId?: number;
  clearFlag?: boolean;
  rememberStore?: boolean;
  /** A changed variant becomes the standing one for the item name; a cleared one is forgotten. */
  rememberVariant?: boolean;
}

export interface Suggestion {
  text: string;
  timesBought: number;
}

export type Period = 'today' | 'week' | 'upcoming';

export interface Offer {
  id: number;
  store: string;
  heading: string;
  description: string | null;
  price: number;
  prePrice: number | null;
  validFrom: string;
  validTo: string;
  isEverydayPrice: boolean;
  requiresAppOrMembership: boolean;
  maxPerCustomer: number | null;
  ingredients: string[];
  /** The price with the chain's app or membership; null when there is none. */
  appPrice: number | null;
  /** How many pieces price buys: 2 for "2 for 15". */
  buyCount: number;
  /** One piece: 7,50 for "2 for 15". */
  piecePrice: number;
  /** Discount on one piece when the normal price (prePrice) is known. */
  discountPercent: number | null;
  /** Under 10 % off: no real saving. */
  isSmallDiscount: boolean;
  /** The offer in its catalogue on eTilbudsavis, when the feed named one. */
  catalogLink: string | null;
}

export interface OfferSearch {
  total: number;
  offers: Offer[];
}

export interface TripStorePrice {
  storeId: number;
  price: number;
  appLabel: string | null;
}

/** One item on a saved trip. itemId is the list item (for ticking); null when removed from the list or finished. */
export interface TripItem {
  id: number;
  itemId: number | null;
  name: string;
  variant: string | null;
  quantity: string | null;
  tag: string | null;
  isBought: boolean;
  movedByHand: boolean;
  offerHeading: string | null;
  unitPrice: number | null;
  count: number;
  linePrice: number | null;
  /** Department, in the home store's walking order (categorySort). */
  category: string | null;
  categoryColor: string | null;
  categorySort: number;
  /** "Lidl Plus", "Netto+" or "medlemspris" when unitPrice is an app or member price. */
  priceLabel: string | null;
  /** The item's best offer today per store, for "Flyt til" (active trips only). */
  storePrices: TripStorePrice[] | null;
  lastValidDay: string | null;
  /** The offer the line is placed on, if any. */
  offerId: number | null;
}

/** One offer a list item can be bought on ("Vælg tilbud"). price is for one piece, with the app when there is one. */
export interface ItemOffer {
  offerId: number;
  storeId: number;
  store: string;
  storeColor: string;
  heading: string;
  description: string | null;
  price: number;
  appLabel: string | null;
  requiresAppOrMembership: boolean;
  buyCount: number;
  /** As written in the offer: "1 kg", "125-150 g". */
  size: string | null;
  /** Price per kilo or litre (unitPriceUnit 'kg' or 'l'). */
  unitPrice: number | null;
  unitPriceUnit: string | null;
  firstValidDay: string | null;
  lastValidDay: string;
  isEverydayPrice: boolean;
  /** The offer the item uses now on the list. */
  isCurrent: boolean;
  /** The offer in its catalogue on eTilbudsavis, when the feed named one. */
  catalogLink: string | null;
}

/** The item's offers, cheapest per kilo first; choice says who chose: the app or a person. */
export interface ItemOffers {
  itemId: number;
  name: string;
  quantity: string | null;
  variant: string | null;
  choice: 'Automatic' | 'Offer' | 'NoOffer';
  storeId: number | null;
  offers: ItemOffer[];
  /** Offers the item's variant leaves out ("rugbrød Schulstad": MADVÆRKET); empty without a variant. */
  otherOffers: ItemOffer[];
}

export interface TripVisit {
  storeId: number;
  store: string;
  color: string;
  isHomeStore: boolean;
  subtotal: number;
  items: TripItem[];
}

export interface RecipeIngredient {
  text: string;
  quantity: string | null;
  isMain: boolean;
  ingredient: string | null;
}

export interface Recipe {
  id: number;
  name: string;
  servings: number;
  totalMinutes: number;
  isChildFriendly: boolean;
  isBreadDay: boolean;
  /** Tilbehør (a dressing or sauce): not a dinner, never put on a day. */
  isSide: boolean;
  method: string | null;
  ingredients: RecipeIngredient[];
}

export interface MealPlanDay {
  date: string;
  recipe: Recipe | null;
  onShoppingList: boolean;
}

export interface MealPlan {
  weekStart: string;
  weekEnd: string;
  days: MealPlanDay[];
  /** The household's usual week, Monday to Sunday: B (rugbrød), 1, 2 or - ("B121--2"). */
  template: string;
}

/** A recipe line's best offer in the coming week. */
export interface RecipeOffer {
  text: string;
  isMain: boolean;
  offerId: number;
  store: string;
  heading: string;
  price: number;
  appLabel: string | null;
  saving: number;
  lastValidDay: string;
}

/** A dish in the recipe collection. */
export interface RecipeCard {
  id: number;
  name: string;
  totalMinutes: number;
  isChildFriendly: boolean;
  isBreadDay: boolean;
  /** Tilbehør (a dressing or sauce): not a dinner, never put on a day. */
  isSide: boolean;
  mainIngredients: string[];
  lastEaten: string | null;
  plannedOn: string | null;
  saving: number;
  offers: RecipeOffer[];
}

export type WeekSlot = 'None' | 'BreadDay' | 'Dish1' | 'Dish2';

export interface WeekProposal {
  weekStart: string;
  days: { date: string; slot: WeekSlot; recipeId: number | null; recipe: string | null }[];
  dish1: RecipeCard | null;
  dish2: RecipeCard | null;
  breadDay: RecipeCard | null;
  alternatives: RecipeCard[];
  repeatRuleRelaxed: boolean;
}

export interface ChecklistLine {
  key: string;
  name: string;
  quantity: string | null;
  recipes: string[];
  uses: number;
  basic: string | null;
  onList: boolean;
  onListQuantity: string | null;
  checked: boolean;
}

export interface BasketChecklist {
  weekStart: string | null;
  recipeId: number | null;
  recipes: string[];
  lines: ChecklistLine[];
  skippedDays: number;
}

export interface BasketChoice {
  key: string;
  quantity?: string | null;
}

export interface BasketAdded {
  weekStart: string | null;
  recipes: string[];
  items: { name: string; quantity: string | null; recipes: string[] }[];
  skippedDays: number;
  skippedBasics: string[];
}

export interface MealSettings {
  template: string;
  repeatAfterDays: number;
  breadDayRecipeId: number;
  breadDay: { text: string; quantity: string | null }[];
}

export interface TripStoreOption {
  storeId: number;
  name: string;
  color: string;
  isHomeStore: boolean;
  stopGroup: string | null;
  onTrip: boolean;
}

/** A saved shopping trip; finishedAt null = in progress. */
export interface Trip {
  id: number;
  createdAt: string;
  finishedAt: string | null;
  estimatedSaving: number;
  visits: TripVisit[];
  stores: TripStoreOption[];
  newItems: { count: number; names: string[] };
  text: string;
}

export interface TripSummary {
  id: number;
  createdAt: string;
  finishedAt: string | null;
  stores: string[];
  itemCount: number;
  boughtCount: number;
  total: number;
}

export interface TripPage {
  items: TripSummary[];
  total: number;
}
