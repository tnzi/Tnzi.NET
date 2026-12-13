/**
 * The arithmetic of a drag handle between two panes (`TResizeHandle`): the new
 * size of the pane it resizes, from a pointer's travel or a key.
 *
 * Imports nothing.
 */

/** Which way of the pointer's travel grows the pane: `1` when the handle is on the pane's right (or bottom) edge, `-1` on its left (or top). */
export type ResizeDirection = 1 | -1

export interface ResizeRange {
  readonly min: number
  readonly max: number
}

export function clampSize(size: number, range: ResizeRange): number {
  const max = Math.max(range.min, range.max)
  return Math.round(Math.min(max, Math.max(range.min, size)))
}

/** The size after the pointer travelled `delta` px from where the drag started at `start`. */
export function sizeFromDrag(start: number, delta: number, direction: ResizeDirection, range: ResizeRange): number {
  return clampSize(start + delta * direction, range)
}

export const RESIZE_KEY_STEP = 16
export const RESIZE_KEY_STEP_LARGE = 64

/**
 * The size after a key on the focused handle, or null for a key it does not
 * take. The arrows move the handle the way they point (so they grow or shrink
 * the pane by its side), Shift takes bigger steps, Home and End go to the ends.
 */
export function sizeFromKey(
  key: string,
  size: number,
  options: { direction: ResizeDirection; orientation: 'vertical' | 'horizontal'; shift?: boolean } & ResizeRange,
): number | null {
  const step = options.shift ? RESIZE_KEY_STEP_LARGE : RESIZE_KEY_STEP
  const forward = options.orientation === 'vertical' ? 'ArrowRight' : 'ArrowDown'
  const backward = options.orientation === 'vertical' ? 'ArrowLeft' : 'ArrowUp'
  if (key === forward) return clampSize(size + step * options.direction, options)
  if (key === backward) return clampSize(size - step * options.direction, options)
  if (key === 'Home') return clampSize(options.min, options)
  if (key === 'End') return clampSize(options.max, options)
  return null
}
