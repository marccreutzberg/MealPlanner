import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { Api } from '../../core/api';
import { formatPrice, validUntil } from '../../core/format';
import { ItemOffer, ItemOffers, Trip, TripItem, TripStorePrice } from '../../core/models';
import { TranslatePipe } from '../../i18n/t.pipe';
import { Sheet } from '../../shared/sheet';

/** What the person chose: an offer, "intet tilbud" (noOffer), or neither for the app's own choice again. */
export interface OfferChosen {
  offerId: number | null;
  noOffer: boolean;
}

/**
 * Tapping an item on the trip. First the offers that fit it, cheapest per kilo or litre first ("skyr": the 1 kg tub
 * before the small cup); choosing one moves the item to that store and keeps it there until the offer runs out.
 * Below, "Flyt til": puts the item in another store on this trip only, e.g. when REMA is sold out.
 */
@Component({
  selector: 'app-move-sheet',
  imports: [Sheet, TranslatePipe],
  template: `
    <app-sheet [heading]="item()?.name ?? ''" [open]="!!item()" (closed)="closed.emit()">
      @if (item()?.itemId) {
        <h3>{{ 'trip.offersTitle' | t }}</h3>
        @if (offers(); as o) {
          <ul class="offers">
            @for (offer of o.offers; track offer.offerId) {
              <li>
                <button type="button" class="offer" [attr.aria-pressed]="isCurrent(offer, o)" (click)="choose(offer.offerId, false)">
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
              </li>
            } @empty {
              <li class="hint">{{ 'trip.noOffers' | t }}</li>
            }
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
        } @else if (failed()) {
          <p class="hint">{{ 'errors.generic' | t }}</p>
        } @else {
          <p class="hint" role="status">{{ 'trip.offersLoading' | t }}</p>
        }
        <h3>{{ 'trip.moveSection' | t }}</h3>
      }
      <p class="hint">{{ 'trip.moveHint' | t }}</p>
      <ul>
        @for (store of trip()?.stores ?? []; track store.storeId) {
          <li>
            <button type="button" class="store" [disabled]="store.storeId === currentStoreId()" (click)="moved.emit(store.storeId)">
              <span class="dot" aria-hidden="true" [style.background]="store.color"></span>
              <span class="name">{{ store.name }}</span>
              @if (priceIn(store.storeId); as offer) {
                <span class="best-price" [class.cheapest]="offer.price === cheapest()">
                  @if (offer.price === cheapest() && hasChoice()) { <span class="best">{{ 'trip.cheapest' | t }}</span> }
                  <span class="price">{{ price(offer.price) }}</span>
                  @if (offer.appLabel) { <span class="app">{{ offer.appLabel }}</span> }
                </span>
              } @else if (item()?.storePrices) {
                <span class="none">{{ 'trip.noOffer' | t }}</span>
              }
              @if (store.storeId === currentStoreId()) { <span class="current">{{ 'trip.current' | t }}</span> }
            </button>
          </li>
        }
      </ul>
    </app-sheet>
  `,
  styles: `
    h3 {
      margin: 14px 0 4px; color: var(--ink-soft); font-size: 0.6875rem; font-weight: 800;
      letter-spacing: 0.04em; text-transform: uppercase;
    }
    h3:first-child { margin-top: 0; }
    .hint { margin: 0 0 8px; color: var(--ink-soft); font-size: var(--step--1); }
    ul { list-style: none; margin: 0; padding: 0; }
    li + li button { border-top: 1px solid var(--line); }
    button {
      display: flex; align-items: center; gap: 10px; width: 100%; min-height: var(--tap); padding: 6px 4px;
      border: 0; background: none; text-align: left; color: inherit;
    }
    button:disabled { cursor: default; }

    /* One offer: what it is on the left, the price and the price per kilo on the right. */
    .offer[aria-pressed='true'] {
      background: color-mix(in srgb, var(--primary) 12%, transparent);
      box-shadow: inset 4px 0 0 var(--primary);
    }
    .what { flex: 1; min-width: 0; display: grid; gap: 2px; }
    .heading { overflow-wrap: anywhere; line-height: 1.25; }
    .offer[aria-pressed='true'] .heading { font-weight: 700; }
    .meta { color: var(--ink-soft); font-size: var(--step--1); }
    .prices { display: grid; justify-items: end; gap: 2px; white-space: nowrap; }
    .unit { color: var(--ink-soft); font-size: var(--step--1); font-variant-numeric: tabular-nums; }
    .plain .heading { color: var(--ink-soft); }

    .name { flex: 1; }
    .current, .none { color: var(--ink-soft); font-size: var(--step--1); }
    .best-price { display: inline-flex; align-items: baseline; gap: 5px; }
    .price { font-weight: 800; font-variant-numeric: tabular-nums; }
    .app { font-size: var(--step--1); font-weight: 700; }
    .best {
      padding: 0 5px; border-radius: 999px; background: var(--tag); color: var(--tag-ink);
      font-size: 0.6875rem; font-weight: 800;
    }
    .dot { flex: none; width: 10px; height: 10px; border-radius: 50%; box-shadow: 0 0 0 1px color-mix(in srgb, var(--ink) 30%, transparent); }
  `,
})
export class MoveSheet {
  private readonly api = inject(Api);

  readonly item = input<TripItem | null>(null);
  readonly trip = input<Trip | null>(null);
  readonly moved = output<number>();
  readonly chosen = output<OfferChosen>();
  readonly closed = output<void>();

  protected readonly offers = signal<ItemOffers | null>(null);
  protected readonly failed = signal(false);

  constructor() {
    // Fetched each time the sheet opens, so the list is as of now.
    effect(() => {
      const itemId = this.item()?.itemId ?? null;
      this.offers.set(null);
      this.failed.set(false);
      if (itemId === null) return;
      this.api.itemOffers(itemId).then(
        offers => { if (this.item()?.itemId === itemId) this.offers.set(offers); },
        () => { if (this.item()?.itemId === itemId) this.failed.set(true); },
      );
    });
  }

  protected readonly currentStoreId = computed(() => {
    const item = this.item();
    return this.trip()?.visits.find(v => v.items.some(i => i.id === item?.id))?.storeId ?? null;
  });

  protected readonly cheapest = computed(() => {
    const prices = this.item()?.storePrices ?? [];
    return prices.length ? Math.min(...prices.map(p => p.price)) : null;
  });

  /** "billigst" only means something when more than one store has the item on offer. */
  protected readonly hasChoice = computed(() => (this.item()?.storePrices?.length ?? 0) > 1);

  /** The offer the line is on: the one chosen by hand, else the one the trip placed it on. */
  protected isCurrent(offer: ItemOffer, offers: ItemOffers): boolean {
    if (offers.choice === 'NoOffer') return false;
    if (offers.choice === 'Offer') return offer.isCurrent;
    return offer.offerId === this.item()?.offerId;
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

  protected priceIn(storeId: number): TripStorePrice | null {
    return this.item()?.storePrices?.find(p => p.storeId === storeId) ?? null;
  }

  protected price(amount: number): string {
    return formatPrice(amount);
  }
}
