/**
 * Two routers, one address.
 *
 * The shell's main view keeps its own page stack (that is what gives native
 * transitions and the iOS swipe back), while the app's sign-in pages, guards
 * and `router.push()` calls belong to vue-router. Both stay, and this keeps
 * their addresses in step:
 *
 * - the view navigated (a link, a back swipe): vue-router follows, and the
 *   browser history with it, so the browser's own back (Android's back
 *   button or gesture, Safari's edge swipe) goes to the previous page: a
 *   page pushed onto the view is pushed onto the history, a back of one page
 *   goes back one entry (only when the entry under is that page: after a
 *   deep link or a reload it is not, and the address is replaced instead),
 *   anything else (a root page, a replaced page, a query changed in place)
 *   replaces the entry. A view without `history()`, or a sync with
 *   `historyEntries: false`, replaces every time;
 * - vue-router navigated without the view (a page's `router.push`, a guard
 *   sending an expired session somewhere, the browser's back): the view
 *   follows. An address one step back in the view's history goes back; one
 *   further down goes back to it (the pages under it stay, nothing is
 *   reloaded); a root address replaces the whole stack; anything else is
 *   pushed. A move through the browser history (back or forward) is shown
 *   without a transition: the browser may have shown its own (Safari's edge
 *   swipe slides its snapshot in);
 * - the browser going back once more right after the view's own swipe back (Safari
 *   finishing its edge swipe on the same finger the view's swipe back used)
 *   is undone: the view's page gets its entry again and nothing moves.
 *
 * What vue-router does with a navigation the view asked for:
 *
 * - settled on it: an echo, nothing to do;
 * - a guard redirected it (vue-router reports only the final address, with
 *   `redirectedFrom`): the page the view showed for it is replaced by the
 *   final address (or the view goes back, when that is the page under it),
 *   so the guarded page never stays in the stack under the sign-in page;
 * - a guard refused it: the view returns to where vue-router stayed;
 * - a newer navigation cancelled it: nothing yet, vue-router is on its way
 *   somewhere else. When that navigation settles, the page vue-router never
 *   reached is replaced by it; when it is refused too, the view returns to
 *   where vue-router stayed.
 *
 * Each side skips the echo of what the other side just did, so neither loops.
 * Addresses are compared canonically (`sameMobileUrl`): the view keeps a link
 * as it was written, vue-router re-encodes it, and the two spellings of one
 * address must never read as two navigations.
 * The decision is pure and returned, which is what the unit tests read.
 */

export type RootMatcher = (path: string) => boolean;

/** The view side, as the sync sees it. */
export interface RouterSyncView {
  /** Address of the page the view shows. */
  currentUrl(): string | undefined;
  /** Address one page back in the view's history, if any. */
  previousUrl(): string | undefined;
  /**
   * Show `url`: `root` replaces the whole stack, `push` adds a page,
   * `replace` swaps the page on top for it.
   */
  navigate(url: string, mode: 'root' | 'push' | 'replace', options?: ViewMoveOptions): void;
  /**
   * Go back one page, or with `to` back to that page further down the history
   * (the pages over it go, the ones under it stay).
   */
  back(options?: ViewBackOptions): void;
  /**
   * The pages of the place, bottom first. Optional: with it, the sync tells
   * a push and a back of the view from a replace (see `historyEntries`).
   */
  history?(): string[];
}

/** How the view shows a move the sync asks for. */
export interface ViewMoveOptions {
  /** Show the transition (default true). False after the browser moved through its history. */
  animate?: boolean;
}

export interface ViewBackOptions extends ViewMoveOptions {
  /**
   * The page to go back to. When the view is already there by the time the
   * back runs (its own swipe back finished first), the back is dropped.
   */
  to?: string;
}

/** What moved the view, when it matters to the browser history: the person's swipe back. */
export type ViewChangeCause = 'swipe';

/** A move through the browser history, as vue-router's history listener reports it. */
export type HistoryTraversal = 'back' | 'forward';

/** The vue-router side (structural: any router with these two methods works). */
export interface RouterSyncRouter {
  currentPath(): string;
  replace(path: string): void;
  /** Add a history entry for `path`. Without it, a push of the view replaces. */
  push?(path: string): void;
  /** Go back one history entry. Without it, a back of the view replaces. */
  back?(): void;
  /**
   * The address of the history entry under the current one, when the
   * history knows it (vue-router's web history keeps it as `state.back`);
   * `null` / `undefined` when it does not say.
   */
  previousPath?(): string | null | undefined;
}

/** How the view moved, read from its history before and after. */
export type ViewMove = 'push' | 'back' | 'replace';

/** The same page twice in a row is one page (the engine's history repeats its first page after it starts). */
function collapseRepeats(history: readonly string[]): string[] {
  return history.filter((url, i) => i === 0 || !sameMobileUrl(url, history[i - 1]));
}

/**
 * `after` is `before` with one page added (`push`), one taken away (`back`),
 * or anything else (`replace`). The same page twice in a row counts once.
 */
export function viewMoveOf(beforeHistory: readonly string[], afterHistory: readonly string[]): ViewMove {
  const before = collapseRepeats(beforeHistory);
  const after = collapseRepeats(afterHistory);
  const prefix = (short: readonly string[], long: readonly string[]) => short.every((url, i) => sameMobileUrl(url, long[i]));
  if (after.length === before.length + 1 && prefix(before, after)) return 'push';
  if (after.length === before.length - 1 && after.length > 0 && prefix(after, before)) return 'back';
  return 'replace';
}

export interface RouterSyncOptions {
  /**
   * Pushes of the view add a browser history entry and backs go back one
   * (default true). False: every change replaces the entry, so the browser
   * history never grows and the browser's back leaves the app.
   */
  historyEntries?: boolean;
}

export type ViewChangeOutcome = 'echo' | 'in-step' | 'router-replaced' | 'router-pushed' | 'router-back';
export type RouterChangeOutcome = 'echo' | 'in-step' | 'back' | 'root' | 'push' | 'replace' | 'kept';

export interface RouterSync {
  /**
   * The view now shows `url` (call on every route change of the main view).
   * `move`: what the view did, when the caller knows better than the view's
   * history can tell (an address rewritten in place is a replace).
   * `cause`: 'swipe' when the person's swipe back moved the view (the browser
   * may finish an edge swipe of its own on the same finger).
   */
  viewChanged(url: string, move?: ViewMove, cause?: ViewChangeCause): ViewChangeOutcome;
  /**
   * vue-router settled on `path` (`afterEach` without a failure).
   * `redirectedFrom`: the address the navigation started for, when a guard
   * or a redirect record sent it to `path` instead.
   * `traversal`: the change came from moving through the browser history
   * (its back or forward, `router.back()` included).
   */
  routerChanged(path: string, redirectedFrom?: string, traversal?: HistoryTraversal): RouterChangeOutcome;
  /**
   * vue-router refused a navigation (`afterEach` with an aborted or
   * duplicated failure, `redirectedFrom` as above). When it was one the view
   * asked for, the view is brought back to where the router stayed.
   */
  routerRefused(path: string, redirectedFrom?: string): RouterChangeOutcome | 'ignored';
  /**
   * vue-router dropped a navigation for a newer one (`afterEach` with a
   * cancelled failure). Nothing moves now: the newer navigation decides
   * where the view goes when it settles or is refused.
   */
  routerCancelled(path: string, redirectedFrom?: string): 'ignored';
}

/** `/a/` and `/a` are one address; `/` stays `/`. */
export function normalizeMobilePath(path: string | undefined): string | undefined {
  if (path === undefined) return undefined;
  if (path.length > 1 && path.endsWith('/') && !path.includes('?')) return path.slice(0, -1);
  return path;
}

function decodeSafe(text: string): string {
  try {
    return decodeURIComponent(text);
  } catch {
    return text;
  }
}

/** The path part of an address, each segment decoded (`%E6%96%87` and `文` are one segment). */
export function decodeMobilePath(path: string): string {
  const bare = normalizeMobilePath(path) ?? path;
  return bare.split('/').map(decodeSafe).join('/');
}

/**
 * One spelling for every way of writing the same address.
 *
 * The view keeps the address as the link wrote it, vue-router as it encodes
 * it: `?in=tan%40x.com&id=a%2Fb%3D%3D` and `?in=tan@x.com&id=a/b==` name the
 * same page. The canonical form decodes each path segment, parses the query
 * as `URLSearchParams` does (`+` is a space, as in vue-router), sorts the
 * parameters by name (keeping the order of repeated ones), drops a trailing
 * slash and encodes everything again one way. Two addresses are the same
 * address exactly when their canonical forms are equal.
 */
export function canonicalMobileUrl(url: string): string {
  const hashAt = url.indexOf('#');
  const beforeHash = hashAt >= 0 ? url.slice(0, hashAt) : url;
  const hash = hashAt >= 0 ? decodeSafe(url.slice(hashAt + 1)) : '';
  const queryAt = beforeHash.indexOf('?');
  const path = queryAt >= 0 ? beforeHash.slice(0, queryAt) : beforeHash;
  const query = queryAt >= 0 ? beforeHash.slice(queryAt + 1) : '';

  const bare = normalizeMobilePath(path || '/') ?? '/';
  const canonicalPath = bare.split('/').map(seg => encodeURIComponent(decodeSafe(seg))).join('/');

  const params = Array.from(new URLSearchParams(query).entries())
    .map(([key, value], index) => ({ key, value, index }))
    .sort((a, b) => (a.key < b.key ? -1 : a.key > b.key ? 1 : a.index - b.index));
  const canonicalQuery = params.map(p => `${encodeURIComponent(p.key)}=${encodeURIComponent(p.value)}`).join('&');

  return `${canonicalPath}${canonicalQuery ? `?${canonicalQuery}` : ''}${hash ? `#${encodeURIComponent(hash)}` : ''}`;
}

/** The two addresses name the same path with the same query parameters (decoded). */
export function sameMobileUrl(a: string | undefined | null, b: string | undefined | null): boolean {
  if (a === undefined || a === null || b === undefined || b === null) return false;
  return a === b || canonicalMobileUrl(a) === canonicalMobileUrl(b);
}

const same = sameMobileUrl;

/**
 * How long after the view's own back a browser back counts as the same
 * gesture going one entry too far (Safari's edge swipe and the view's swipe
 * back both finishing on one finger: each moves its own animation, so the
 * second lands a few hundred milliseconds after the first).
 */
const SAME_GESTURE_MS = 1000;

export function createRouterSync(view: RouterSyncView, router: RouterSyncRouter, isRoot: RootMatcher, options: RouterSyncOptions = {}): RouterSync {
  const entries = options.historyEntries !== false && typeof view.history === 'function';
  /** The view's history at its last change (to tell its next move). */
  let lastHistory: string[] = entries ? view.history!() : [];
  /**
   * The addresses under the history entries this sync pushed, innermost
   * last: a back of the view goes back an entry only onto one of these.
   */
  const below: string[] = [];
  /** When the view's own swipe back last moved the history back an entry. */
  let ownBackAt = Number.NEGATIVE_INFINITY;

  function viewMove(hint: ViewMove | undefined): ViewMove {
    if (!entries) return 'replace';
    const now = view.history!();
    const move = hint ?? viewMoveOf(lastHistory, now);
    lastHistory = now;
    return move;
  }

  /** The entry under the current one is `url`, as far as the sync and the history know. */
  function entryUnderIs(url: string): boolean {
    if (below.length === 0 || !same(below[below.length - 1], url)) return false;
    const known = router.previousPath?.();
    return known === null || known === undefined || same(known, url);
  }
  /**
   * What the view told the router and the router has not settled on yet,
   * oldest first. vue-router settles asynchronously, so a second tap can
   * reach the view before the first address comes back: each of them is an
   * echo when it comes back, and one the router abandoned for a later one is
   * not a navigation of its own.
   */
  const fromView: string[] = [];
  /** What the router last told the view; the view's next change to it is an echo. */
  let fromRouter: string | null = null;
  /**
   * A page the view shows for a navigation vue-router cancelled: the router
   * never reached it, so whatever it settles on next takes its place.
   */
  let unreached: string | null = null;

  function takeEcho(path: string): boolean {
    const at = fromView.findIndex(url => same(path, url));
    if (at < 0) return false;
    fromView.splice(0, at + 1);
    return true;
  }

  /** Drop the view's own `url` from the pending ones; false when it is not one. */
  function takeOwn(url: string | undefined): boolean {
    if (url === undefined) return false;
    const at = fromView.findIndex(own => same(url, own));
    if (at < 0) return false;
    fromView.splice(at, 1);
    return true;
  }

  /** Where `path` sits in the view's history below the page under the current one (-1: not there). */
  function deeperIndex(path: string): number {
    const history = view.history?.() ?? [];
    for (let i = history.length - 3; i >= 0; i -= 1) {
      if (same(history[i], path)) return i;
    }
    return -1;
  }

  function driveView(path: string, traversal?: HistoryTraversal): RouterChangeOutcome {
    if (same(path, view.currentUrl())) return 'in-step';
    fromRouter = path;
    const animate = traversal === undefined;
    if (same(path, view.previousUrl())) {
      // The browser's back (or a page's `router.back()`): the entry under is gone with it.
      if (below.length > 0 && same(below[below.length - 1], path)) below.pop();
      view.back({ to: path, animate });
      return 'back';
    }
    const at = deeperIndex(path);
    if (at >= 0) {
      // Several entries back at once: the pages under the one it lands on stay.
      const steps = (view.history?.().length ?? 0) - 1 - at;
      below.splice(Math.max(0, below.length - steps));
      view.back({ to: path, animate: false });
      return 'back';
    }
    const mode = isRoot(path) ? 'root' : 'push';
    if (mode === 'root') below.length = 0;
    else {
      // A page's `router.push`: the history has an entry for the page it left.
      const current = view.currentUrl();
      if (current !== undefined) below.push(current);
    }
    view.navigate(path, mode, { animate });
    return mode;
  }

  /**
   * The browser went back from the view's page right after the view's own
   * swipe back: one gesture, two backs. The view's page gets its entry again.
   */
  function keepAfterOwnBack(path: string, traversal: HistoryTraversal | undefined): boolean {
    if (traversal !== 'back' || !router.push || Date.now() - ownBackAt > SAME_GESTURE_MS) return false;
    const current = view.currentUrl();
    if (current === undefined || same(path, current)) return false;
    ownBackAt = Number.NEGATIVE_INFINITY;
    fromView.push(current);
    router.push(current);
    return true;
  }

  /** The view shows `instead`, which the router did not accept: `path` takes its place. */
  function replaceView(path: string, instead: string): RouterChangeOutcome {
    if (!same(instead, view.currentUrl()) || isRoot(path) || same(path, view.previousUrl())) return driveView(path);
    if (same(path, view.currentUrl())) return 'in-step';
    fromRouter = path;
    view.navigate(path, 'replace');
    return 'replace';
  }

  return {
    viewChanged(url, hint, cause) {
      const move = viewMove(hint);
      const expected = fromRouter;
      fromRouter = null;
      if (expected !== null && same(url, expected)) return 'echo';
      unreached = null;
      if (same(url, router.currentPath())) {
        // The browser got there first (Safari's back landed before the view's swipe back finished).
        if (move === 'back' && below.length > 0 && same(below[below.length - 1], url)) below.pop();
        fromView.length = 0;
        return 'in-step';
      }
      const from = router.currentPath();
      fromView.push(url);
      if (move === 'push' && router.push) {
        below.push(from);
        router.push(url);
        return 'router-pushed';
      }
      if (move === 'back' && router.back && entryUnderIs(url)) {
        below.pop();
        ownBackAt = cause === 'swipe' ? Date.now() : Number.NEGATIVE_INFINITY;
        router.back();
        return 'router-back';
      }
      // The entries this sync pushed no longer line up with the view.
      if (move === 'back' || isRoot(url)) below.length = 0;
      router.replace(url);
      return 'router-replaced';
    },

    routerChanged(path, redirectedFrom, traversal) {
      if (takeEcho(path)) {
        unreached = null;
        return 'echo';
      }
      if (fromView.length === 0 && unreached === null && keepAfterOwnBack(path, traversal)) return 'kept';
      const instead = redirectedFrom !== undefined && fromView.some(url => same(redirectedFrom, url))
        ? redirectedFrom
        : unreached;
      // The router moved on its own (or redirected the view's navigation):
      // whatever else the view asked before is moot.
      fromView.length = 0;
      unreached = null;
      return instead !== null ? replaceView(path, instead) : driveView(path, traversal);
    },

    routerRefused(path, redirectedFrom) {
      const own = takeOwn(redirectedFrom) || takeOwn(path);
      if (!own && unreached === null) return 'ignored';
      // A later address of the view's is still on its way: the router
      // dropped this one for it (a superseded navigation), nothing to undo.
      if (fromView.length > 0) return 'ignored';
      unreached = null;
      return driveView(router.currentPath());
    },

    routerCancelled(path, redirectedFrom) {
      const own = takeOwn(redirectedFrom) || takeOwn(path);
      if (own && fromView.length === 0) unreached = view.currentUrl() ?? null;
      return 'ignored';
    },
  };
}

/**
 * Root matcher from a list of patterns. A pattern is an exact path (`/`,
 * `/chats`), a prefix ending in `/*` (`/tabs/*`), or a RegExp. The query and
 * hash are ignored.
 */
export function matchRootPaths(patterns: ReadonlyArray<string | RegExp>): RootMatcher {
  return (path) => {
    const bare = decodeMobilePath(path.split(/[?#]/)[0] ?? path);
    return patterns.some((p) => {
      if (p instanceof RegExp) return p.test(bare);
      if (p.endsWith('/*')) {
        const base = p.slice(0, -2);
        return bare === base || bare.startsWith(`${base}/`);
      }
      return decodeMobilePath(p) === bare;
    });
  };
}

/** vue-router's shape as `connectRouterSync` uses it (structural). */
export interface ConnectableRouter {
  currentRoute: { value: { fullPath: string } };
  replace(path: string): unknown;
  /** vue-router's: with `back`, the view's pushes and backs move the browser history too. */
  push?(path: string): unknown;
  back?(): unknown;
  /**
   * vue-router's: `history.state.back` says which address the entry under the
   * current one has; `history.listen` tells a move through the browser history.
   */
  options?: {
    history?: {
      state?: unknown;
      listen?(callback: (to: string, from: string, info: { direction?: unknown }) => void): () => void;
    };
  };
  afterEach(
    guard: (to: { fullPath: string; redirectedFrom?: { fullPath: string } }, from: unknown, failure?: unknown) => unknown,
  ): () => void;
  /** vue-router's: resolves once the first navigation has settled. */
  isReady?(): Promise<unknown>;
}

/**
 * Which way a `popstate` went. vue-router tells it from the position it keeps
 * in each entry's state; where that is missing (another script stamped the
 * first entry's state before vue-router started, so it never wrote its own)
 * the entry landed on still names its neighbours: its `forward` is the
 * address left by a back, its `back` the one left by a forward.
 */
export function traversalOf(direction: unknown, from: string, state: unknown): HistoryTraversal | undefined {
  if (direction === 'back' || direction === 'forward') return direction;
  const landed = state as { back?: unknown; forward?: unknown } | null | undefined;
  if (typeof landed?.forward === 'string' && same(landed.forward, from)) return 'back';
  if (typeof landed?.back === 'string' && same(landed.back, from)) return 'forward';
  return undefined;
}

/** vue-router's `NavigationFailureType.cancelled`: a newer navigation took over. */
const NAVIGATION_CANCELLED = 8;

function isCancellation(failure: unknown): boolean {
  return typeof failure === 'object' && failure !== null && (failure as { type?: unknown }).type === NAVIGATION_CANCELLED;
}

/**
 * Wire a sync between a view and a vue-router: `subscribeView` registers a
 * listener for the view's route changes and returns its unsubscribe. Returns
 * the function that disconnects both sides.
 */
export function connectRouterSync(
  view: RouterSyncView,
  subscribeView: (listener: (url: string, move?: ViewMove, cause?: ViewChangeCause) => void) => () => void,
  router: ConnectableRouter,
  isRoot: RootMatcher,
  options: RouterSyncOptions = {},
): { sync: RouterSync; disconnect: () => void } {
  // A refused navigation resolves with a failure (or rejects); afterEach
  // reports it too, which is where the sync reacts.
  const quiet = (result: unknown) => {
    if (result && typeof (result as Promise<unknown>).catch === 'function') {
      (result as Promise<unknown>).catch(() => undefined);
    }
  };
  const history = router.options?.history;
  const sync = createRouterSync(
    view,
    {
      currentPath: () => router.currentRoute.value.fullPath,
      replace: path => quiet(router.replace(path)),
      ...(typeof router.push === 'function' ? { push: (path: string) => quiet(router.push!(path)) } : {}),
      ...(typeof router.back === 'function' ? { back: () => router.back!() } : {}),
      previousPath: () => {
        const back = (history?.state as { back?: unknown } | undefined)?.back;
        return typeof back === 'string' ? back : null;
      },
    },
    isRoot,
    options,
  );
  const offView = subscribeView((url, move, cause) => sync.viewChanged(url, move, cause));
  // The history's listener runs on `popstate`, before the navigation it starts settles.
  let traversal: HistoryTraversal | undefined;
  const offHistory = typeof history?.listen === 'function'
    ? history.listen((_to, from, info) => {
      traversal = traversalOf(info?.direction, from, history.state)
    })
    : () => undefined;
  const offRouter = router.afterEach((to, _from, failure) => {
    const redirectedFrom = to.redirectedFrom?.fullPath;
    const moved = traversal;
    traversal = undefined;
    if (!failure) sync.routerChanged(to.fullPath, redirectedFrom, moved);
    else if (isCancellation(failure)) sync.routerCancelled(to.fullPath, redirectedFrom);
    else sync.routerRefused(to.fullPath, redirectedFrom);
  });
  return {
    sync,
    disconnect: () => {
      offView();
      offRouter();
      offHistory();
    },
  };
}
