/**
 * The arithmetic of `TSlider`, apart from the component: keeping a value on the track and where it sits on it.
 */
import { decimalsOf } from './input-number'

export interface SliderRange {
  readonly min: number
  readonly max: number
  /** The distance between two stops; its decimals are the value's (0.5 -> one decimal). Positive. */
  readonly step: number
}

/** A usable range: `max` below `min` is taken as `min`, a step that is not positive as 1. */
export function sliderRange(min: number, max: number, step: number): SliderRange {
  const low = Number.isFinite(min) ? min : 0
  const high = Number.isFinite(max) && max > low ? max : low
  return { min: low, max: high, step: Number.isFinite(step) && step > 0 ? step : 1 }
}

/**
 * The value on the track: inside `min` / `max`, on the nearest stop counted from `min`, and written with the step's
 * decimals (floating point noise dropped). A value that is not a number is `min`.
 */
export function snapSliderValue(value: number, range: SliderRange): number {
  if (!Number.isFinite(value)) return range.min
  const clamped = Math.min(range.max, Math.max(range.min, value))
  const stops = Math.round((clamped - range.min) / range.step)
  const decimals = Math.max(decimalsOf(range.step), decimalsOf(range.min))
  const snapped = Number((range.min + stops * range.step).toFixed(decimals))
  return snapped > range.max ? Number((snapped - range.step).toFixed(decimals)) : snapped
}

/** How far along the track a value is, 0 to 100 (0 on an empty range). */
export function sliderPercent(value: number, range: SliderRange): number {
  const span = range.max - range.min
  if (span <= 0 || !Number.isFinite(value)) return 0
  return Math.min(100, Math.max(0, ((value - range.min) / span) * 100))
}
