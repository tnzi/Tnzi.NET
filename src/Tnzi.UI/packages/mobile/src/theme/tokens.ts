/**
 * @tnzi/mobile theme tokens.
 *
 * The public styling surface is a set of `--tnzi-mobile-*` CSS variables. Set
 * any of them (on `:root`, on `.dark`, on a `TMobileApp`, on one page) and the
 * shell follows; leave one unset and the engine's own value for the current
 * theme (iOS / Material, light / dark) applies.
 *
 * How the mapping works (see `src/engine/theme-tokens.css`, which holds the
 * engine's variable for each token): the engine declares its values on
 * `<html>`, per theme class. A rule on `:root` copies each one into a
 * `--tnzi-mobile-default-*` variable, which `<html>` resolves with its own
 * theme and dark classes in effect. The shell root then declares the engine
 * variable as `var(--tnzi-mobile-<token>, var(--tnzi-mobile-default-<token>))`,
 * so the consumer's value wins when there is one and nothing changes when
 * there is not. No `!important` anywhere: a more specific rule of the
 * consumer's always wins.
 *
 * The one token that needs more than CSS is the primary colour: the engine
 * derives shades and an RGB triplet from it. `primaryColor` on `TMobileApp`
 * (or the theme adapter's `setPrimaryColor`) derives them all; the
 * `--tnzi-mobile-primary` / `--tnzi-mobile-primary-rgb` pair overrides only
 * the colour and the triplet.
 */

export interface MobileThemeToken {
  /** Token name; the CSS variable is `--tnzi-mobile-<name>`. */
  readonly name: string;
  /** What it styles. */
  readonly description: string;
}

export const MOBILE_THEME_TOKENS: readonly MobileThemeToken[] = [
  { name: 'primary', description: 'Accent colour: links, active states, buttons' },
  { name: 'primary-rgb', description: 'Accent colour as an `r, g, b` triplet (ripples, translucent fills)' },
  { name: 'text', description: 'Body text colour' },
  { name: 'font-family', description: 'Font stack' },
  { name: 'font-size', description: 'Base font size' },
  { name: 'page-bg', description: 'Page background' },
  { name: 'bars-bg', description: 'Navbar and toolbar background' },
  { name: 'bars-text', description: 'Navbar and toolbar text (iOS theme)' },
  { name: 'bars-border', description: 'Hairline under the navbar, over the toolbar' },
  { name: 'list-bg', description: 'Background of strong / inset lists' },
  { name: 'list-border', description: 'Divider between list items' },
  { name: 'list-radius', description: 'Corner radius of inset lists' },
  { name: 'list-title', description: 'List item title colour' },
  { name: 'list-after', description: 'List item trailing text colour' },
  { name: 'block-title', description: 'Section title colour' },
  { name: 'button-radius', description: 'Button corner radius' },
  { name: 'sheet-bg', description: 'Bottom sheet background' },
  { name: 'sheet-radius', description: 'Bottom sheet top corner radius' },
  { name: 'panel-bg', description: 'Drawer background (glass surface; see TMobilePanel `surface`)' },
  { name: 'dialog-bg', description: 'Dialog background' },
  { name: 'messagebar-bg', description: 'Composer bar background' },
  { name: 'glass-bg', description: 'Liquid Glass surface tint (iOS theme)' },
  { name: 'glass-shadow', description: 'Liquid Glass surface shadow (iOS theme)' },
];

/** `primary` -> `--tnzi-mobile-primary` */
export function mobileTokenVariable(name: string): string {
  return `--tnzi-mobile-${name}`;
}

/** `primary` -> `--tnzi-mobile-default-primary` (the engine's value, captured on `<html>`) */
export function mobileTokenDefaultVariable(name: string): string {
  return `--tnzi-mobile-default-${name}`;
}

/** The class on every shell root; the token mapping is declared on it. */
export const MOBILE_APP_CLASS = 'tnzi-mobile-app';

/**
 * Inline style object for overriding tokens from code (`:style` on a
 * `TMobileApp` or any element inside it). Unknown names are ignored.
 */
export function mobileThemeStyle(tokens: Readonly<Record<string, string | undefined>>): Record<string, string> {
  const known = new Set(MOBILE_THEME_TOKENS.map(t => t.name));
  return Object.fromEntries(
    Object.entries(tokens)
      .filter((entry): entry is [string, string] => known.has(entry[0]) && typeof entry[1] === 'string')
      .map(([name, value]) => [mobileTokenVariable(name), value]),
  );
}
