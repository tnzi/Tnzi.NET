/**
 * A file's size in the units people read: 980 B, 12 KB, 3.4 MB, 1.2 GB.
 * Decimal (1 KB = 1000 B), as file managers on phones and the web show it; one
 * decimal under 10, none above. Empty for a size that is not a number.
 */
const UNITS = ['B', 'KB', 'MB', 'GB', 'TB'] as const

export function formatFileSize(bytes: number | null | undefined, locale?: string): string {
  if (bytes === null || bytes === undefined || !Number.isFinite(bytes) || bytes < 0) return ''
  let value = bytes
  let unit = 0
  while (value >= 1000 && unit < UNITS.length - 1) {
    value /= 1000
    unit += 1
  }
  const digits = unit === 0 || value >= 10 ? 0 : 1
  const number = new Intl.NumberFormat(locale, { maximumFractionDigits: digits, minimumFractionDigits: 0 }).format(value)
  return `${number} ${UNITS[unit]}`
}
