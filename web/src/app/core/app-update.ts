import { Injectable, inject } from '@angular/core';
import { SwUpdate } from '@angular/service-worker';

/** Right after the app opens a reload is barely noticed; later it waits until the phone comes back to the app. */
const FRESH_MS = 60_000;

/**
 * Puts a new version in place without closing the app by hand. The service worker downloads it in the background;
 * the app then reloads at once if it was just opened, or else the next time it comes back to the front, so a
 * reload never lands in the middle of ticking off items. Coming back to the front also checks for a new version,
 * since a saved iPhone app is often resumed rather than started again.
 */
@Injectable({ providedIn: 'root' })
export class AppUpdate {
  private readonly sw = inject(SwUpdate);
  private readonly openedAt = Date.now();
  private ready = false;

  start(): void {
    if (!this.sw.isEnabled) return;

    this.sw.versionUpdates.subscribe(event => {
      if (event.type !== 'VERSION_READY') return;
      this.ready = true;
      if (document.visibilityState === 'hidden' || Date.now() - this.openedAt < FRESH_MS) this.reload();
    });
    // The cached version is broken (files gone from the server): only a reload helps.
    this.sw.unrecoverable.subscribe(() => this.reload());

    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState !== 'visible') return;
      if (this.ready) this.reload();
      else void this.sw.checkForUpdate().catch(() => undefined);
    });
  }

  private reload(): void {
    document.location.reload();
  }
}
