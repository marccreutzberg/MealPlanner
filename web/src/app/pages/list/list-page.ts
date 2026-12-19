import { NgTemplateOutlet } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api } from '../../core/api';
import { inkOn } from '../../core/format';
import { ListStore } from '../../core/list-store';
import { cookiePref } from '../../core/prefs';
import { Realtime } from '../../core/realtime';
import { ListItem, StapleSuggestion, Store } from '../../core/models';
import { TranslatePipe, translate } from '../../i18n/t.pipe';
import { PriceTag } from '../../shared/price-tag';
import { EditSheet } from './edit-sheet';
import { OffersSheet } from './offers-sheet';
import { StapleRow } from './staple-row';

/**
 * The week's shared list: what is still to buy, by category in the home store's walking order. Ticked items move
 * to a folded list at the bottom, like the Coop app; tap to correct an item.
 */
@Component({
  selector: 'app-list-page',
  imports: [NgTemplateOutlet, TranslatePipe, PriceTag, EditSheet, OffersSheet, StapleRow],
  host: { class: 'page' },
  template: `
    <header class="app-bar">
      <h1>{{ 'list.title' | t }}</h1>
      <div class="chips" role="group" [attr.aria-label]="'list.allStores' | t">
        <button type="button" [attr.aria-pressed]="storeFilter() === null" (click)="storeFilter.set(null)">
          {{ 'list.allStores' | t }}
        </button>
        @for (s of store.stores(); track s.id) {
          <button type="button" [attr.aria-pressed]="storeFilter()?.id === s.id" [style.--store]="s.color"
                  (click)="storeFilter.set(s)">{{ s.name }}</button>
        }
      </div>
    </header>

    @if (!realtime.connected()) {
      <p class="banner" role="status">{{ 'list.reconnecting' | t }}</p>
    }

    <main>
      @if (store.staples().length && !storeFilter()) {
        <section class="staples" aria-labelledby="staples-title">
          <h2 id="staples-title">{{ 'staples.title' | t }}</h2>
          @for (staple of store.staples(); track staple.name) {
            <app-staple-row [staple]="staple" [color]="staple.bestOffer ? colorOf(staple.bestOffer.store) : undefined"
                            (added)="addStaple(staple)" (snoozed)="store.snooze(staple.name)" />
          }
          <p class="hint">{{ 'staples.swipeHint' | t }}</p>
        </section>
      }

      @for (category of toBuy(); track category.id) {
        <section [style.--cat]="category.color" [style.--cat-ink]="inkOn(category.color)">
          <h2>{{ category.name }}</h2>
          <ul>
            @for (item of category.items; track item.id) {
              <ng-container *ngTemplateOutlet="row; context: { $implicit: item }" />
            }
          </ul>
        </section>
      } @empty {
        @if (store.list()) {
          <p class="empty">
            {{ storeFilter() ? ('list.emptyFiltered' | t: { store: storeFilter()!.name }) : ('list.empty' | t) }}
          </p>
        }
      }

      @if (toBuy().length) {
        <div class="actions">
          <button class="button find" type="button" [disabled]="creatingTrip()" (click)="createTrip()">
            {{ 'list.createTrip' | t }}
          </button>
        </div>
      }

      @if (store.boughtTotal()) {
        <div class="bought-toggle">
          <button type="button" [attr.aria-expanded]="showBought()" aria-controls="bought-list"
                  (click)="toggleBoughtSection()">
            {{ (showBought() ? 'list.hideBought' : 'list.showBought') | t: { count: store.boughtTotal() } }}
            <span class="chevron" aria-hidden="true"></span>
          </button>
        </div>
        @if (showBought()) {
          <section id="bought-list" class="bought-list">
            <ul>
              @for (item of bought(); track item.id) {
                <ng-container *ngTemplateOutlet="row; context: { $implicit: item }" />
              }
            </ul>
            <div class="clear">
              @if (store.hasMoreBought()) {
                <button class="button quiet" type="button" [disabled]="loadingMore()" (click)="moreBought()">
                  {{ 'list.moreBought' | t }}
                </button>
              }
              <button class="button quiet" type="button" (click)="clearBought()">{{ 'list.clearBought' | t }}</button>
            </div>
          </section>
        }
      }
    </main>

    <!-- One row, used both in the list and among the bought items. -->
    <ng-template #row let-item>
      <li [class.bought]="item.isBought">
        <button class="text" type="button" [class.with-offers]="hasOffers(item)" (click)="editing.set(item)">
          <span class="name">{{ item.name }}@if (item.variant) {<span class="variant"> {{ item.variant }}</span>}</span>
          <span class="details">
            @if (item.quantity) { <span>{{ item.quantity }}</span> }
            @if (showFlag(item)) {
              <span class="flag" [style.--store]="colorOf(item.flag.store)">
                <span class="visually-hidden">{{ 'list.flagPrefix' | t }} </span>{{ item.flag.store }}
              </span>
            }
          </span>
        </button>
        <!-- The price tag opens the item's offers, its other variants included. -->
        @if (hasOffers(item)) {
          <button class="offers" type="button" (click)="choosing.set(item)">
            <span class="visually-hidden">{{ 'list.showOffers' | t: { name: item.name } }}: </span>
            @if (item.bestOffer; as offer) {
              <app-price-tag compact [amount]="offer.price" [store]="offer.store"
                             [color]="colorOf(offer.store)" [lastValidDay]="offer.lastValidDay"
                             [app]="offer.appLabel" [buyCount]="offer.buyCount" [title]="offer.heading" />
            } @else {
              <span class="offers-chip" aria-hidden="true">{{ 'list.offers' | t }}</span>
            }
          </button>
        }
        <button class="check" type="button" (click)="store.toggleBought(item)"
                [attr.aria-pressed]="item.isBought"
                [attr.aria-label]="(item.isBought ? 'list.uncheck' : 'list.check') | t: { name: item.name }">
          <span aria-hidden="true"></span>
        </button>
      </li>
    </ng-template>

    <app-edit-sheet [item]="editing()" (closed)="editing.set(null)" />
    <app-offers-sheet [item]="choosing()" (closed)="choosing.set(null)" />
  `,
  styleUrl: './list-page.scss',
})
export class ListPage implements OnInit {
  protected readonly store = inject(ListStore);
  protected readonly realtime = inject(Realtime);

  private readonly api = inject(Api);
  private readonly router = inject(Router);

  /** Whether the bought items stand open; kept in a cookie for a year, per phone. */
  protected readonly showBought = cookiePref('mp_list_bought', false);
  protected readonly creatingTrip = signal(false);
  protected readonly storeFilter = signal<Store | null>(null);
  protected readonly editing = signal<ListItem | null>(null);
  protected readonly choosing = signal<ListItem | null>(null);

  /** Something to choose between: an offer shown, more offers, or other variants on offer. */
  protected hasOffers(item: ListItem): boolean {
    return !item.isBought && (!!item.bestOffer || item.offerCount > 0 || item.hasOtherVariants);
  }

  /** Still to buy, grouped by category. Ticked items leave this list at once. */
  protected readonly toBuy = computed(() =>
    (this.store.list()?.categories ?? [])
      .map(c => ({ ...c, items: c.items.filter(i => !i.isBought && this.inFilter(i)) }))
      .filter(c => c.items.length > 0));

  /** Already bought, newest first, as far as they have been fetched. */
  protected readonly bought = computed(() => this.store.bought().filter(i => this.inFilter(i)));

  ngOnInit(): void {
    // Folded, the store should not keep fetching the bought items; open, they come along from the start.
    this.store.hideBought();
    void this.store.init();
    if (this.showBought()) void this.store.showBought();
  }

  private inFilter(item: ListItem): boolean {
    const filter = this.storeFilter();
    return !filter || item.flag?.storeId === filter.id || (!item.flag && item.bestOffer?.store === filter.name);
  }

  /** The flag is only news when the price tag does not already name the same store. */
  protected showFlag(item: ListItem): boolean {
    return !!item.flag && item.flag.store !== item.bestOffer?.store;
  }

  protected readonly inkOn = inkOn;

  protected colorOf(storeName: string): string | undefined {
    return this.store.stores().find(s => s.name === storeName)?.color;
  }

  protected async addStaple(staple: StapleSuggestion): Promise<void> {
    await this.store.add([{ name: staple.name, quantity: staple.quantity }]);
  }

  protected readonly loadingMore = signal(false);

  protected toggleBoughtSection(): void {
    const open = !this.showBought();
    this.showBought.set(open);
    if (open) void this.store.showBought();
    else this.store.hideBought();
  }

  protected async moreBought(): Promise<void> {
    this.loadingMore.set(true);
    try {
      await this.store.moreBought();
    } finally {
      this.loadingMore.set(false);
    }
  }

  /** "Opret handletur": a trip in progress is finished first, after asking. */
  protected async createTrip(): Promise<void> {
    this.creatingTrip.set(true);
    try {
      if ((await this.api.activeTrip()) && !confirm(translate('trip.replaceConfirm'))) return;
      await this.api.createTrip();
      await this.router.navigate(['/tur']);
    } finally {
      this.creatingTrip.set(false);
    }
  }

  protected async clearBought(): Promise<void> {
    if (confirm(translate('list.clearBoughtConfirm'))) await this.store.clearBought();
  }
}
