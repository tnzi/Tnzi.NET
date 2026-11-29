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
  /** Show `url`: `root` replaces the whole stack, `push` adds a page. */
  navigate(url: string, mode: 'root' | 'push'): void;
  /** Go back one page. */
  back(): void;
}

/** The vue-router side (structural: any router with these two methods works). */
export interface RouterSyncRouter {
  currentPath(): string;
  replace(path: string): void;
}

export type ViewChangeOutcome = 'echo' | 'in-step' | 'router-replaced';
export type RouterChangeOutcome = 'echo' | 'in-step' | 'back' | 'root' | 'push';

export interface RouterSync {
  /** The view now shows `url` (call on every route change of the main view). */
  viewChanged(url: string): ViewChangeOutcome;
  /** vue-router settled on `path` (call from `router.afterEach`). */
  routerChanged(path: string): RouterChangeOutcome;
  /**
   * vue-router refused or redirected a navigation (`afterEach` with a
   * failure). When it was one the view asked for, the view is brought back
   * to where the router stayed.
   */
  routerRefused(path: string): RouterChangeOutcome | 'ignored';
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

  function takeEcho(path: string): boolean {
    const at = fromView.findIndex(url => same(path, url));
    if (at < 0) return false;
    fromView.splice(0, at + 1);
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

  return {
    viewChanged(url) {
      const expected = fromRouter;
      fromRouter = null;
      if (expected !== null && same(url, expected)) return 'echo';
      if (same(url, router.currentPath())) {
        fromView.length = 0;
        return 'in-step';
      }
      fromView.push(url);
      router.replace(url);
      return 'router-replaced';
    },

    routerChanged(path) {
      if (takeEcho(path)) return 'echo';
      // The router moved on its own: whatever the view asked before is moot.
      fromView.length = 0;
      return driveView(path);
    },

    routerRefused(path) {
      const at = fromView.findIndex(url => same(path, url));
      if (at < 0) return 'ignored';
      fromView.splice(at, 1);
      // A later address of the view's is still on its way: the router
      // dropped this one for it (a superseded navigation), nothing to undo.
      if (fromView.length > 0) return 'ignored';
      return driveView(router.currentPath());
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
  afterEach(guard: (to: { fullPath: string }, from: unknown, failure?: unknown) => unknown): () => void;
  /** vue-router's: resolves once the first navigation has settled. */
  isReady?(): Promise<unknown>;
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
    if (failure) sync.routerRefused(to.fullPath);
    else sync.routerChanged(to.fullPath);
  });
  return {
    sync,
    disconnect: () => {
      offView();
      offRouter();
    },
  };
}
