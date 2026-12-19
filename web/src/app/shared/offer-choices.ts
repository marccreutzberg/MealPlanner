import { NgTemplateOutlet } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { formatPrice, validUntil } from '../core/format';
import { ItemOffer, ItemOffers } from '../core/models';
import { TranslatePipe } from '../i18n/t.pipe';

/** What the person chose: an offer, "intet tilbud" (noOffer), or neither for the app's own choice again. */
export interface OfferChosen {
  offerId: number | null;
  noOffer: boolean;
}

/**
 * The offers that fit an item, cheapest per kilo or litre first ("skyr": the 1 kg tub before the small cup), then
 * the other variants ("rugbrød Schulstad": MADVÆRKET), "intet tilbud" and back to the app's choice. Used on the list
 * and on the trip.
 */
@Component({
  selector: 'app-offer-choices',
  imports: [NgTemplateOutlet, TranslatePipe],
  template: `
    @let o = offers();
    <ul>
      @for (offer of o.offers; track offer.offerId) {
        <li><ng-container *ngTemplateOutlet="row; context: { $implicit: offer }" /></li>
      } @empty {
        <li class="hint">{{ 'trip.noOffers' | t }}</li>
      }
    </ul>
    @if (o.otherOffers.length) {
      <h3>{{ 'trip.otherVariants' | t }}</h3>
      <ul>
        @for (offer of o.otherOffers; track offer.offerId) {
          <li><ng-container *ngTemplateOutlet="row; context: { $implicit: offer }" /></li>
        }
      </ul>
    }
    <ul class="choices">
      <li>
        <button type="button" class="offer plain" [attr.aria-pressed]="o.choice === 'NoOffer'" (click)="choose(null, true)">
          <span class="what"><span class="heading">{{ 'trip.chooseNoOffer' | t }}</span></span>
        </button>
      </li>
      @if (o.choice !== 'Automatic') {
        <li>
          <button type="button" class="offer plain" (click)="choose(null, false)">
            <span class="what"><span class="heading">{{ 'trip.chooseAutomatic' | t }}</span></span>
          </button>
        </li>
      }
    </ul>

    <ng-template #row let-offer>
      <div class="row" [class.current]="isCurrent(offer)">
        <button type="button" class="offer" [attr.aria-pressed]="isCurrent(offer)" (click)="choose(offer.offerId, false)">
          <span class="dot" aria-hidden="true" [style.background]="offer.storeColor"></span>
          <span class="what">
            <span class="heading">{{ offer.heading }}</span>
            <span class="meta">{{ meta(offer) }}</span>
          </span>
          <span class="prices">
            <span class="price">{{ price(offer.price) }}</span>
            @if (offer.unitPrice !== null) { <span class="unit">{{ unitPrice(offer) }}</span> }
          </span>
        </button>
        @if (offer.catalogLink) {
          <a class="catalog" [href]="offer.catalogLink" target="_blank" rel="noopener"
             [attr.aria-label]="'trip.showInCatalog' | t: { heading: offer.heading }">{{ 'trip.catalog' | t }}</a>
        }
      </div>
    </ng-template>
  `,
  styles: `
    :host { display: block; }
    h3 {
      margin: 14px 0 4px; color: var(--ink-soft); font-size: 0.6875rem; font-weight: 800;
      letter-spacing: 0.04em; text-transform: uppercase;
    }
    .hint { margin: 0 0 8px; color: var(--ink-soft); font-size: var(--step--1); }
    ul { list-style: none; margin: 0; padding: 0; }
    li + li, .choices li { border-top: 1px solid var(--line); }
    button {
      display: flex; align-items: center; gap: 10px; width: 100%; min-height: var(--tap); padding: 6px 4px;
      border: 0; background: none; text-align: left; color: inherit;
    }

    /* One offer: what it is on the left, the price and the price per kilo on the right, then the catalogue link. */
    .row { display: flex; align-items: stretch; }
    .row .offer { flex: 1; min-width: 0; }
    .row.current, .offer.plain[aria-pressed='true'] {
      background: color-mix(in srgb, var(--primary) 12%, transparent);
      box-shadow: inset 4px 0 0 var(--primary);
    }
    .catalog {
      flex: none; display: grid; place-items: center; min-width: var(--tap); padding: 0 8px;
      color: var(--primary); font-size: var(--step--1); font-weight: 700; text-decoration: none;
    }
    .catalog::after { content: ' ↗'; }
    .what { flex: 1; min-width: 0; display: grid; gap: 2px; }
    .heading { overflow-wrap: anywhere; line-height: 1.25; }
    .offer[aria-pressed='true'] .heading { font-weight: 700; }
    .meta { color: var(--ink-soft); font-size: var(--step--1); }
    .prices { display: grid; justify-items: end; gap: 2px; white-space: nowrap; }
    .price { font-weight: 800; font-variant-numeric: tabular-nums; }
    .unit { color: var(--ink-soft); font-size: var(--step--1); font-variant-numeric: tabular-nums; }
    .plain .heading { color: var(--ink-soft); }
    .dot { flex: none; width: 10px; height: 10px; border-radius: 50%; box-shadow: 0 0 0 1px color-mix(in srgb, var(--ink) 30%, transparent); }
  `,
})
export class OfferChoices {
  readonly offers = input.required<ItemOffers>();
  /** On the trip: the offer the trip placed the line on, which marks the app's own choice. Left out on the list. */
  readonly placedOfferId = input<number | null | undefined>(undefined);
  readonly chosen = output<OfferChosen>();

  protected isCurrent(offer: ItemOffer): boolean {
    const offers = this.offers();
    if (offers.choice === 'NoOffer') return false;
    const placed = this.placedOfferId();
    if (offers.choice === 'Offer' || placed === undefined) return offer.isCurrent;
    return offer.offerId === placed;
  }

  protected choose(offerId: number | null, noOffer: boolean): void {
    this.chosen.emit({ offerId, noOffer });
  }

  /** "Lidl · 1 kg · til lørdag · Lidl Plus" */
  protected meta(offer: ItemOffer): string {
    return [offer.store, offer.size, validUntil(offer.lastValidDay), offer.appLabel].filter(Boolean).join(' · ');
  }

  protected unitPrice(offer: ItemOffer): string {
    return `${formatPrice(offer.unitPrice!)}/${offer.unitPriceUnit}`;
  }

  protected price(amount: number): string {
    return formatPrice(amount);
  }
}
