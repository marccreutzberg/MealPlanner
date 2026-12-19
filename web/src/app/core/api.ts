import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  BasketAdded, BasketChecklist, BasketChoice, BoughtPage, CurrentUser, ItemOffers, ItemUpdate, ListItem, MealPlan, MealSettings, NewItem,
  OfferSearch, Period, Recipe, RecipeCard, ShoppingList, StapleSuggestion, Suggestion, Trip, TripPage, WeekProposal,
} from './models';

/** Where dishes go in the basket from: a meal plan week or one recipe. */
export type BasketSource = { week: string } | { recipeId: number };

function basketUrl(source: BasketSource): string {
  return 'week' in source ? `/api/meal-plans/${source.week}` : `/api/recipes/${source.recipeId}`;
}

/** Typed access to the MealPlanner API. Same origin, so the auth cookie goes along by itself. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  me() {
    return firstValueFrom(this.http.get<CurrentUser>('/api/auth/me'));
  }

  login(email: string, password: string) {
    return firstValueFrom(this.http.post<void>('/api/auth/login', { email, password, rememberMe: true }));
  }

  list() {
    return firstValueFrom(this.http.get<ShoppingList>('/api/shopping-list'));
  }

  /** Bought items, most recently bought first. */
  bought(skip: number, take: number) {
    return firstValueFrom(this.http.get<BoughtPage>('/api/shopping-list/bought', { params: { skip, take } }));
  }

  addItems(items: NewItem[]) {
    return firstValueFrom(this.http.post<{ items: ListItem[] }>('/api/shopping-list/items', { items }));
  }

  updateItem(id: number, update: ItemUpdate) {
    return firstValueFrom(this.http.patch<ListItem>(`/api/shopping-list/items/${id}`, update));
  }

  setBought(id: number, bought: boolean, storeId?: number) {
    return firstValueFrom(this.http.post<boolean>(`/api/shopping-list/items/${id}/bought`, { bought, storeId }));
  }

  /** The offers valid today that fit the item, cheapest per kilo or litre first. */
  itemOffers(id: number) {
    return firstValueFrom(this.http.get<ItemOffers>(`/api/shopping-list/items/${id}/offers`));
  }

  /**
   * An offer id, "intet tilbud" (noOffer) or neither: back to the app's choice. rememberBrand: the offer's brand
   * becomes the item's variant, also the next time it is added.
   */
  chooseItemOffer(id: number, offerId: number | null, noOffer = false, rememberBrand = false) {
    return firstValueFrom(this.http.put<ItemOffers>(`/api/shopping-list/items/${id}/offer`, { offerId, noOffer, rememberBrand }));
  }

  deleteItem(id: number) {
    return firstValueFrom(this.http.delete<void>(`/api/shopping-list/items/${id}`));
  }

  clearBought() {
    return firstValueFrom(this.http.post<{ deleted: number }>('/api/shopping-list/clear-bought', {}));
  }

  suggestions(q: string) {
    return firstValueFrom(this.http.get<Suggestion[]>('/api/shopping-list/suggestions', { params: { q, limit: 6 } }));
  }

  /** The trip in progress, or null (204). */
  activeTrip() {
    return firstValueFrom(this.http.get<Trip | null>('/api/trips/active'));
  }

  /** Finishes the trip in progress, if any, and makes a new one. No stores = the planner chooses. */
  createTrip(storeIds?: number[]) {
    return firstValueFrom(this.http.post<Trip>('/api/trips', { storeIds: storeIds ?? null }));
  }

  setTripStores(tripId: number, storeIds: number[]) {
    return firstValueFrom(this.http.put<Trip>(`/api/trips/${tripId}/stores`, { storeIds }));
  }

  moveTripItem(tripId: number, tripItemId: number, storeId: number) {
    return firstValueFrom(this.http.post<Trip>(`/api/trips/${tripId}/items/${tripItemId}/store`, { storeId }));
  }

  addNewItemsToTrip(tripId: number) {
    return firstValueFrom(this.http.post<Trip>(`/api/trips/${tripId}/new-items`, {}));
  }

  finishTrip(tripId: number) {
    return firstValueFrom(this.http.post<{ remaining: number }>(`/api/trips/${tripId}/finish`, {}));
  }

  /** Finished trips, newest first. */
  trips(skip: number, take: number) {
    return firstValueFrom(this.http.get<TripPage>('/api/trips', { params: { skip, take } }));
  }

  tripById(tripId: number) {
    return firstValueFrom(this.http.get<Trip>(`/api/trips/${tripId}`));
  }

  tripToList(tripId: number, tripItemIds: number[]) {
    return firstValueFrom(this.http.post<{ count: number }>(`/api/trips/${tripId}/to-list`, { tripItemIds }));
  }

  stapleSuggestions() {
    return firstValueFrom(this.http.get<StapleSuggestion[]>('/api/staples/suggestions'));
  }

  snoozeStaple(name: string) {
    return firstValueFrom(this.http.post<string>('/api/staples/snooze', { name }));
  }

  pin(name: string, defaultQuantity: string | null) {
    return firstValueFrom(this.http.put<void>('/api/staples/pinned', { name, defaultQuantity }));
  }

  unpin(name: string) {
    return firstValueFrom(this.http.delete<void>('/api/staples/pinned', { params: { name } }));
  }

  mealPlan(week: string) {
    return firstValueFrom(this.http.get<MealPlan>(`/api/meal-plans/${week}`));
  }

  /** Sets dishes for days; a day with recipeId null is cleared. */
  saveMealPlan(week: string, days: { date: string; recipeId: number | null }[]) {
    return firstValueFrom(this.http.put<MealPlan>(`/api/meal-plans/${week}`, { days }));
  }

  suggestWeek(week: string) {
    return firstValueFrom(this.http.get<WeekProposal>(`/api/meal-plans/${week}/suggestion`));
  }

  recipes() {
    return firstValueFrom(this.http.get<RecipeCard[]>('/api/recipes'));
  }

  recipe(id: number) {
    return firstValueFrom(this.http.get<Recipe>(`/api/recipes/${id}`));
  }

  deleteRecipe(id: number) {
    return firstValueFrom(this.http.delete<void>(`/api/recipes/${id}`));
  }

  /** The checklist for a week's dishes not on the list yet, or for one dish. */
  basketChecklist(source: BasketSource) {
    return firstValueFrom(this.http.get<BasketChecklist>(`${basketUrl(source)}/checklist`));
  }

  addToBasket(source: BasketSource, lines: BasketChoice[]) {
    return firstValueFrom(this.http.post<BasketAdded>(`${basketUrl(source)}/to-shopping-list`, { force: false, lines }));
  }

  mealSettings() {
    return firstValueFrom(this.http.get<MealSettings>('/api/meal-settings'));
  }

  saveMealSettings(settings: Partial<Pick<MealSettings, 'template' | 'repeatAfterDays' | 'breadDay'>>) {
    return firstValueFrom(this.http.put<MealSettings>('/api/meal-settings', settings));
  }

  pantry() {
    return firstValueFrom(this.http.get<string[]>('/api/pantry'));
  }

  addPantry(name: string) {
    return firstValueFrom(this.http.put<string[]>('/api/pantry', { name }));
  }

  removePantry(name: string) {
    return firstValueFrom(this.http.delete<string[]>('/api/pantry', { params: { name } }));
  }

  searchOffers(text: string, store: string | null, period: Period, limit = 60) {
    let params = new HttpParams().set('period', period).set('limit', limit);
    if (text.trim()) params = params.set('text', text.trim());
    if (store) params = params.set('store', store);
    return firstValueFrom(this.http.get<OfferSearch>('/api/offers', { params }));
  }
}
