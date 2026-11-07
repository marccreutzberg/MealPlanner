import { Component, effect, inject, input, output, signal } from '@angular/core';
import { Api } from '../../core/api';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';
import { addDays, dayName, slotCodes } from './meal-format';

type Code = keyof typeof slotCodes;

// Any Monday: only the weekday names are used.
const monday = '2026-11-09';
const choices: Code[] = ['1', '2', 'B', '-'];

/**
 * The family's meal rhythm: their usual week (which days have dish 1, dish 2 and the rye bread day), how soon a dish may
 * come again, what the rye bread day buys, and the basics they always have.
 */
@Component({
  selector: 'app-settings-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="'meals.settingsTitle' | t" [open]="open()" (closed)="closed.emit()">
      <h3>{{ 'meals.templateTitle' | t }}</h3>
      <p class="hint">{{ 'meals.templateHint' | t }}</p>
      <div class="template">
        @for (code of template(); track $index; let day = $index) {
          <span class="day">{{ days[day] }}</span>
          <span class="choices" role="radiogroup" [attr.aria-label]="days[day]">
            @for (choice of choices; track choice) {
              <button type="button" role="radio" [attr.aria-checked]="code === choice" (click)="setDay(day, choice)">
                {{ label(choice) }}
              </button>
            }
          </span>
        }
      </div>

      <label class="field repeat">
        {{ 'meals.repeat' | t }}
        <input type="number" min="0" max="365" inputmode="numeric" [value]="repeatAfterDays()" (input)="setRepeat($event)" />
      </label>

      <h3>{{ 'meals.breadDayTitle' | t }}</h3>
      <label class="field">
        {{ 'meals.breadDayHint' | t }}
        <textarea rows="4" [value]="breadDay()" (input)="breadDay.set($any($event.target).value)"></textarea>
      </label>

      <div class="actions">
        <button class="button" type="button" [disabled]="busy()" (click)="save()">{{ 'meals.save' | t }}</button>
      </div>
      <p class="hint" role="status">{{ status() }}</p>

      <h3>{{ 'meals.pantryTitle' | t }}</h3>
      <p class="hint">{{ 'meals.pantryHint' | t }}</p>
      <ul class="pantry">
        @for (name of pantry(); track name) {
          <li>{{ name }}
            <button type="button" (click)="removePantry(name)" [attr.aria-label]="'meals.remove' | t: { name }">×</button>
          </li>
        }
      </ul>
      <form class="add" (submit)="addPantry($event)">
        <input type="text" name="pantry" [placeholder]="'meals.pantryPlaceholder' | t" [value]="newPantry()"
               (input)="newPantry.set($any($event.target).value)" [attr.aria-label]="'meals.pantryTitle' | t" />
        <button class="button quiet" type="submit" [disabled]="!newPantry().trim()">{{ 'meals.pantryAdd' | t }}</button>
      </form>
    </app-sheet>
  `,
  styles: `
    h3 { margin: 14px 0 2px; font-size: var(--step-0); font-weight: 800; }
    h3:first-of-type { margin-top: 0; }
    .hint { margin: 0 0 8px; color: var(--ink-soft); font-size: var(--step--1); }
    .template { display: grid; grid-template-columns: auto 1fr; gap: 4px 10px; align-items: center; }
    .day { font-weight: 600; font-size: var(--step--1); }
    .choices { display: grid; grid-template-columns: repeat(4, 1fr); gap: 3px; }
    .choices button {
      min-height: 30px; padding: 0 2px; border: 1px solid var(--line); border-radius: var(--radius-s);
      background: var(--surface); font-size: var(--step--1);
    }
    .choices button[aria-checked='true'] { background: var(--chip-on); color: var(--chip-on-ink); border-color: var(--chip-on); font-weight: 700; }
    .repeat { margin-top: 12px; }
    .repeat input { max-width: 120px; }
    textarea {
      width: 100%; padding: 8px 12px; border: 1px solid var(--line); border-radius: var(--radius-s);
      background: var(--surface); color: var(--ink); font: inherit; font-size: 1rem;
    }
    .actions { display: flex; justify-content: flex-end; }
    .pantry { list-style: none; display: flex; flex-wrap: wrap; gap: 5px; margin: 0 0 8px; padding: 0; }
    .pantry li {
      display: inline-flex; align-items: center; gap: 2px; padding-left: 10px; border: 1px solid var(--line);
      border-radius: 999px; font-size: var(--step--1);
    }
    .pantry button { width: 28px; height: 28px; border: 0; background: none; color: var(--ink-soft); font-size: 1rem; }
    .add { display: flex; gap: 6px; }
    .add input {
      flex: 1; min-width: 0; min-height: var(--tap); padding: 8px 12px; border: 1px solid var(--line);
      border-radius: var(--radius-s); background: var(--surface); font-size: 1rem;
    }
  `,
})
export class SettingsSheet {
  private readonly api = inject(Api);

  readonly open = input(false);
  readonly closed = output<void>();
  /** The new week template, so the plan can show it at once. */
  readonly saved = output<string>();

  protected readonly days = Array.from({ length: 7 }, (_, i) => dayName(addDays(monday, i)));
  protected readonly choices = choices;
  protected readonly template = signal<Code[]>([]);
  protected readonly repeatAfterDays = signal(21);
  protected readonly breadDay = signal('');
  protected readonly pantry = signal<string[]>([]);
  protected readonly newPantry = signal('');
  private breadQuantities = new Map<string, string | null>();
  protected readonly busy = signal(false);
  protected readonly status = signal('');

  constructor() {
    effect(() => {
      if (this.open()) void this.load();
    });
  }

  protected label(code: Code): string {
    return code === '-' ? '–' : translate(`meals.slot.${slotCodes[code]}`);
  }

  protected setDay(index: number, code: Code): void {
    this.template.update(t => t.map((c, i) => (i === index ? code : c)));
  }

  protected setRepeat(event: Event): void {
    const value = Number((event.target as HTMLInputElement).value);
    if (Number.isInteger(value) && value >= 0 && value <= 365) this.repeatAfterDays.set(value);
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.status.set('');
    try {
      // Amounts are not shown here; a line kept as it was keeps its amount.
      const lines = this.breadDay().split('\n').map(l => l.trim()).filter(Boolean)
        .map(text => ({ text, quantity: this.breadQuantities.get(text.toLowerCase()) ?? null }));
      const settings = await this.api.saveMealSettings({
        template: this.template().join(''),
        repeatAfterDays: this.repeatAfterDays(),
        ...(lines.length ? { breadDay: lines } : {}),
      });
      this.status.set(translate('meals.saved'));
      this.saved.emit(settings.template);
    } catch {
      this.status.set(translate('errors.generic'));
    } finally {
      this.busy.set(false);
    }
  }

  protected async addPantry(event: Event): Promise<void> {
    event.preventDefault();
    const name = this.newPantry().trim();
    if (!name) return;
    try {
      this.pantry.set(await this.api.addPantry(name));
      this.newPantry.set('');
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  protected async removePantry(name: string): Promise<void> {
    try {
      this.pantry.set(await this.api.removePantry(name));
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  private async load(): Promise<void> {
    this.status.set('');
    try {
      const [settings, pantry] = await Promise.all([this.api.mealSettings(), this.api.pantry()]);
      this.template.set(settings.template.split('') as Code[]);
      this.repeatAfterDays.set(settings.repeatAfterDays);
      this.breadQuantities = new Map(settings.breadDay.map(l => [l.text.toLowerCase(), l.quantity]));
      this.breadDay.set(settings.breadDay.map(l => l.text).join('\n'));
      this.pantry.set(pantry);
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }
}
