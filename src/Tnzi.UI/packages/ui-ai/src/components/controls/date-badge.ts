/**
 * The parts of a date badge: the short month, the day of the month, the short
 * weekday, and the full date for its accessible name, in a language.
 */

const DATE_ONLY = /^(\d{4})-(\d{2})-(\d{2})$/

/**
 * A date from what a page holds. A date-only string (`2026-11-03`) is that day
 * where the reader is: `new Date('2026-11-03')` would be UTC midnight, the
 * evening before in the Americas. Null for what is not a date.
 */
export function toCalendarDate(value: string | number | Date): Date | null {
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value
  if (typeof value === 'string') {
    const only = DATE_ONLY.exec(value.trim())
    if (only) return new Date(Number(only[1]), Number(only[2]) - 1, Number(only[3]))
  }
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? null : date
}

export interface DateBadgeParts {
  month: string
  day: string
  weekday: string
  /** The whole date in words ("Tuesday, November 3, 2026"), for assistive technology. */
  full: string
  /** `YYYY-MM-DD`, for the `<time>` element. */
  iso: string
}

export function dateBadgeParts(value: string | number | Date, locale?: string): DateBadgeParts | null {
  const date = toCalendarDate(value)
  if (!date) return null
  const pad = (n: number) => String(n).padStart(2, '0')
  return {
    month: new Intl.DateTimeFormat(locale, { month: 'short' }).format(date),
    day: String(date.getDate()),
    weekday: new Intl.DateTimeFormat(locale, { weekday: 'short' }).format(date),
    full: new Intl.DateTimeFormat(locale, { dateStyle: 'full' }).format(date),
    iso: `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`,
  }
}
