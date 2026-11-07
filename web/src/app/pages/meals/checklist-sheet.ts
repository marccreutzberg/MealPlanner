import { HttpErrorResponse } from '@angular/common/http';
import { Component, effect, inject, input, output, signal } from '@angular/core';
import { Api, BasketSource } from '../../core/api';
import { BasketAdded, ChecklistLine } from '../../core/models';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';

interface Row extends ChecklistLine {
  amount: string;
}

/**
 * "Læg i kurv": every ingredient of the dishes once, with a tick box and the amount. Basics ("har vi altid") start
 * unticked; a line can be made a basic from here. Only the ticked lines go on the shopping list.
 */
@Component({
  selector: 'app-checklist-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="'meals.checklist.title' | t" [open]="!!source()" (closed)="closed.emit()">
      @if (recipes().length) { <p class="dishes">{{ recipes().join(' · ') }}</p> }
      <p class="hint">{{ 'meals.checklist.hint' | t }}</p>
      @if (rows().length) {
        <ul>
          @for (row of rows(); track row.key) {
            <li [class.off]="!row.checked">
              <label class="tick">
                <input type="checkbox" [checked]="row.checked" (change)="toggle(row)" />
                <span class="name">{{ row.name }}</span>
              </label>
              <input class="amount" type="text" [value]="row.amount" (input)="setAmount(row, $event)"
                     [attr.aria-label]="'meals.checklist.quantity' | t: { name: row.name }" />
              <span class="meta">
                @if (row.basic) { <span class="basic">{{ 'meals.checklist.basic' | t }}</span> }
                @if (row.onList) {
                  <span class="on-list">{{ row.onListQuantity ? ('meals.checklist.onListQuantity' | t: { quantity: row.onListQuantity }) : ('meals.checklist.onList' | t) }}</span>
                }
                @if (row.uses > 1) { <span>{{ 'meals.checklist.uses' | t: { count: row.uses } }}</span> }
                @if (row.recipes.length > 1) { <span>{{ row.recipes.join(', ') }}</span> }
                @if (!row.basic) {
                  <button type="button" class="make-basic" (click)="makeBasic(row)"
                          [attr.aria-label]="'meals.checklist.makeBasicNamed' | t: { name: row.name }">{{ 'meals.checklist.makeBasic' | t }}</button>
                }
              </span>
            </li>
          }
        </ul>
      } @else if (!loading()) {
        <p class="hint">{{ status() || ('meals.checklist.none' | t) }}</p>
      }
      <p class="status" role="status">{{ rows().length ? status() : '' }}</p>
      <div class="actions">
        <button class="button" type="button" [disabled]="busy() || checkedCount() === 0" (click)="add()">
          {{ 'meals.checklist.add' | t: { count: checkedCount() } }}
        </button>
      </div>
    </app-sheet>
  `,
  styles: `
    .dishes { margin: -6px 0 4px; font-weight: 600; }
    .hint, .status { margin: 0 0 8px; color: var(--ink-soft); font-size: var(--step--1); }
    ul { list-style: none; margin: 0 -4px; padding: 0; max-height: 58dvh; overflow-y: auto; }
    li {
      display: grid; grid-template-columns: 1fr 96px; gap: 2px 8px; align-items: center;
      padding: 6px 4px; border-top: 1px solid var(--line);
    }
    li:first-child { border-top: 0; }
    .tick { display: flex; align-items: center; gap: 10px; min-height: 32px; }
    .tick input { width: 20px; height: 20px; accent-color: var(--primary); flex: none; }
    .name { overflow-wrap: anywhere; }
    .off .name { color: var(--ink-soft); }
    .amount {
      width: 100%; min-height: 32px; padding: 4px 8px; border: 1px solid var(--line); border-radius: var(--radius-s);
      background: var(--surface); font-size: 1rem; text-align: right;
    }
    .meta {
      grid-column: 1 / -1; display: flex; flex-wrap: wrap; align-items: center; gap: 2px 8px; padding-left: 30px;
      font-size: var(--step--1); color: var(--ink-soft);
    }
    .meta:empty { display: none; }
    .basic { font-weight: 700; }
    .on-list { color: var(--accent-text); font-weight: 600; }
    .make-basic {
      margin-left: auto; padding: 0 8px; min-height: 24px; border: 1px solid var(--line); border-radius: 999px;
      background: none; color: var(--ink-soft); font-size: var(--step--1);
    }
    .actions { display: flex; justify-content: flex-end; padding-top: 8px; }
  `,
})
export class ChecklistSheet {
  private readonly api = inject(Api);

  readonly source = input<BasketSource | null>(null);
  readonly closed = output<void>();
  readonly done = output<BasketAdded>();

  protected readonly rows = signal<Row[]>([]);
  protected readonly recipes = signal<string[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly status = signal('');

  constructor() {
    effect(() => {
      const source = this.source();
      if (source) void this.load(source);
    });
  }

  protected checkedCount(): number {
    return this.rows().filter(r => r.checked).length;
  }

  protected toggle(row: Row): void {
    this.rows.update(rows => rows.map(r => (r.key === row.key ? { ...r, checked: !r.checked } : r)));
  }

  protected setAmount(row: Row, event: Event): void {
    const amount = (event.target as HTMLInputElement).value;
    this.rows.update(rows => rows.map(r => (r.key === row.key ? { ...r, amount } : r)));
  }

  /** "Har vi altid": remembered for next time, and unticked now. */
  protected async makeBasic(row: Row): Promise<void> {
    try {
      await this.api.addPantry(row.name);
      this.rows.update(rows => rows.map(r => (r.key === row.key ? { ...r, basic: row.name, checked: false } : r)));
    } catch {
      this.status.set(translate('errors.generic'));
    }
  }

  protected async add(): Promise<void> {
    const source = this.source();
    if (!source) return;
    this.busy.set(true);
    try {
      const chosen = this.rows().filter(r => r.checked)
        .map(r => ({ key: r.key, quantity: r.amount.trim() !== (r.quantity ?? '') ? r.amount.trim() || null : null }));
      this.done.emit(await this.api.addToBasket(source, chosen));
    } catch (e) {
      this.status.set(translate(e instanceof HttpErrorResponse && e.status === 400 ? 'meals.alreadyOnList' : 'errors.generic'));
    } finally {
      this.busy.set(false);
    }
  }

  private async load(source: BasketSource): Promise<void> {
    this.loading.set(true);
    this.status.set('');
    this.rows.set([]);
    this.recipes.set([]);
    try {
      const checklist = await this.api.basketChecklist(source);
      this.recipes.set(checklist.recipes);
      this.rows.set(checklist.lines.map(l => ({ ...l, amount: l.quantity ?? '' })));
    } catch (e) {
      this.status.set(translate(e instanceof HttpErrorResponse && e.status === 400 ? 'meals.alreadyOnList' : 'errors.generic'));
    } finally {
      this.loading.set(false);
    }
  }
}
