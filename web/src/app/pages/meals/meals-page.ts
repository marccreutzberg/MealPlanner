import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Api, BasketSource } from '../../core/api';
import { formatRounded } from '../../core/format';
import { ListStore } from '../../core/list-store';
import { BasketAdded, MealPlan, RecipeCard } from '../../core/models';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { ChecklistSheet } from './checklist-sheet';
import { DaySheet } from './day-sheet';
import { addDays, ago, dateLabel, dayName, isoWeek, parseDay, shortDay, slotCodes, toIso } from './meal-format';
import { RecipeSheet } from './recipe-sheet';
import { SettingsSheet } from './settings-sheet';
import { SuggestSheet } from './suggest-sheet';

type Tab = 'week' | 'recipes';
type Sort = 'saving' | 'rested' | 'name';

const dayMonth = new Intl.DateTimeFormat('da-DK', { day: 'numeric', month: 'short' });

/**
 * Madplan: the week (two dishes on their usual days plus the rye bread day, suggested from the family's own recipes or
 * chosen per day) and the recipe collection (when each dish was last eaten and what it saves now). Dishes go in the
 * basket through a checklist, so basics they always have stay off the list.
 */
@Component({
  selector: 'app-meals-page',
  imports: [TranslatePipe, ChecklistSheet, DaySheet, RecipeSheet, SettingsSheet, SuggestSheet],
  host: { class: 'page' },
  template: `
    <header class="app-bar">
      <div class="title">
        <h1>{{ 'meals.title' | t }}</h1>
        <button type="button" class="settings" (click)="settingsOpen.set(true)">{{ 'meals.settings' | t }}</button>
      </div>
      <div class="chips" role="tablist">
        <button type="button" role="tab" [attr.aria-selected]="tab() === 'week'" (click)="tab.set('week')">{{ 'meals.tabWeek' | t }}</button>
        <button type="button" role="tab" [attr.aria-selected]="tab() === 'recipes'" (click)="tab.set('recipes')">{{ 'meals.tabRecipes' | t }}</button>
      </div>
      @if (tab() === 'week') {
        <div class="week">
          <button type="button" (click)="move(-7)" [attr.aria-label]="'meals.previous' | t">‹</button>
          <span>
            <strong>{{ 'meals.week' | t: { number: weekNumber() } }}</strong>
            <span class="range">{{ range() }}</span>
          </span>
          <button type="button" (click)="move(7)" [attr.aria-label]="'meals.next' | t">›</button>
        </div>
      } @else {
        <input class="search" type="search" [placeholder]="'meals.search' | t" [attr.aria-label]="'meals.search' | t"
               [value]="query()" (input)="query.set($any($event.target).value)" />
        <div class="chips">
          <button type="button" [attr.aria-pressed]="sort() === 'saving'" (click)="sort.set('saving')">{{ 'meals.sortSaving' | t }}</button>
          <button type="button" [attr.aria-pressed]="sort() === 'rested'" (click)="sort.set('rested')">{{ 'meals.sortRested' | t }}</button>
          <button type="button" [attr.aria-pressed]="sort() === 'name'" (click)="sort.set('name')">{{ 'meals.sortName' | t }}</button>
          <button type="button" [attr.aria-pressed]="childOnly()" (click)="childOnly.set(!childOnly())">{{ 'meals.childOnly' | t }}</button>
          <button type="button" [attr.aria-pressed]="quickOnly()" (click)="quickOnly.set(!quickOnly())">{{ 'meals.quickOnly' | t }}</button>
        </div>
      }
    </header>

    <main>
      @if (tab() === 'week') {
        @if (plan(); as p) {
          <ol class="days">
            @for (day of p.days; track day.date; let i = $index) {
              <li [class.today]="day.date === today">
                <span class="day">{{ dayName(day.date) }}
                  <span class="date">{{ dateLabel(day.date) }}</span>
                  @if (slotLabel(p, i); as slot) { <span class="slot">{{ slot }}</span> }
                </span>
                @if (day.recipe; as recipe) {
                  <button type="button" class="dish" (click)="openRecipe(recipe.id)">
                    <span class="name">{{ recipe.name }}</span>
                    <span class="facts">
                      @if (!recipe.isBreadDay) { <span>{{ 'meals.minutes' | t: { count: recipe.totalMinutes } }}</span> }
                      @if (savingOf(recipe.id); as saving) { <span class="saving">{{ 'meals.saving' | t: { amount: saving } }}</span> }
                      @if (day.onShoppingList) { <span class="on-list">{{ 'meals.onList' | t }}</span> }
                    </span>
                  </button>
                } @else {
                  <span class="none">{{ 'meals.noDish' | t }}</span>
                }
                <button type="button" class="change" (click)="dayToPick.set(day.date)"
                        [attr.aria-label]="dayName(day.date)">{{ day.recipe ? '✎' : '+' }}</button>
              </li>
            }
          </ol>
          @if (!hasDishes()) { <p class="note">{{ 'meals.empty' | t }}</p> }
          <div class="actions">
            <button class="button quiet" type="button" (click)="suggestFor.set(p.weekStart)">{{ 'meals.suggest' | t }}</button>
            <button class="button" type="button" [disabled]="!hasDishes() || allOnList()" (click)="basket.set({ week: p.weekStart })">
              {{ 'meals.toBasket' | t }}
            </button>
          </div>
        }
      } @else {
        @if (shown().length) {
          <ul class="recipes">
            @for (card of shown(); track card.id) {
              <li>
                <button type="button" (click)="recipeCard.set(card)">
                  <span class="name">{{ card.name }}</span>
                  <span class="facts">
                    @if (card.saving > 0) { <span class="saving">{{ 'meals.saving' | t: { amount: rounded(card.saving) } }}</span> }
                    @if (card.isBreadDay) {
                      <span>{{ 'meals.breadDay' | t }}</span>
                    } @else {
                      @if (card.isSide) { <span class="side">{{ 'meals.side' | t }}</span> }
                      <span>{{ card.lastEaten ? ('meals.lastEaten' | t: { when: ago(card.lastEaten) }) : ('meals.never' | t) }}</span>
                      <span>{{ 'meals.minutes' | t: { count: card.totalMinutes } }}</span>
                    }
                    @if (card.plannedOn) { <span class="on-list">{{ 'meals.planned' | t: { day: shortDay(card.plannedOn) } }}</span> }
                  </span>
                  @if (card.offers.length) {
                    <span class="offers">{{ offerLine(card) }}</span>
                  }
                </button>
              </li>
            }
          </ul>
        } @else if (recipes()) {
          <p class="note">{{ (recipes()!.length ? 'meals.noMatch' : 'meals.emptyRecipes') | t }}</p>
        }
      }
      <p class="note" role="status">{{ status() }}</p>
    </main>

    <app-day-sheet [day]="dayToPick()" [recipes]="recipes() ?? []" [currentId]="currentRecipeOn(dayToPick())"
                   (picked)="setDay($event)" (closed)="dayToPick.set(null)" />
    <app-suggest-sheet [week]="suggestFor()" (saved)="planSaved($event)" (closed)="suggestFor.set(null)" />
    <app-checklist-sheet [source]="basket()" (done)="added($event)" (closed)="basket.set(null)" />
    <app-recipe-sheet [card]="recipeCard()" [weekStart]="plan()?.weekStart ?? week()" (basket)="basketFromRecipe($event)"
                      (putOnDay)="putOnDay($event)" (deleted)="recipeDeleted()" (closed)="recipeCard.set(null)" />
    <app-settings-sheet [open]="settingsOpen()" (saved)="templateSaved($event)" (closed)="settingsOpen.set(false)" />
  `,
  styleUrl: './meals-page.scss',
})
export class MealsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly list = inject(ListStore);

  protected readonly today = toIso(new Date());
  protected readonly tab = signal<Tab>('week');
  protected readonly week = signal(this.today);
  protected readonly plan = signal<MealPlan | null>(null);
  protected readonly recipes = signal<RecipeCard[] | null>(null);
  protected readonly status = signal('');

  protected readonly dayToPick = signal<string | null>(null);
  protected readonly suggestFor = signal<string | null>(null);
  protected readonly basket = signal<BasketSource | null>(null);
  protected readonly recipeCard = signal<RecipeCard | null>(null);
  protected readonly settingsOpen = signal(false);

  protected readonly query = signal('');
  protected readonly sort = signal<Sort>('saving');
  protected readonly childOnly = signal(false);
  protected readonly quickOnly = signal(false);

  protected readonly dayName = dayName;
  protected readonly dateLabel = dateLabel;
  protected readonly shortDay = shortDay;
  protected readonly ago = ago;

  protected readonly hasDishes = computed(() => this.plan()?.days.some(d => d.recipe) ?? false);
  protected readonly allOnList = computed(() => this.plan()?.days.filter(d => d.recipe).every(d => d.onShoppingList) ?? true);
  protected readonly weekNumber = computed(() => isoWeek(this.plan()?.weekStart ?? this.week()));
  protected readonly range = computed(() => {
    const p = this.plan();
    return p ? `${dayMonth.format(parseDay(p.weekStart))} – ${dayMonth.format(parseDay(p.weekEnd))}` : '';
  });

  /** The collection after search, filters and sort. */
  protected readonly shown = computed(() => {
    const query = this.query().trim().toLowerCase();
    const rested = (c: RecipeCard) => c.lastEaten ?? '0000-00-00';
    return (this.recipes() ?? [])
      .filter(c => !query || c.name.toLowerCase().includes(query) || c.mainIngredients.some(m => m.toLowerCase().includes(query)))
      .filter(c => !this.childOnly() || c.isChildFriendly)
      .filter(c => !this.quickOnly() || c.totalMinutes <= 30)
      .sort((a, b) => {
        if (this.sort() === 'saving') return b.saving - a.saving || rested(a).localeCompare(rested(b));
        if (this.sort() === 'rested') {
          const last = (c: RecipeCard) => Number(c.isBreadDay || c.isSide);
          return last(a) - last(b) || rested(a).localeCompare(rested(b));
        }
        return a.name.localeCompare(b.name, 'da');
      });
  });

  ngOnInit(): void {
    void this.load();
    void this.loadRecipes();
  }

  protected slotLabel(plan: MealPlan, index: number): string {
    const code = plan.template[index] as keyof typeof slotCodes | undefined;
    return code && code !== '-' ? translate(`meals.slot.${slotCodes[code]}`) : '';
  }

  /** "Spar ca. 24 kr." on the week's dishes, from the collection. */
  protected savingOf(recipeId: number): string | null {
    const saving = this.recipes()?.find(c => c.id === recipeId)?.saving ?? 0;
    return saving > 0 ? formatRounded(saving) : null;
  }

  protected rounded(amount: number): string {
    return formatRounded(amount);
  }

  /** "hakket oksekød (Lidl), revet ost (Kvickly) …": the dish's offers in one line. */
  protected offerLine(card: RecipeCard): string {
    return card.offers.slice(0, 3).map(o => `${o.text} (${o.store})`).join(', ') + (card.offers.length > 3 ? ' …' : '');
  }

  protected currentRecipeOn(day: string | null): number | null {
    return this.plan()?.days.find(d => d.date === day)?.recipe?.id ?? null;
  }

  protected openRecipe(id: number): void {
    const card = this.recipes()?.find(c => c.id === id);
    if (card) this.recipeCard.set(card);
  }

  protected move(days: number): void {
    this.week.set(addDays(this.plan()?.weekStart ?? this.week(), days));
    this.status.set('');
    void this.load();
  }

  protected async setDay(recipeId: number | null): Promise<void> {
    const day = this.dayToPick();
    this.dayToPick.set(null);
    if (day) await this.save(day, [{ date: day, recipeId }]);
  }

  protected async putOnDay(choice: { date: string; recipeId: number }): Promise<void> {
    this.recipeCard.set(null);
    this.tab.set('week');
    await this.save(choice.date, [choice]);
  }

  protected planSaved(plan: MealPlan): void {
    this.suggestFor.set(null);
    this.plan.set(plan);
    void this.loadRecipes();
  }

  protected basketFromRecipe(recipeId: number): void {
    this.recipeCard.set(null);
    this.basket.set({ recipeId });
  }

  protected added(result: BasketAdded): void {
    this.basket.set(null);
    this.status.set(translate('meals.added', { count: result.items.length }));
    void this.list.reload();
    void this.load();
    void this.loadRecipes();
  }

  protected recipeDeleted(): void {
    this.recipeCard.set(null);
    void this.load();
    void this.loadRecipes();
  }

  protected templateSaved(template: string): void {
    const plan = this.plan();
    if (plan) this.plan.set({ ...plan, template });
    void this.loadRecipes();
  }

  private async save(day: string, days: { date: string; recipeId: number | null }[]): Promise<void> {
    try {
      this.week.set(day);
      this.plan.set(await this.api.saveMealPlan(day, days));
      void this.loadRecipes();
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  private async load(): Promise<void> {
    try {
      this.plan.set(await this.api.mealPlan(this.week()));
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  private async loadRecipes(): Promise<void> {
    try {
      this.recipes.set(await this.api.recipes());
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }
}
