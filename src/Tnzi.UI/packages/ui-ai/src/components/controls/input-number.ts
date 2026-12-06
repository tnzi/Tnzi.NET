/**
 * The arithmetic of `TInputNumber`, apart from the component: reading typed
 * text, keeping a value in range and on the step's decimals.
 */

export interface NumberRange {
  readonly min?: number
  readonly max?: number
  /** The amount a step adds; its decimals are the value's (0.5 -> one decimal). Default 1. */
  readonly step?: number
}

/** How many decimals a number is written with (`0.25` -> 2, `1e-3` -> 3). */
export function decimalsOf(value: number): number {
  if (!Number.isFinite(value)) return 0
  const text = String(value)
  const exponent = /e-(\d+)$/.exec(text)
  if (exponent) return Number(exponent[1])
  const dot = text.indexOf('.')
  return dot < 0 ? 0 : text.length - dot - 1
}

/** The value inside the range and rounded to the step's decimals (floating point noise dropped). */
export function normalizeNumber(value: number, range: NumberRange): number {
  const decimals = decimalsOf(range.step ?? 1)
  let next = Number(value.toFixed(decimals))
  if (range.min !== undefined && next < range.min) next = range.min
  if (range.max !== undefined && next > range.max) next = range.max
  return next
}

/**
 * The value `steps` steps on (negative: back). From nothing it starts at the
 * min, else at 0 inside the range.
 */
export function stepNumber(value: number | null, steps: number, range: NumberRange): number {
  const step = range.step ?? 1
  if (value === null || !Number.isFinite(value)) {
    const start = range.min ?? (range.max !== undefined && range.max < 0 ? range.max : 0)
    return normalizeNumber(start, range)
  }
  return normalizeNumber(value + steps * step, range)
}

/**
 * Typed text as a number: spaces and thousands separators ignored, a comma
 * read as the decimal point when there is no dot ("2,5" -> 2.5). Empty text
 * is null; anything else unreadable is NaN.
 */
export function parseNumberText(text: string): number | null {
  let clean = text.replace(/[\s\u00a0\u202f]/g, '').replace(/\u2212/g, '-')
  if (clean === '') return null
  if (clean.includes('.')) clean = clean.replace(/,/g, '')
  else if ((clean.match(/,/g) ?? []).length === 1 && !/,\d{3}$/.test(clean)) clean = clean.replace(',', '.')
  else clean = clean.replace(/,/g, '')
  if (!/^[-+]?(\d+\.?\d*|\.\d+)$/.test(clean)) return Number.NaN
  return Number(clean)
}
