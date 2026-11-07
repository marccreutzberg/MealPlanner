import { translate } from '../../i18n/t.pipe';

const weekdayLong = new Intl.DateTimeFormat('da-DK', { weekday: 'long' });
const weekdayShort = new Intl.DateTimeFormat('da-DK', { weekday: 'short' });
const dayMonth = new Intl.DateTimeFormat('da-DK', { day: 'numeric', month: 'short' });

export function toIso(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

export function parseDay(day: string): Date {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(y, m - 1, d);
}

export function addDays(day: string, days: number): string {
  const date = parseDay(day);
  date.setDate(date.getDate() + days);
  return toIso(date);
}

/** ISO 8601 week number, as Danish calendars show it. */
export function isoWeek(day: string): number {
  const date = parseDay(day);
  date.setDate(date.getDate() + 3 - ((date.getDay() + 6) % 7));
  const firstThursday = new Date(date.getFullYear(), 0, 4);
  return 1 + Math.round(((date.getTime() - firstThursday.getTime()) / 86_400_000 - 3 + ((firstThursday.getDay() + 6) % 7)) / 7);
}

/** "Tirsdag". */
export function dayName(day: string): string {
  const name = weekdayLong.format(parseDay(day));
  return name.charAt(0).toUpperCase() + name.slice(1);
}

/** "tirs." */
export function shortDay(day: string): string {
  return weekdayShort.format(parseDay(day));
}

/** "10. nov." */
export function dateLabel(day: string): string {
  return dayMonth.format(parseDay(day));
}

/** "i dag", "i går", "for 5 dage siden", "for 3 uger siden". */
export function ago(day: string): string {
  const today = parseDay(toIso(new Date()));
  const days = Math.round((today.getTime() - parseDay(day).getTime()) / 86_400_000);
  if (days <= 0) return translate('meals.ago.today');
  if (days === 1) return translate('meals.ago.yesterday');
  if (days < 14) return translate('meals.ago.days', { count: days });
  return translate('meals.ago.weeks', { count: Math.round(days / 7) });
}

/** The template letter for each day, Monday first: B, 1, 2 or -. */
export const slotCodes = { B: 'BreadDay', '1': 'Dish1', '2': 'Dish2', '-': 'None' } as const;
