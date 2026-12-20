/**
 * The main view and the page sheets over it, as one place the person is.
 *
 * Routes flagged `sheet: '<group>'` are presented in a page sheet with a
 * navigation stack of its own (see `MobileRoute.sheet`). This module decides
 * which stack an address goes to; the shell components only draw:
 *
 * - an address of a sheet group, no sheet of that group open: the sheet opens
 *   with that page as its root;
 * - an address of the open sheet's group: it is pushed inside the sheet (or
 *   the sheet goes back to it when it is the page under);
 * - any other address while a sheet is open: the sheet closes and the main
 *   view navigates (nothing to do when it already shows the address);
 * - the sheet closed by itself (swipe down, the close button): the place is
 *   the main view's page again.
 *
 * For the address sync the pair is one view (`view`), and every change of
 * the place is announced to `subscribe` listeners, so vue-router follows the
 * sheet exactly as it follows the main view.
 */
import { mobileParentChain, sheetGroupOf, type MobileRoute } from './mobile-routes';
import { sameMobileUrl, type RouterSyncView, type ViewBackOptions, type ViewChangeCause } from './router-sync';

/** One navigation stack (the main view's, or a sheet's). */
export interface MobileStack {
  currentUrl(): string | undefined;
  /** Bottom first. */
  history(): string[];
  navigate(url: string, options?: Record<string, unknown>): void;
  /** Back one page, or to `options.to` further down (see `ViewBackOptions`). */
  back(options?: ViewBackOptions): void;
  /** Change the address of the page on top in place (no navigation). */
  updateUrl?(url: string): void;
}

/** What draws the sheets. */
export interface MobileSheetPresenter {
  /** Show the sheet of `group` with `url` on top of the pages `under` it (bottom first). */
  open(group: string, url: string, under: string[]): void;
  /** Start closing the open sheet; call `sheetClosed()` once it is gone. */
  close(): void;
}

export interface MobileStacks {
  /** The pair as the address sync sees it. */
  readonly view: RouterSyncView;
  /**
   * Listen to the place changing; returns the unsubscribe. `move` is
   * 'replace' when the current page's address was rewritten in place
   * (`updateCurrentUrl`), undefined otherwise; `cause` is 'swipe' when the
   * person's swipe back moved the stack on top.
   */
  subscribe(listener: (url: string, move?: 'replace', cause?: ViewChangeCause) => void): () => void;
  /** Go to `url` in whichever stack it belongs. */
  route(url: string, options?: Record<string, unknown>): void;
  /**
   * Back one page in the stack on top (closes a sheet on its root page); with
   * `options.to`, back to that page wherever it is under the top.
   */
  back(options?: ViewBackOptions): void;
  /** Close the open sheet. */
  closeSheet(): void;
  /** The group of the sheet on screen (null: none, or it is closing). */
  readonly sheetGroup: string | null;

  /** Main view navigation hook: true when the address went elsewhere. */
  redirectFromMain(url: string, options: Record<string, unknown>): boolean;
  /** Main view back hook: true when a sheet took it. */
  backFromMain(): boolean;
  /** Sheet navigation hook: true when the address left the sheet's group. */
  redirectFromSheet(url: string, options: Record<string, unknown>): boolean;
  /** Sheet back hook: true on the sheet's root (the sheet closes). */
  backFromSheet(): boolean;

  /** The main view moved to `url` (its route changed); `cause` as in `subscribe`. */
  mainChanged(url: string, cause?: ViewChangeCause): void;
  /** The sheet's view exists. */
  sheetReady(stack: MobileStack): void;
  /** The sheet's view moved to `url`; `cause` as in `subscribe`. */
  sheetChanged(url: string, cause?: ViewChangeCause): void;
  /** The sheet is gone (closed by navigation, a swipe down or its button). */
  sheetClosed(): void;
  /** Opening the app on `url` of a sheet group: build its stack inside the sheet. */
  openDeep(url: string): void;
  /**
   * The page on top, at `from`, changes its address to `to` in place (its
   * query) without being entered again; the change is announced, so the
   * address sync follows. False when `from` is not the page on top (another
   * page is over it) or its stack cannot do it.
   */
  updateCurrentUrl(from: string, to: string): boolean;
}

export interface MobileStacksOptions {
  routes: readonly MobileRoute[];
  main: MobileStack;
  presenter: MobileSheetPresenter;
}

interface SheetState {
  group: string;
  closing: boolean;
  stack: MobileStack | null;
  /** Address on screen before the sheet's view reports its own. */
  url: string;
}

export function createMobileStacks({ routes, main, presenter }: MobileStacksOptions): MobileStacks {
  const listeners = new Set<(url: string, move?: 'replace', cause?: ViewChangeCause) => void>();
  let sheet: SheetState | null = null;

  const groupOf = (url: string) => sheetGroupOf(routes, url);
  const shown = (): SheetState | null => (sheet && !sheet.closing ? sheet : null);
  const sheetUrl = (s: SheetState) => s.stack?.currentUrl() ?? s.url;

  function announce(url: string | undefined, move?: 'replace', cause?: ViewChangeCause): void {
    if (url === undefined) return;
    listeners.forEach(l => l(url, move, cause));
  }

  function open(group: string, url: string, under: string[]): void {
    sheet = { group, closing: false, stack: null, url };
    presenter.open(group, url, under);
    announce(url);
  }

  /** `announceMain`: the place becomes the main view's page (false when a navigation of the main view follows). */
  function closeSheet(announceMain = true): void {
    if (!sheet || sheet.closing) return;
    sheet = { ...sheet, closing: true };
    presenter.close();
    if (announceMain) announce(main.currentUrl());
  }

  function route(url: string, options: Record<string, unknown> = {}): void {
    const group = groupOf(url);
    const s = shown();
    if (group !== undefined) {
      if (s && s.group === group) {
        if (!s.stack) return;
        const history = s.stack.history();
        if (history.length > 1 && sameMobileUrl(history[history.length - 2], url)) s.stack.back();
        else s.stack.navigate(url, options);
        return;
      }
      if (s) {
        // Another group's sheet: it gives way at once.
        sheet = null;
        presenter.close();
      }
      open(group, url, []);
      return;
    }
    if (!s) {
      main.navigate(url, options);
      return;
    }
    closeSheet(false);
    // The main view may already show it (the page the sheet was opened from).
    if (sameMobileUrl(main.currentUrl(), url) && !options.reloadAll) announce(main.currentUrl());
    else main.navigate(url, options);
  }

  const view: RouterSyncView = {
    currentUrl: () => {
      const s = shown();
      return s ? sheetUrl(s) : main.currentUrl();
    },
    previousUrl: () => {
      const s = shown();
      if (!s) {
        const h = main.history();
        return h.length > 1 ? h[h.length - 2] : undefined;
      }
      const h = s.stack?.history() ?? [];
      return h.length > 1 ? h[h.length - 2] : main.currentUrl();
    },
    navigate: (url, mode, moveOptions) => {
      if (mode === 'root') {
        route(url, { reloadAll: true, animate: false });
        return;
      }
      const animation = moveOptions?.animate === false ? { animate: false } : {};
      // A replace swaps the top page of the stack the address lands in. When
      // it leaves the open sheet, the sheet closing is what removes the page
      // being replaced, and the main view's own page stays.
      const s = shown();
      const leavesSheet = s !== null && groupOf(url) !== s.group;
      route(url, { ...(mode === 'replace' && !leavesSheet ? { reloadCurrent: true } : {}), ...animation });
    },
    back: (options) => stacks.back(options),
    history: () => {
      const s = shown();
      if (!s) return main.history();
      // A sheet's pages sit on the main view's: closing it is a back.
      return [...main.history(), ...(s.stack ? s.stack.history() : [s.url])];
    },
  };

  const stacks: MobileStacks = {
    view,
    subscribe(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    route,
    back(options) {
      const s = shown();
      if (!s) {
        main.back(options);
        return;
      }
      const sheetHistory = s.stack?.history() ?? [];
      const to = options?.to;
      const inSheet = to === undefined || sheetHistory.slice(0, -1).some(u => sameMobileUrl(u, to));
      if (sheetHistory.length > 1 && inSheet) {
        s.stack!.back(options);
        return;
      }
      closeSheet();
      // Further down than the sheet: the main view goes back to it as well.
      if (to !== undefined && !sameMobileUrl(main.currentUrl(), to)) main.back(options);
    },
    closeSheet: () => closeSheet(),
    get sheetGroup() {
      return shown()?.group ?? null;
    },

    redirectFromMain(url, options) {
      if (groupOf(url) === undefined && !shown()) return false;
      route(url, options);
      return true;
    },
    backFromMain() {
      if (!shown()) return false;
      stacks.back();
      return true;
    },
    redirectFromSheet(url, options) {
      const s = shown();
      if (s && groupOf(url) === s.group) return false;
      route(url, options);
      return true;
    },
    backFromSheet() {
      const s = shown();
      if (s && (s.stack?.history().length ?? 0) > 1) return false;
      closeSheet();
      return true;
    },

    mainChanged(url, cause) {
      if (!shown()) announce(url, undefined, cause);
    },
    sheetReady(stack) {
      if (sheet) sheet = { ...sheet, stack };
    },
    sheetChanged(url, cause) {
      if (shown()) announce(url, undefined, cause);
    },
    sheetClosed() {
      const wasShown = shown() !== null;
      sheet = null;
      if (wasShown) announce(main.currentUrl());
    },
    updateCurrentUrl(from, to) {
      const s = shown();
      const stack = s ? s.stack : main;
      if (!stack?.updateUrl || !sameMobileUrl(stack.currentUrl(), from)) return false;
      stack.updateUrl(to);
      announce(to, 'replace');
      return true;
    },
    openDeep(url) {
      const group = groupOf(url);
      if (group === undefined) return;
      const under = mobileParentChain(routes, url, { isRoot: () => false, within: u => groupOf(u) === group });
      open(group, url, under);
    },
  };
  return stacks;
}
