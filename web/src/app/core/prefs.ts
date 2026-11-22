import { signal, WritableSignal } from '@angular/core';

const ONE_YEAR = 60 * 60 * 24 * 365;

/**
 * A view choice kept in a cookie for a year, per phone: one of you can hide the bought items on the trip while the
 * other sees them. Writing the signal saves it again, so the year starts over each time it is changed.
 */
export function cookiePref(name: string, fallback: boolean): WritableSignal<boolean> {
  const pref = signal(readCookie(name) ?? fallback);
  const set = pref.set.bind(pref);
  pref.set = (value: boolean) => {
    set(value);
    writeCookie(name, value);
  };
  pref.update = (fn: (value: boolean) => boolean) => pref.set(fn(pref()));
  return pref;
}

function readCookie(name: string): boolean | null {
  const match = document.cookie.split('; ').find(c => c.startsWith(name + '='));
  if (!match) return null;
  return match.slice(name.length + 1) === '1';
}

function writeCookie(name: string, value: boolean): void {
  const secure = location.protocol === 'https:' ? '; Secure' : '';
  document.cookie = `${name}=${value ? '1' : '0'}; Max-Age=${ONE_YEAR}; Path=/; SameSite=Lax${secure}`;
}
