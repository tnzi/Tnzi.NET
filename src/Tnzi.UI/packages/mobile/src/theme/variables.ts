/**
 * The package's own design variables (`src/engine/design-variables.css`): text
 * sizes after the iOS text styles, category colours, shadows and the scrim,
 * with a light and a dark value each. Unlike the theme tokens (`tokens.ts`) they drive no
 * engine variable; read them in the app's styles (`font-size:
 * var(--tnzi-mobile-font-footnote)`) or from code with the helpers below.
 */

/** Text styles: `--tnzi-mobile-font-<name>`, size in px. */
export const MOBILE_TEXT_STYLES = {
  'large-title': 34,
  title1: 28,
  title2: 22,
  title3: 20,
  headline: 17,
  body: 17,
  callout: 16,
  subheadline: 15,
  footnote: 13,
  caption1: 12,
  caption2: 11,
} as const;

export type MobileTextStyle = keyof typeof MOBILE_TEXT_STYLES;

/** Category colours, in the order `mobileCategoryColor(index)` hands them out. */
export const MOBILE_CATEGORY_COLORS = [
  'blue',
  'green',
  'orange',
  'purple',
  'red',
  'teal',
  'yellow',
  'indigo',
  'pink',
  'mint',
  'cyan',
  'brown',
  'gray',
] as const;

export type MobileCategoryColor = (typeof MOBILE_CATEGORY_COLORS)[number];

/** `body` -> `var(--tnzi-mobile-font-body)` */
export function mobileTextSize(style: MobileTextStyle): string {
  return `var(--tnzi-mobile-font-${style})`;
}

/**
 * A category colour as a CSS value that follows light and dark: by name
 * (`'green'`), or by index for a stable colour per category (`3` and `16`
 * give the same colour; negative indexes count from the end).
 */
export function mobileCategoryColor(which: MobileCategoryColor | number): string {
  const count = MOBILE_CATEGORY_COLORS.length;
  const name = typeof which === 'number'
    ? MOBILE_CATEGORY_COLORS[((Math.trunc(which) % count) + count) % count]!
    : which;
  return `var(--tnzi-mobile-color-${name})`;
}

/** Shadow heights: `--tnzi-mobile-shadow-<name>`, light and dark. */
export const MOBILE_SHADOWS = ['raised', 'floating', 'overlay'] as const;

export type MobileShadow = (typeof MOBILE_SHADOWS)[number];

/** `floating` -> `var(--tnzi-mobile-shadow-floating)`, for `box-shadow`. */
export function mobileShadow(height: MobileShadow): string {
  return `var(--tnzi-mobile-shadow-${height})`;
}

/** The dimming behind modals, `var(--tnzi-mobile-scrim)`, for an overlay of the app's own. */
export const MOBILE_SCRIM = 'var(--tnzi-mobile-scrim)';

/**
 * Text or an icon on a category colour, as a CSS value that follows light
 * and dark: white or dark ink, whichever reads on that colour (`yellow` ->
 * `var(--tnzi-mobile-on-color-yellow)`). Same names and indexes as
 * `mobileCategoryColor`. On the accent colour or another saturated fill,
 * `MOBILE_ON_COLOR`.
 */
export function mobileOnCategoryColor(which: MobileCategoryColor | number): string {
  return mobileCategoryColor(which).replace('--tnzi-mobile-color-', '--tnzi-mobile-on-color-');
}

/** Text or an icon on the accent colour or another saturated fill: `var(--tnzi-mobile-on-color)` (white). */
export const MOBILE_ON_COLOR = 'var(--tnzi-mobile-on-color)';

/** Status colours: `--tnzi-mobile-<status>` (a fill) and `--tnzi-mobile-<status>-text` (text on the page or a list). */
export const MOBILE_STATUS_COLORS = ['success', 'warning', 'danger'] as const;

export type MobileStatusColor = (typeof MOBILE_STATUS_COLORS)[number];

/**
 * A status colour as a CSS value that follows light and dark: the fill
 * (`warning` -> `var(--tnzi-mobile-warning)`) or, with `'text'`, the colour for
 * words in that status, which reads on the page and on lists.
 */
export function mobileStatusColor(status: MobileStatusColor, use: 'fill' | 'text' = 'fill'): string {
  return use === 'text' ? `var(--tnzi-mobile-${status}-text)` : `var(--tnzi-mobile-${status})`;
}
