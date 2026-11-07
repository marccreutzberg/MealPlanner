import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { Api } from '../../core/api';
import { formatRounded } from '../../core/format';
import { MealPlan, RecipeCard, WeekProposal, WeekSlot } from '../../core/models';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';
import { ago, isoWeek, shortDay } from './meal-format';

/**
 * "Foreslå ugen": the week's two dishes from the family's own recipes (best saving, not had recently) on the days of
 * their usual week, plus the rye bread day. Each dish can be swapped for the next best before it goes on the plan.
 */
@Component({
  selector: 'app-suggest-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="'meals.suggestTitle' | t: { number: weekNumber() }" [open]="!!week()" (closed)="closed.emit()">
      @if (proposal(); as p) {
        @if (slots().length) {
          <ul>
            @for (slot of slots(); track slot.slot) {
              <li>
                <span class="slot">{{ ('meals.slot.' + slot.slot) | t }}<span class="days">{{ slot.days }}</span></span>
                @if (slot.recipe; as recipe) {
                  <span class="dish">
                    <strong>{{ recipe.name }}</strong>
                    @if (!recipe.isBreadDay) {
                      <span class="facts">
                        @if (recipe.saving > 0) { <span class="saving">{{ 'meals.saving' | t: { amount: rounded(recipe.saving) } }}</span> }
                        <span>{{ recipe.lastEaten ? ('meals.lastEaten' | t: { when: ago(recipe.lastEaten) }) : ('meals.never' | t) }}</span>
                      </span>
                    }
                  </span>
                  @if (slot.slot !== 'BreadDay' && canSwap(slot.slot)) {
                    <button type="button" class="swap" (click)="swap(slot.slot)"
                            [attr.aria-label]="'meals.swapNamed' | t: { name: recipe.name }">{{ 'meals.swap' | t }}</button>
                  }
                } @else {
                  <span class="none">{{ 'meals.pickNone' | t }}</span>
                }
              </li>
            }
          </ul>
          @if (p.repeatRuleRelaxed) { <p class="hint">{{ 'meals.relaxed' | t }}</p> }
          <p class="hint">{{ 'meals.replaceWarning' | t }}</p>
        }
        @if (!dish1() && !dish2()) { <p class="hint">{{ 'meals.noSuggestion' | t }}</p> }
      }
      <p class="hint" role="status">{{ status() }}</p>
      <div class="actions">
        <button class="button" type="button" [disabled]="busy() || (!dish1() && !dish2())" (click)="use()">{{ 'meals.useSuggestion' | t }}</button>
      </div>
    </app-sheet>
  `,
  styles: `
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 10px; padding: 8px 0; border-top: 1px solid var(--line); }
    li:first-child { border-top: 0; }
    .slot { flex: none; width: 76px; display: grid; font-weight: 800; font-size: var(--step--1); }
    .days { font-weight: 400; color: var(--ink-soft); }
    .dish { flex: 1; min-width: 0; display: grid; gap: 1px; }
    .facts { display: flex; flex-wrap: wrap; gap: 0 8px; font-size: var(--step--1); color: var(--ink-soft); }
    .saving { padding: 0 5px; border-radius: 999px; background: var(--tag); color: var(--tag-ink); font-weight: 700; }
    .none { flex: 1; color: var(--ink-soft); }
    .swap {
      flex: none; min-height: 32px; padding: 0 12px; border: 1px solid var(--line); border-radius: 999px;
      background: none; color: var(--primary); font-weight: 600;
    }
    .hint { margin: 8px 0 0; color: var(--ink-soft); font-size: var(--step--1); }
    .actions { display: flex; justify-content: flex-end; padding-top: 12px; }
  `,
})
export class SuggestSheet {
  private readonly api = inject(Api);

  /** Any day in the week; the sheet is open while set. */
  readonly week = input<string | null>(null);
  readonly closed = output<void>();
  readonly saved = output<MealPlan>();

  protected readonly proposal = signal<WeekProposal | null>(null);
  protected readonly dish1 = signal<RecipeCard | null>(null);
  protected readonly dish2 = signal<RecipeCard | null>(null);
  protected readonly busy = signal(false);
  protected readonly status = signal('');
  protected readonly ago = ago;

  protected readonly weekNumber = computed(() => isoWeek(this.proposal()?.weekStart ?? this.week() ?? '2026-01-01'));

  /** Every dish that can fill a slot, best first. */
  private readonly pool = computed(() => {
    const p = this.proposal();
    return p ? [p.dish1, p.dish2, ...p.alternatives].filter((r): r is RecipeCard => !!r) : [];
  });

  /** The template's slots in the order Ret 1, Ret 2, Rugbrød, with their days ("tirs. og tors."). */
  protected readonly slots = computed(() => {
    const p = this.proposal();
    if (!p) return [];
    const order: WeekSlot[] = ['Dish1', 'Dish2', 'BreadDay'];
    return order
      .map(slot => ({ slot, days: p.days.filter(d => d.slot === slot).map(d => shortDay(d.date)) }))
      .filter(s => s.days.length)
      .map(s => ({ slot: s.slot, days: s.days.join(' og '), recipe: this.recipeFor(s.slot) }));
  });

  constructor() {
    effect(() => {
      const week = this.week();
      if (week) void this.load(week);
    });
  }

  protected rounded(amount: number): string {
    return formatRounded(amount);
  }

  protected canSwap(slot: WeekSlot): boolean {
    return this.pool().length > (slot === 'Dish1' ? (this.dish2() ? 2 : 1) : (this.dish1() ? 2 : 1));
  }

  /** The next dish in the pool after the current one, skipping the other slot's dish. */
  protected swap(slot: WeekSlot): void {
    const target = slot === 'Dish1' ? this.dish1 : this.dish2;
    const other = slot === 'Dish1' ? this.dish2() : this.dish1();
    const pool = this.pool().filter(r => r.id !== other?.id);
    if (!pool.length) return;
    const at = pool.findIndex(r => r.id === target()?.id);
    target.set(pool[(at + 1) % pool.length]);
  }

  protected async use(): Promise<void> {
    const p = this.proposal();
    if (!p) return;
    this.busy.set(true);
    try {
      const days = p.days.filter(d => d.slot !== 'None').map(d => ({ date: d.date, recipeId: this.recipeFor(d.slot)?.id ?? null }));
      this.saved.emit(await this.api.saveMealPlan(p.weekStart, days));
    } catch {
      this.status.set(translate('errors.generic'));
    } finally {
      this.busy.set(false);
    }
  }

  private recipeFor(slot: WeekSlot): RecipeCard | null {
    if (slot === 'Dish1') return this.dish1();
    if (slot === 'Dish2') return this.dish2();
    if (slot === 'BreadDay') return this.proposal()?.breadDay ?? null;
    return null;
  }

  private async load(week: string): Promise<void> {
    this.status.set('');
    this.proposal.set(null);
    try {
      const p = await this.api.suggestWeek(week);
      this.proposal.set(p);
      this.dish1.set(p.dish1);
      this.dish2.set(p.dish2);
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }
}
