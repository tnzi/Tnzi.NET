/**
 * "5 days ago" and its full form ("2026年11月23日 10:27"), in the interface's
 * language, through `Intl`. Pure functions plus a shared clock that ticks every
 * 30 seconds while something shows a relative time.
 */
import { onBeforeUnmount, ref, type Ref } from 'vue';

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;
const WEEK = 7 * DAY;
const MONTH = 30 * DAY;
const YEAR = 365 * DAY;

/* Building an `Intl` formatter loads its locale's data and costs far more than formatting
   with it; a transcript formats one time per message, so formatters are kept per locale. */
const relativeFormats = new Map<string, Intl.RelativeTimeFormat>();
const fullFormats = new Map<string, Intl.DateTimeFormat>();
const dayFormats = new Map<string, Intl.DateTimeFormat>();

function relativeFormat(locale: string | undefined): Intl.RelativeTimeFormat {
  const key = locale ?? '';
  let format = relativeFormats.get(key);
  if (!format) {
    format = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });
    relativeFormats.set(key, format);
  }
  return format;
}

function fullFormat(locale: string | undefined): Intl.DateTimeFormat {
  const key = locale ?? '';
  let format = fullFormats.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(locale, { dateStyle: 'long', timeStyle: 'short' });
    fullFormats.set(key, format);
  }
  return format;
}

function toDate(value: string | number | Date): Date | null {
  const date = value instanceof Date ? value : new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
}

/**
 * How long ago (or until) `value` is from `now`: "just now" under a minute,
 * then minutes, hours, days, weeks, months, years. Empty for an invalid date.
 */
export function formatRelativeTime(value: string | number | Date, now: number, locale?: string): string {
  const date = toDate(value);
  if (!date) return '';
  const diff = date.getTime() - now;
  const abs = Math.abs(diff);
  const format = relativeFormat(locale);
  if (abs < MINUTE) return format.format(0, 'second');
  const [unit, size]: [Intl.RelativeTimeFormatUnit, number] =
    abs < HOUR ? ['minute', MINUTE]
    : abs < DAY ? ['hour', HOUR]
    : abs < WEEK ? ['day', DAY]
    : abs < MONTH ? ['week', WEEK]
    : abs < YEAR ? ['month', MONTH]
    : ['year', YEAR];
  return format.format(Math.round(diff / size), unit);
}

/** The full date and time ("November 23, 2026 at 10:27 AM", "2026年11月23日 10:27"). */
export function formatFullDateTime(value: string | number | Date, locale?: string): string {
  const date = toDate(value);
  if (!date) return '';
  return fullFormat(locale).format(date);
}

/**
 * How far back (or ahead) an activity time still reads as relative ("3 days ago");
 * past it, `formatActivityTime` gives the date.
 */
export const ACTIVITY_RELATIVE_LIMIT_MS = WEEK;

function dayFormat(locale: string | undefined, withYear: boolean): Intl.DateTimeFormat {
  const key = `${locale ?? ''}|${withYear ? 'y' : ''}`;
  let format = dayFormats.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(locale, withYear
      ? { year: 'numeric', month: 'short', day: 'numeric' }
      : { month: 'short', day: 'numeric' });
    dayFormats.set(key, format);
  }
  return format;
}

/**
 * When something was last active, as a list shows it on hover: relative within a week
 * of `now` ("5 minutes ago", "3 days ago"), else the date: month and day in the same
 * year as `now` ("Dec 3", "12月3日"), with the year otherwise ("Dec 3, 2025",
 * "2025年12月3日"). Empty for an invalid date.
 */
export function formatActivityTime(value: string | number | Date, now: number, locale?: string): string {
  const date = toDate(value);
  if (!date) return '';
  if (Math.abs(date.getTime() - now) < ACTIVITY_RELATIVE_LIMIT_MS) return formatRelativeTime(date, now, locale);
  const sameYear = date.getFullYear() === new Date(now).getFullYear();
  return dayFormat(locale, !sameYear).format(date);
}

const TICK_MS = 30_000;
const now = ref(Date.now());
let users = 0;
let timer: ReturnType<typeof setInterval> | null = null;

/** The current time, refreshed every 30 seconds while a component uses it. */
export function useRelativeClock(): Readonly<Ref<number>> {
  users += 1;
  if (!timer) {
    now.value = Date.now();
    timer = setInterval(() => {
      now.value = Date.now();
    }, TICK_MS);
  }
  onBeforeUnmount(() => {
    users -= 1;
    if (users === 0 && timer) {
      clearInterval(timer);
      timer = null;
    }
  });
  return now;
}
