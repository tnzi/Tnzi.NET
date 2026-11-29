/**
 * Replaceable parts.
 *
 * The composite components render a few parts of their own: the page's
 * navbar when it is given a `title` and its menu button, the rows of a list given `items`, the
 * buttons of an action sheet given `groups`, the drag handle of a sheet, the
 * send button of the composer, the loading indicator. Each part is resolved
 * by key through this registry, so an app can swap any of them for its own
 * component, everywhere (plugin option `components`) or in one subtree
 * (`provideMobileComponents` in a parent's setup). The replacement receives
 * the same props and slots as the built-in part (listed per key below).
 *
 * Inner overrides merge over outer ones; a key set to `undefined` falls back
 * to the outer (or built-in) component.
 */
import { inject, provide, type App, type Component, type InjectionKey } from 'vue';

/**
 * - `Navbar`: props of `TMobileNavbar` (`title`, `subtitle`, `large`, `backLink`, ...), its slots.
 * - `NavbarButton`: props of `TMobileNavbarButton` (`text`, `label`, `strong`, `disabled`, `openPanel`, `closePanel`), the icon in the default slot, emits `click`; `TMobilePage :menu-button`.
 * - `ListItem`: props of `TMobileListItem`, plus the item (`item`) for `TMobileList :items`.
 * - `SwipeAction`: props of `TMobileSwipeAction` (`text`, `color`, `confirm`, ...).
 * - `ActionsButton`: `{ text, color, bold, disabled }`, emits `click`.
 * - `SheetHandle`: no props; the drag handle on top of a `TMobileSheet`.
 * - `SendButton`: `{ disabled }`, emits `click`; the composer's send control.
 * - `Preloader`: `{ size }`; the loading indicator.
 */
export type MobileComponentKey =
  | 'Navbar'
  | 'NavbarButton'
  | 'ListItem'
  | 'SwipeAction'
  | 'ActionsButton'
  | 'SheetHandle'
  | 'SendButton'
  | 'Preloader';

export type MobileComponentOverrides = Partial<Record<MobileComponentKey, Component | undefined>>;

export const MOBILE_COMPONENTS_KEY: InjectionKey<MobileComponentOverrides> = Symbol('tnzi-mobile-components');

function merge(outer: MobileComponentOverrides, inner: MobileComponentOverrides): MobileComponentOverrides {
  const defined = Object.entries(inner).filter(([, c]) => c !== undefined);
  return { ...outer, ...Object.fromEntries(defined) };
}

/** Override parts for this component's subtree (call in `setup`). */
export function provideMobileComponents(overrides: MobileComponentOverrides): void {
  const outer = inject(MOBILE_COMPONENTS_KEY, {});
  provide(MOBILE_COMPONENTS_KEY, merge(outer, overrides));
}

/** Override parts for the whole app (what the plugin's `components` option does). */
export function provideMobileComponentsToApp(app: App, overrides: MobileComponentOverrides): void {
  app.provide(MOBILE_COMPONENTS_KEY, merge({}, overrides));
}

/** The component to render for `key`: the closest override, else `fallback` (the built-in one). */
export function useMobileComponent(key: MobileComponentKey, fallback: Component): Component {
  const overrides = inject(MOBILE_COMPONENTS_KEY, {});
  return overrides[key] ?? fallback;
}
