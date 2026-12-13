/**
 * Chart colours from the theme's CSS variables.
 *
 * ECharts paints on a canvas, which cannot read `var(--…)`; these helpers
 * resolve the variables against an element so a chart follows the theme (its
 * primary colour, light and dark) instead of carrying colour literals.
 *
 * The series palette is `--tnzi-admin-chart-1` … `--tnzi-admin-chart-8`
 * (`styles/variables.css`): the primary colour first, then the status colours
 * and four more. Override them on `:root` (or `.dark`) to recolour every chart.
 */

/** How many `--tnzi-admin-chart-N` variables the palette has. */
export const CHART_PALETTE_SIZE = 8

const VAR_PATTERN = /^var\(\s*(--[\w-]+)\s*(?:,\s*(.+))?\)$/

/**
 * A colour as the canvas can use it: `var(--x)` / `var(--x, fallback)` read
 * from `el`'s computed style, `--x` likewise, anything else unchanged. An
 * unset variable yields its fallback, else `undefined`.
 */
export function resolveCssColor(value: string, el: Element | null | undefined): string | undefined {
  const text = value.trim()
  const match = VAR_PATTERN.exec(text)
  const name = match ? match[1]! : text.startsWith('--') ? text : undefined
  if (!name) return text
  const fallback = match?.[2]?.trim()
  if (!el || typeof getComputedStyle !== 'function') return fallback ? resolveCssColor(fallback, el) : undefined
  const resolved = getComputedStyle(el).getPropertyValue(name).trim()
  if (resolved) return resolved
  return fallback ? resolveCssColor(fallback, el) : undefined
}

/**
 * The series palette for a chart drawn inside `el`: `colors` when given
 * (each resolved with {@link resolveCssColor}), else the theme's
 * `--tnzi-admin-chart-N` variables. Colours that resolve to nothing are
 * dropped; an empty result leaves ECharts on its own palette.
 */
export function resolveChartPalette(el: Element | null | undefined, colors?: readonly string[]): string[] {
  const source = colors ?? Array.from({ length: CHART_PALETTE_SIZE }, (_, i) => `--tnzi-admin-chart-${i + 1}`)
  return source.map((c) => resolveCssColor(c, el)).filter((c): c is string => !!c)
}
