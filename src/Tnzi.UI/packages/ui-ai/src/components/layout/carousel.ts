/**
 * The decisions of `TCarousel`, apart from the component: where a step or a
 * swipe lands, and how far the slides follow a finger past an end.
 */

/** A swipe this far (a share of the slide's width) moves to the next slide. */
export const CAROUSEL_SWIPE_SHARE = 0.18
/** A flick at least this fast (px per ms) moves even when short. */
export const CAROUSEL_FLICK_SPEED = 0.4
/** A flick still has to travel this far, so a tap's jitter is not one. */
export const CAROUSEL_FLICK_MIN_PX = 24
/** Past an end the slides follow the finger at this rate. */
export const CAROUSEL_EDGE_RESISTANCE = 0.3

/** The index inside 0 .. count - 1 (0 for an empty carousel): the carousel stops at its ends. */
export function clampSlide(index: number, count: number): number {
  if (count <= 0 || !Number.isFinite(index)) return 0
  return Math.min(count - 1, Math.max(0, Math.trunc(index)))
}

/**
 * Where a finished swipe lands: one slide on when it went far enough or fast
 * enough (`dx` < 0 is towards the next), else back where it was; never past
 * an end. In a right-to-left page the directions are mirrored.
 */
export function swipeTarget(
  index: number,
  count: number,
  swipe: { dx: number; width: number; ms: number },
  rtl = false,
): number {
  const dx = rtl ? -swipe.dx : swipe.dx
  const distance = Math.abs(dx)
  const speed = swipe.ms > 0 ? distance / swipe.ms : 0
  const far = swipe.width > 0 && distance >= swipe.width * CAROUSEL_SWIPE_SHARE
  const flick = distance >= CAROUSEL_FLICK_MIN_PX && speed >= CAROUSEL_FLICK_SPEED
  if (!far && !flick) return clampSlide(index, count)
  return clampSlide(index + (dx < 0 ? 1 : -1), count)
}

/** How far the slides move under a finger that moved `dx`: less past the first or the last slide. */
export function followFinger(dx: number, index: number, count: number, rtl = false): number {
  const towardsNext = rtl ? dx > 0 : dx < 0
  const pastEnd = (towardsNext && index >= count - 1) || (!towardsNext && index <= 0)
  return pastEnd ? dx * CAROUSEL_EDGE_RESISTANCE : dx
}

/** A key the carousel takes for itself, unless it was pressed in a field inside a slide. */
export function carouselKeyTarget(key: string, index: number, count: number, rtl = false): number | null {
  const forward = rtl ? 'ArrowLeft' : 'ArrowRight'
  const back = rtl ? 'ArrowRight' : 'ArrowLeft'
  if (key === forward) return clampSlide(index + 1, count)
  if (key === back) return clampSlide(index - 1, count)
  if (key === 'Home') return 0
  if (key === 'End') return clampSlide(count - 1, count)
  return null
}

/** Whether a key pressed on this element is the element's own (a field, an editable text, a select). */
export function ownsKeys(element: EventTarget | null): boolean {
  if (!element || typeof (element as Element).closest !== 'function') return false
  return !!(element as Element).closest('input, textarea, select, [contenteditable=""], [contenteditable="true"], [role="slider"], [role="spinbutton"]')
}
