/**
 * Which options of a `TSegmented` with `overflow="menu"` stay in the row when
 * they do not all fit: the rest fold into its "More" menu.
 *
 * Imports nothing.
 */

export interface SegmentedFit {
  /** Each option's width, in order (px). */
  readonly widths: readonly number[]
  /** The room the group has (px), its padding included. */
  readonly available: number
  /** The option that is chosen; it always stays in the row. */
  readonly chosen: number
  /** The "More" button's width (px). */
  readonly moreWidth: number
  /** The space between options and the group's padding on each side (px). */
  readonly gap: number
  readonly padding: number
}

/**
 * The indexes of the options that fold into the menu, in order: none when the
 * row holds them all, otherwise the chosen option and as many of the others,
 * from the start, as fit beside the "More" button.
 */
export function foldedOptions(fit: SegmentedFit): readonly number[] {
  const { widths, gap, padding } = fit
  const rowOf = (count: number, sum: number) => padding * 2 + sum + gap * Math.max(0, count - 1)
  const all = widths.reduce((sum, w) => sum + w, 0)
  if (widths.length === 0 || rowOf(widths.length, all) <= fit.available) return []

  const chosen = fit.chosen >= 0 && fit.chosen < widths.length ? fit.chosen : -1
  let used = fit.moreWidth + (chosen >= 0 ? widths[chosen]! : 0)
  let count = chosen >= 0 ? 2 : 1
  const kept = new Set<number>(chosen >= 0 ? [chosen] : [])
  for (let i = 0; i < widths.length; i += 1) {
    if (i === chosen) continue
    if (rowOf(count + 1, used + widths[i]!) > fit.available) break
    used += widths[i]!
    count += 1
    kept.add(i)
  }
  return widths.map((_, i) => i).filter((i) => !kept.has(i))
}
