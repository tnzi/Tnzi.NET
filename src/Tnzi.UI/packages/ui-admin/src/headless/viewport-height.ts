/**
 * The viewport-height unit for an INLINE style: `dvh` where the browser has it,
 * `vh` where it does not (Safari before 15.4, older Chromium and Firefox).
 *
 * A stylesheet states the fallback as a pair (`height: 100vh; height: 100dvh;`)
 * and the browser keeps the last declaration it understands. An inline style
 * bound from a script holds one value per property, so a `100dvh` there is
 * dropped whole by a browser without `dvh` and the element loses its bound
 * altogether: a dialog grows past the bottom of the screen with its footer.
 * The unit has to be picked before the value is written.
 *
 * Where `CSS.supports` cannot be asked (tests, server rendering) the answer is
 * `dvh`: every browser that lacks `dvh` has `CSS.supports`.
 */
export type ViewportHeightUnit = 'dvh' | 'vh'

let cached: ViewportHeightUnit | null = null

export function viewportHeightUnit(): ViewportHeightUnit {
  if (cached !== null) return cached
  const canAsk = typeof CSS !== 'undefined' && typeof CSS.supports === 'function'
  cached = !canAsk || CSS.supports('height', '1dvh') ? 'dvh' : 'vh'
  return cached
}

/** `amount` viewport heights in the unit this browser understands: `vh(100)` is `100dvh` or `100vh`. */
export function vh(amount: number): string {
  return `${amount}${viewportHeightUnit()}`
}

/** Forgets the probed unit, so a test can stub `CSS.supports` and probe again. */
export function __resetViewportHeightUnitForTests(): void {
  cached = null
}
