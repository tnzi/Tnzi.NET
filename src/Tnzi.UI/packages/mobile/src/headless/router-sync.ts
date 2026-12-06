/**
 * Two routers, one address.
 *
 * The shell's main view keeps its own page stack (that is what gives native
 * transitions and the iOS swipe back), while the app's sign-in pages, guards
 * and `router.push()` calls belong to vue-router. Both stay, and this keeps
 * their addresses in step:
 *
 * - the view navigated (a link, a back swipe): vue-router is told with
 *   `replace`, so the address bar and `useRoute()` follow without growing the
 *   browser history (the view owns back navigation);
 * - vue-router navigated without the view (a page's `router.push`, a guard
 *   sending an expired session somewhere): the view follows. An address one
 *   step back in the view's history goes back; a root address replaces the
 *   whole stack; anything else is pushed.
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
  navigate(url: string, mode: 'root' | 'push' | 'replace'): void;
  /** Go back one page. */
  back(): void;
}

/** The vue-router side (structural: any router with these two methods works). */
export interface RouterSyncRouter {
  currentPath(): string;
  replace(path: string): void;
}

export type ViewChangeOutcome = 'echo' | 'in-step' | 'router-replaced';
export type RouterChangeOutcome = 'echo' | 'in-step' | 'back' | 'root' | 'push' | 'replace';

export interface RouterSync {
  /** The view now shows `url` (call on every route change of the main view). */
  viewChanged(url: string): ViewChangeOutcome;
  /**
   * vue-router settled on `path` (`afterEach` without a failure).
   * `redirectedFrom`: the address the navigation started for, when a guard
   * or a redirect record sent it to `path` instead.
   */
  routerChanged(path: string, redirectedFrom?: string): RouterChangeOutcome;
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

export function createRouterSync(view: RouterSyncView, router: RouterSyncRouter, isRoot: RootMatcher): RouterSync {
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

  function driveView(path: string): RouterChangeOutcome {
    if (same(path, view.currentUrl())) return 'in-step';
    fromRouter = path;
    if (same(path, view.previousUrl())) {
      view.back();
      return 'back';
    }
    const mode = isRoot(path) ? 'root' : 'push';
    view.navigate(path, mode);
    return mode;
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
    viewChanged(url) {
      const expected = fromRouter;
      fromRouter = null;
      if (expected !== null && same(url, expected)) return 'echo';
      unreached = null;
      if (same(url, router.currentPath())) {
        fromView.length = 0;
        return 'in-step';
      }
      fromView.push(url);
      router.replace(url);
      return 'router-replaced';
    },

    routerChanged(path, redirectedFrom) {
      if (takeEcho(path)) {
        unreached = null;
        return 'echo';
      }
      const instead = redirectedFrom !== undefined && fromView.some(url => same(redirectedFrom, url))
        ? redirectedFrom
        : unreached;
      // The router moved on its own (or redirected the view's navigation):
      // whatever else the view asked before is moot.
      fromView.length = 0;
      unreached = null;
      return instead !== null ? replaceView(path, instead) : driveView(path);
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
  afterEach(
    guard: (to: { fullPath: string; redirectedFrom?: { fullPath: string } }, from: unknown, failure?: unknown) => unknown,
  ): () => void;
  /** vue-router's: resolves once the first navigation has settled. */
  isReady?(): Promise<unknown>;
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
  subscribeView: (listener: (url: string) => void) => () => void,
  router: ConnectableRouter,
  isRoot: RootMatcher,
): { sync: RouterSync; disconnect: () => void } {
  const sync = createRouterSync(
    view,
    {
      currentPath: () => router.currentRoute.value.fullPath,
      replace: (path) => {
        const result = router.replace(path);
        // A refused replace resolves with a failure (or rejects); afterEach
        // reports it too, which is where the sync reacts.
        if (result && typeof (result as Promise<unknown>).catch === 'function') {
          (result as Promise<unknown>).catch(() => undefined);
        }
      },
    },
    isRoot,
  );
  const offView = subscribeView(url => sync.viewChanged(url));
  const offRouter = router.afterEach((to, _from, failure) => {
    const redirectedFrom = to.redirectedFrom?.fullPath;
    if (!failure) sync.routerChanged(to.fullPath, redirectedFrom);
    else if (isCancellation(failure)) sync.routerCancelled(to.fullPath, redirectedFrom);
    else sync.routerRefused(to.fullPath, redirectedFrom);
  });
  return {
    sync,
    disconnect: () => {
      offView();
      offRouter();
    },
  };
}
