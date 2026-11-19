import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { Api } from '../../core/api';
import { formatPrice, formatRounded, validUntil } from '../../core/format';
import { Recipe, RecipeCard } from '../../core/models';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';
import { addDays, ago, dateLabel, isoWeek, shortDay } from './meal-format';

/**
 * One dish from the collection: what is on offer for it now, ingredients and method, and the three things to do with
 * it: put it in the basket, put it on a day of the shown week, or delete it.
 */
@Component({
  selector: 'app-recipe-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="card()?.name ?? ''" [open]="!!card()" (closed)="closed.emit()">
      @if (card(); as c) {
        <p class="facts">
          @if (c.isSide) { <span class="side">{{ 'meals.side' | t }}</span> }
          @if (!c.isBreadDay) {
            <span>{{ 'meals.minutes' | t: { count: c.totalMinutes } }}</span>
            @if (c.isChildFriendly) { <span>{{ 'meals.childFriendly' | t }}</span> }
            <span>{{ c.lastEaten ? ('meals.lastEaten' | t: { when: ago(c.lastEaten) }) : ('meals.never' | t) }}</span>
          }
          @if (c.plannedOn) { <span class="planned">{{ 'meals.planned' | t: { day: shortDay(c.plannedOn) + ' ' + dateLabel(c.plannedOn) } }}</span> }
        </p>

        <div class="actions">
          <button class="button" type="button" (click)="basket.emit(c.id)">{{ 'meals.toBasket' | t }}</button>
          @if (!c.isSide) {
            <button class="button quiet" type="button" [attr.aria-expanded]="choosingDay()" (click)="choosingDay.set(!choosingDay())">{{ 'meals.putOnDay' | t }}</button>
          }
        </div>
        @if (choosingDay()) {
          <p class="hint">{{ 'meals.putOnDayHint' | t: { number: weekNumber() } }}</p>
          <div class="days">
            @for (day of weekDays(); track day) {
              <button type="button" (click)="putOnDay.emit({ date: day, recipeId: c.id })">
                {{ shortDay(day) }}<span>{{ dateLabel(day) }}</span>
              </button>
            }
          </div>
        }

        @if (c.offers.length) {
          <h3>{{ 'meals.offersTitle' | t }}@if (c.saving > 0) { · {{ 'meals.saving' | t: { amount: rounded(c.saving) } }} }</h3>
          <ul class="offers">
            @for (offer of c.offers; track offer.offerId + offer.text) {
              <li>
                <span class="what">{{ offer.text }} <span class="heading">{{ offer.heading }}</span></span>
                <span class="where">{{ offer.store }} · <strong>{{ price(offer.price) }}</strong>
                  @if (offer.appLabel) { ({{ offer.appLabel }}) } · {{ until(offer.lastValidDay) }}</span>
              </li>
            }
          </ul>
        }

        @if (recipe(); as r) {
          <h3>{{ 'meals.ingredients' | t }}</h3>
          <ul class="ingredients">
            @for (ingredient of r.ingredients; track $index) {
              <li [class.main]="ingredient.isMain">
                @if (ingredient.quantity) { <span class="quantity">{{ ingredient.quantity }}</span> }
                {{ ingredient.text }}
              </li>
            }
          </ul>
          @if (r.method) {
            <h3>{{ 'meals.method' | t }}</h3>
            <p class="method">{{ r.method }}</p>
          }
        }

        @if (!c.isBreadDay) {
          <div class="delete">
            <button class="button danger" type="button" (click)="remove(c)">{{ 'meals.delete' | t }}</button>
          </div>
        }
        <p class="hint" role="status">{{ status() }}</p>
      }
    </app-sheet>
  `,
  styles: `
    .facts { display: flex; flex-wrap: wrap; gap: 0 10px; margin: -6px 0 10px; color: var(--ink-soft); font-size: var(--step--1); }
    .planned { color: var(--accent-text); font-weight: 600; }
    .side { font-weight: 700; }
    .actions { display: flex; flex-wrap: wrap; gap: 8px; }
    .hint { margin: 8px 0 4px; color: var(--ink-soft); font-size: var(--step--1); }
    .days { display: grid; grid-template-columns: repeat(7, 1fr); gap: 4px; }
    .days button {
      display: grid; justify-items: center; min-height: 44px; padding: 4px 0; border: 1px solid var(--line);
      border-radius: var(--radius-s); background: var(--surface); font-weight: 700; font-size: var(--step--1);
    }
    .days span { font-weight: 400; color: var(--ink-soft); font-size: 0.6875rem; }
    h3 { margin: 16px 0 4px; font-size: var(--step--1); font-weight: 800; color: var(--ink-soft); }
    ul { list-style: none; margin: 0; padding: 0; }
    .offers li { display: grid; padding: 3px 0; }
    .heading, .where { color: var(--ink-soft); font-size: var(--step--1); }
    .what { font-weight: 600; }
    .heading { font-weight: 400; }
    .ingredients li { padding: 1px 0; }
    .ingredients .main { font-weight: 600; }
    .quantity { display: inline-block; min-width: 56px; color: var(--ink-soft); font-variant-numeric: tabular-nums; font-weight: 400; }
    .method { margin: 0; white-space: pre-line; }
    .delete { display: flex; justify-content: flex-end; margin-top: 16px; }
  `,
})
export class RecipeSheet {
  private readonly api = inject(Api);

  readonly card = input<RecipeCard | null>(null);
  /** Monday of the week shown on the plan, for "sæt på dag". */
  readonly weekStart = input.required<string>();
  readonly basket = output<number>();
  readonly putOnDay = output<{ date: string; recipeId: number }>();
  readonly deleted = output<number>();
  readonly closed = output<void>();

  protected readonly recipe = signal<Recipe | null>(null);
  protected readonly choosingDay = signal(false);
  protected readonly status = signal('');
  protected readonly ago = ago;
  protected readonly shortDay = shortDay;
  protected readonly dateLabel = dateLabel;

  protected readonly weekDays = computed(() => Array.from({ length: 7 }, (_, i) => addDays(this.weekStart(), i)));
  protected readonly weekNumber = computed(() => isoWeek(this.weekStart()));

  constructor() {
    effect(() => {
      const card = this.card();
      this.choosingDay.set(false);
      this.status.set('');
      this.recipe.set(null);
      if (card) void this.load(card.id);
    });
  }

  protected price(amount: number): string {
    return formatPrice(amount);
  }

  protected rounded(amount: number): string {
    return formatRounded(amount);
  }

  protected until(day: string): string {
    return validUntil(day);
  }

  protected async remove(card: RecipeCard): Promise<void> {
    if (!confirm(translate('meals.deleteConfirm', { name: card.name }))) return;
    try {
      await this.api.deleteRecipe(card.id);
      this.deleted.emit(card.id);
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  private async load(id: number): Promise<void> {
    try {
      this.recipe.set(await this.api.recipe(id));
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }
}
