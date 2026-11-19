import { Component, computed, input, output } from '@angular/core';
import { formatRounded } from '../../core/format';
import { RecipeCard } from '../../core/models';
import { TranslatePipe } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';
import { ago, dateLabel, dayName } from './meal-format';

/** Choose the dish for one day of the week, from the recipe collection (not tilbehør), best saving first; or no dish. */
@Component({
  selector: 'app-day-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="heading()" [open]="!!day()" (closed)="closed.emit()">
      <p class="hint">{{ 'meals.pickHint' | t }}</p>
      <ul>
        @for (recipe of sorted(); track recipe.id) {
          <li>
            <button type="button" [class.current]="recipe.id === currentId()" (click)="picked.emit(recipe.id)">
              <span class="name">{{ recipe.name }}</span>
              <span class="facts">
                @if (recipe.saving > 0) { <span class="saving">{{ 'meals.saving' | t: { amount: rounded(recipe.saving) } }}</span> }
                @if (!recipe.isBreadDay) {
                  <span>{{ recipe.lastEaten ? ('meals.lastEaten' | t: { when: ago(recipe.lastEaten) }) : ('meals.never' | t) }}</span>
                }
              </span>
            </button>
          </li>
        }
        <li>
          <button type="button" class="none" [class.current]="currentId() === null" (click)="picked.emit(null)">{{ 'meals.pickNone' | t }}</button>
        </li>
      </ul>
    </app-sheet>
  `,
  styles: `
    .hint { margin: 0 0 6px; color: var(--ink-soft); font-size: var(--step--1); }
    ul { list-style: none; margin: 0 -4px; padding: 0; max-height: 64dvh; overflow-y: auto; }
    button {
      display: grid; gap: 1px; width: 100%; min-height: var(--tap); padding: 6px 4px;
      border: 0; border-top: 1px solid var(--line); background: none; text-align: left;
    }
    li:first-child button { border-top: 0; }
    .current { box-shadow: inset 4px 0 0 var(--accent); padding-left: 10px; }
    .name { font-weight: 600; }
    .facts { display: flex; flex-wrap: wrap; gap: 0 8px; font-size: var(--step--1); color: var(--ink-soft); }
    .saving { padding: 0 5px; border-radius: 999px; background: var(--tag); color: var(--tag-ink); font-weight: 700; }
    .none { color: var(--ink-soft); }
  `,
})
export class DaySheet {
  /** The day being chosen for; the sheet is open while set. */
  readonly day = input<string | null>(null);
  readonly recipes = input<RecipeCard[]>([]);
  readonly currentId = input<number | null>(null);
  readonly picked = output<number | null>();
  readonly closed = output<void>();

  protected readonly ago = ago;
  protected readonly heading = computed(() => {
    const day = this.day();
    return day ? `${dayName(day)} ${dateLabel(day)}` : '';
  });
  protected readonly sorted = computed(() =>
    this.recipes().filter(r => !r.isSide).sort((a, b) => Number(b.isBreadDay) - Number(a.isBreadDay) || b.saving - a.saving || a.name.localeCompare(b.name, 'da')));

  protected rounded(amount: number): string {
    return formatRounded(amount);
  }
}
