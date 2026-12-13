/**
 * Overlay widths: four named steps every modal and drawer can be given in
 * place of a pixel number, so the dialogs of one app come in a few sizes
 * rather than one per screen.
 *
 * - `sm` 440: a confirmation with a field or two, a picker.
 * - `md` 560: the default form (every shell's own default).
 * - `lg` 720: a two-column form, a detail with a table.
 * - `xl` 860: an editor, a wide detail.
 *
 * A number is still pixels; a drawer also takes a CSS length (`'60vw'`).
 */
export const OVERLAY_WIDTHS = { sm: 440, md: 560, lg: 720, xl: 860 } as const

export type OverlayWidthPreset = keyof typeof OVERLAY_WIDTHS

/** A modal's width: pixels or a preset. */
export type OverlayWidth = number | OverlayWidthPreset

/** A drawer's width: pixels, a preset, or a CSS length. */
export type DrawerWidth = OverlayWidth | (string & {})

export function isOverlayWidthPreset(value: unknown): value is OverlayWidthPreset {
  return typeof value === 'string' && Object.prototype.hasOwnProperty.call(OVERLAY_WIDTHS, value)
}

/** A preset to its pixels; a number or a CSS length unchanged. */
export function resolveOverlayWidth(width: OverlayWidth): number
export function resolveOverlayWidth(width: DrawerWidth): number | string
export function resolveOverlayWidth(width: DrawerWidth): number | string {
  return isOverlayWidthPreset(width) ? OVERLAY_WIDTHS[width] : width
}
