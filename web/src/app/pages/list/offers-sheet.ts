import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../../core/api';
import { ListStore } from '../../core/list-store';
import { ItemOffers, ListItem } from '../../core/models';
import { TranslatePipe } from '../../i18n/t.pipe';
import { OfferChoices, OfferChosen } from '../../shared/offer-choices';
import { Sheet } from '../../shared/sheet';

/**
 * Tapping the price tag on the list: every offer that fits the item, its own variant's first, then the other
 * variants ("rugbrød Schulstad": MADVÆRKET below). Choosing one saves at once; with "husk mærket" the offer's brand
 * becomes the item's variant, also the next time it is put on the list.
 */
@Component({
  selector: 'app-offers-sheet',
  imports: [FormsModule, OfferChoices, Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="heading()" [open]="!!item()" (closed)="closed.emit()">
      @if (offers(); as o) {
        <label class="check">
          <input type="checkbox" name="remember" [(ngModel)]="remember" />
          {{ 'list.rememberBrand' | t }}
        </label>
        <app-offer-choices [offers]="o" (chosen)="choose($event)" />
      } @else if (failed()) {
        <p class="hint" role="alert">{{ 'errors.generic' | t }}</p>
      } @else {
        <p class="hint" role="status">{{ 'trip.offersLoading' | t }}</p>
      }
    </app-sheet>
  `,
  styles: `
    .hint { margin: 0 0 8px; color: var(--ink-soft); font-size: var(--step--1); }
    .check { display: flex; align-items: center; gap: 10px; min-height: 44px; margin-bottom: 4px; }
    .check input { width: 22px; height: 22px; }
  `,
})
export class OffersSheet {
  private readonly api = inject(Api);
  private readonly store = inject(ListStore);

  readonly item = input<ListItem | null>(null);
  readonly closed = output<void>();

  protected readonly offers = signal<ItemOffers | null>(null);
  protected readonly failed = signal(false);
  /** Off until ticked: most items don't care about the brand ("hytteost"), some do ("rugbrød Schulstad"). */
  protected remember = false;

  constructor() {
    // Fetched each time the sheet opens, so the list is as of now.
    effect(() => {
      const itemId = this.item()?.id ?? null;
      this.offers.set(null);
      this.failed.set(false);
      this.remember = false;
      if (itemId === null) return;
      this.api.itemOffers(itemId).then(
        offers => { if (this.item()?.id === itemId) this.offers.set(offers); },
        () => { if (this.item()?.id === itemId) this.failed.set(true); },
      );
    });
  }

  /** "Rugbrød Schulstad" */
  protected heading(): string {
    const item = this.item();
    return item ? [item.name, item.variant].filter(Boolean).join(' ') : '';
  }

  protected async choose(choice: OfferChosen): Promise<void> {
    const item = this.item();
    if (!item) return;
    try {
      await this.api.chooseItemOffer(item.id, choice.offerId, choice.noOffer, this.remember && choice.offerId !== null);
      await this.store.reload();
      this.closed.emit();
    } catch {
      this.failed.set(true);
      this.offers.set(null);
    }
  }
}
