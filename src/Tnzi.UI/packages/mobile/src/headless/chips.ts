/**
 * The choice and the scrolling of `TMobileChips`, apart from the component.
 */

export type ChipValue = string | number;
export type ChipModel = ChipValue | null | ReadonlyArray<ChipValue>;

/** Whether `value` is chosen in a single (a value) or multiple (an array) model. */
export function isChipChosen(model: ChipModel, value: ChipValue): boolean {
  return Array.isArray(model) ? model.includes(value) : model === value;
}

/**
 * The model after a pill is pressed: one choice takes the value (pressing the
 * chosen one keeps it); several toggle it, in the order chosen, as a new array.
 */
export function chipsAfterPress(model: ChipModel, value: ChipValue, multiple: boolean): ChipModel {
  if (!multiple) return value;
  const current: ReadonlyArray<ChipValue> = Array.isArray(model) ? model : model === null ? [] : [model as ChipValue];
  return current.includes(value) ? current.filter((v) => v !== value) : [...current, value];
}

interface Span {
  readonly left: number;
  readonly right: number;
}

/**
 * The row's `scrollLeft` that shows the pill whole, `margin` px clear of the
 * row's edges, moving as little as possible; null when it is in view already.
 */
export function scrollLeftToShow(row: Span, pill: Span, scrollLeft: number, margin: number): number | null {
  if (pill.left < row.left + margin) return Math.max(0, scrollLeft - (row.left + margin - pill.left));
  if (pill.right > row.right - margin) return scrollLeft + (pill.right - (row.right - margin));
  return null;
}
