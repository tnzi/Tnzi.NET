/**
 * The value of a `TMobileDateTimeRow`, apart from the component: local date
 * and time as the browser's date and time inputs write them.
 *
 * - `date`: `YYYY-MM-DD`
 * - `time`: `HH:mm`
 * - `datetime`: `YYYY-MM-DDTHH:mm` (local, no zone)
 */

export interface DateTimeParts {
  date: string | null;
  time: string | null;
}

const DATE = /^\d{4}-\d{2}-\d{2}$/;
const TIME = /^\d{2}:\d{2}(:\d{2})?$/;

/** The date and time parts of a `datetime` value; a part that is not well formed is null. */
export function splitDateTime(value: string | null | undefined): DateTimeParts {
  if (!value) return { date: null, time: null };
  const [date = '', time = ''] = value.split('T');
  return { date: DATE.test(date) ? date : null, time: TIME.test(time) ? time.slice(0, 5) : null };
}

/**
 * A `datetime` value from its parts. Choosing one part first fills the other
 * with `fallbackDate` (today) or `fallbackTime`; both missing gives null.
 */
export function joinDateTime(parts: DateTimeParts, fallbackDate: string, fallbackTime: string): string | null {
  if (!parts.date && !parts.time) return null;
  return `${parts.date ?? fallbackDate}T${parts.time ?? fallbackTime}`;
}

/** Today's local date as `YYYY-MM-DD`. */
export function localDateString(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** `2026-12-05` in the locale's medium style ("Dec 5, 2026", "2026年12月5日"). */
export function formatDatePill(date: string, locale: string): string {
  const [y, m, d] = date.split('-').map(Number) as [number, number, number];
  return new Intl.DateTimeFormat(locale, { dateStyle: 'medium' }).format(new Date(y, m - 1, d));
}

/** `14:30` in the locale's short style ("2:30 PM", "14:30"). */
export function formatTimePill(time: string, locale: string): string {
  const [h, min] = time.split(':').map(Number) as [number, number];
  return new Intl.DateTimeFormat(locale, { timeStyle: 'short' }).format(new Date(2000, 0, 1, h, min));
}
