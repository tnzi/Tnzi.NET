/**
 * The shell context: what a page (or a consumer's own component) can ask of
 * the shell around it, without knowing what draws it.
 */
import { inject, type InjectionKey, type Ref } from 'vue';

/**
 * Who owns the left screen edge on a page.
 *
 * The drawer opens with a swipe from the left edge, and the iOS swipe back
 * starts at the same edge. On a root page there is nothing to go back to, so
 * the drawer gets the edge; on a pushed page the edge goes back, and the
 * drawer's swipe is off (it still opens from a button).
 */
export function panelSwipeEnabled(page: { root: boolean | undefined; historyLength: number }): boolean {
  if (page.root !== undefined) return page.root;
  return page.historyLength <= 1;
}

export interface MobileNavigateOptions {
  /** Replace the whole stack (a root page). */
  root?: boolean;
  /** Animate the transition (default true). */
  animate?: boolean;
}

export interface MobileShell {
  /** The shell's views exist (it is active and initialised). */
  readonly ready: Readonly<Ref<boolean>>;
  /** The on-screen keyboard is open. */
  readonly keyboardOpen: Readonly<Ref<boolean>>;
  /** Navigate the main view. */
  navigate(url: string, options?: MobileNavigateOptions): void;
  /** Go back one page in the main view. */
  back(): void;
  /** Open the drawer (`left` by default). */
  openPanel(side?: 'left' | 'right'): void;
  closePanel(side?: 'left' | 'right'): void;
}

export const MOBILE_SHELL_KEY: InjectionKey<MobileShell> = Symbol('tnzi-mobile-shell');

/** The shell this component is in, or `null` outside a `TMobileApp`. */
export function useMobileShell(): MobileShell | null {
  return inject(MOBILE_SHELL_KEY, null);
}

/** What a view tells the pages in it. */
export interface MobileViewContext {
  /** The address starts a stack (no back link, the drawer owns the left edge). */
  isRoot(path: string): boolean;
  /** `sheet`: the view is a page sheet's stack (`MobileRoute.sheet`). Default `main`. */
  presentation?: 'main' | 'sheet';
  /** Close the sheet this view is in (only in a sheet). */
  close?(): void;
  /** The page at `url` shows `title` (for the back link of the page above it). */
  setTitle?(url: string, title: string | undefined): void;
  /** The title of the page under the one at `url` on this view's stack, if known. */
  backTitleFor?(url: string): string | undefined;
  /**
   * The page at `from`, on top of its stack, now has the address `to` (a new
   * query): the view and the address bar follow without entering the page
   * again. False when the page is not on top. See `useMobilePageQuery`.
   */
  replaceUrl?(from: string, to: string): boolean;
}

/**
 * What a page's back link says (plugin option `backText`, page prop
 * `backText`): `previous` the title of the page under it (iOS; an arrow
 * alone while that title is unknown), `none` an arrow alone.
 */
export type MobileBackText = 'previous' | 'none';

export const MOBILE_BACK_TEXT_KEY: InjectionKey<MobileBackText> = Symbol('tnzi-mobile-back-text');

export const MOBILE_VIEW_KEY: InjectionKey<MobileViewContext> = Symbol('tnzi-mobile-view');

/** The view this component is in, or `null`. */
export function useMobileView(): MobileViewContext | null {
  return inject(MOBILE_VIEW_KEY, null);
}

/** The vue-router surface the main view's address sync needs (structural; see `connectRouterSync`). */
export type { ConnectableRouter as MobileSyncRouter } from './router-sync';
