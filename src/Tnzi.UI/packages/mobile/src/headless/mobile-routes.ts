/**
 * Routes of the shell's main view, and the route of the page a component is in.
 *
 * A page component is given either directly (`component`) or as a loader
 * (`load: () => import('./Page.vue')`). Loaders are what lazy pages must use:
 * the view needs the page's root element in the DOM the moment it mounts the
 * page, and a Vue `defineAsyncComponent` wrapper renders nothing until its
 * chunk arrives, so the view finds no page. A `defineAsyncComponent` passed as
 * `component` is unwrapped into a loader for that reason.
 *
 * `root` marks the pages that start a stack (a tab, the home list): when
 * vue-router lands on one of them, the stack is replaced instead of pushed,
 * and the drawer's swipe is on there (see `panelSwipeEnabled`).
 */
import { inject, provide, type Component, type InjectionKey } from 'vue';
import { decodeMobilePath, sameMobileUrl } from './router-sync';

export type MobilePageLoader = () => Promise<Component | { default: Component }>;

export interface MobileRoute {
  /** Path pattern, `/chats/:id` style. */
  path: string;
  name?: string;
  component?: Component;
  load?: MobilePageLoader;
  /** Starts a stack (replaces the view's history when navigated to from vue-router). */
  root?: boolean;
  /**
   * Props for the page component, as in vue-router: `true` passes the route
   * params, an object passes fixed props (one page component serving several
   * root addresses), a function computes them from the page's route.
   */
  props?: MobileRouteProps;
  /**
   * The address that belongs under this page: what its back goes to when the
   * page is opened directly (a reload, a link from a notification), so it
   * does not land on the home page. A string (`'/books'`) or a function of
   * the page's route (`route => `/books/${route.params.book}``); `undefined`
   * from the function means none. Followed upwards (the parent's own
   * `parent`) until a root page; a chain that ends elsewhere gets the view's
   * home under it.
   */
  parent?: MobileParent;
  /**
   * Present the page in a sheet with a navigation stack of its own (an iOS
   * page sheet: it slides up over the current page, which sinks back, pages
   * inside push and pop with back and the edge swipe, and a swipe down or the
   * close button returns to the page underneath). Routes with the same name
   * share one sheet: navigating to any of them opens it with that page as its
   * root, navigating to another of them inside it pushes, and navigating to an
   * address outside the group closes it.
   */
  sheet?: string;
  /**
   * The page's title before the page has been shown: the back link of the
   * page above it reads it when the page under it was never rendered (a deep
   * link builds the stack without mounting the pages underneath). A page
   * that is on the stack tells its own title (`TMobilePage`'s `title`).
   */
  title?: string | ((route: MobileRouteInfo) => string | undefined | null);
}

export type MobileParent = string | ((route: MobileRouteInfo) => string | undefined | null);

export type MobileRouteProps =
  | boolean
  | Readonly<Record<string, unknown>>
  | ((route: MobileRouteInfo) => Record<string, unknown>);

/** The props a route gives its page component. */
export function resolveRouteProps(props: MobileRouteProps | undefined, route: MobileRouteInfo): Record<string, unknown> {
  if (props === true) return { ...route.params };
  if (typeof props === 'function') return { ...props(route) };
  if (props && typeof props === 'object') return { ...props };
  return {};
}

/** The route of one page in the stack (not the router's current one). */
export interface MobileRouteInfo {
  url: string;
  path: string;
  name: string | undefined;
  params: Readonly<Record<string, string>>;
  query: Readonly<Record<string, string>>;
}

export const MOBILE_ROUTE_KEY: InjectionKey<MobileRouteInfo> = Symbol('tnzi-mobile-route');

export function provideMobileRoute(route: MobileRouteInfo): void {
  provide(MOBILE_ROUTE_KEY, route);
}

/**
 * The route of the page this component is in. Unlike vue-router's
 * `useRoute()`, which follows the address bar, this stays the page's own
 * route while other pages are pushed over it.
 */
export function useMobileRoute(): MobileRouteInfo | null {
  return inject(MOBILE_ROUTE_KEY, null);
}

/** Root matcher built from the routes' `root` flags (the pattern's static prefix is matched). */
export function rootMatcherFromRoutes(routes: readonly MobileRoute[]): (path: string) => boolean {
  const patterns = routes.filter(r => r.root).map(r => compilePattern(r.path).re);
  return (path) => {
    const bare = decodeMobilePath(path.split(/[?#]/)[0] ?? path);
    return patterns.some(re => re.test(bare));
  };
}

interface CompiledPattern {
  re: RegExp;
  /** Param names, in the order of the named groups `p0`, `p1`... */
  names: string[];
}

const compiled = new Map<string, CompiledPattern>();

/** `:name`, `:name(regex)`, each with an optional `?`, `*` or `+` (vue-router's syntax). */
const PARAM_SEGMENT = /^:([A-Za-z_$][\w$]*)(?:\((.*)\))?([?*+])?$/;

/**
 * A route path as a RegExp over a decoded path. Each segment matches with
 * its leading slash, so an optional or repeated param can take its slash
 * with it:
 *
 * - `:id` one segment; `:id(\\d+)` one segment matching the regex;
 * - `:id?` an optional segment; `:parts+` one or more segments, `:parts*`
 *   zero or more (the param is the segments joined with `/`);
 * - `:path(.*)` (or `:path(.*)*`) the rest of the address, slashes and all:
 *   `/library/drive/:path(.*)` matches `/library/drive/a/b` with
 *   `path = 'a/b'`;
 * - `*` or `(.*)` alone: anything from there on, unnamed.
 */
function compilePattern(pattern: string): CompiledPattern {
  const known = compiled.get(pattern);
  if (known) return known;
  const names: string[] = [];
  const pieces = pattern
    .replace(/\/$/, '')
    .split('/')
    .filter((seg, i) => i > 0 || seg !== '')
    .map((seg) => {
      const param = PARAM_SEGMENT.exec(seg);
      if (param) {
        const group = `p${names.length}`;
        names.push(param[1]!);
        const body = param[2] ?? '[^/]+';
        // A custom regex may hold groups of its own: they must not count.
        const inner = body.replace(/\\.|\((?!\?)/g, m => (m === '(' ? '(?:' : m));
        switch (param[3]) {
          case '?': return `(?:/(?<${group}>${inner}))?`;
          case '+': return `/(?<${group}>${inner}(?:/${inner})*)`;
          case '*': return `(?:/(?<${group}>${inner}(?:/${inner})*))?`;
          default: return `/(?<${group}>${inner})`;
        }
      }
      if (seg === '*' || seg === '(.*)') return '/.*';
      return `/${decodeMobilePath(seg).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`;
    })
    .join('');
  const result = { re: new RegExp(`^${pieces}/?$`), names };
  compiled.set(pattern, result);
  return result;
}

function parseQuery(query: string): Record<string, string> {
  const out: Record<string, string> = {};
  new URLSearchParams(query).forEach((value, key) => {
    if (!(key in out)) out[key] = value;
  });
  return out;
}

/** The route an address opens, with the address's params and query, or `null`. */
export function matchMobileRoute(routes: readonly MobileRoute[], url: string): { route: MobileRoute; info: MobileRouteInfo } | null {
  const [beforeHash = ''] = url.split('#');
  const queryAt = beforeHash.indexOf('?');
  const rawPath = queryAt >= 0 ? beforeHash.slice(0, queryAt) : beforeHash;
  const path = decodeMobilePath(rawPath || '/');
  for (const route of routes) {
    const { re, names } = compilePattern(route.path);
    const m = re.exec(path);
    if (!m) continue;
    const params: Record<string, string> = {};
    names.forEach((name, i) => {
      params[name] = m.groups?.[`p${i}`] ?? '';
    });
    return {
      route,
      info: { url, path: rawPath || '/', name: route.name, params, query: parseQuery(queryAt >= 0 ? beforeHash.slice(queryAt + 1) : '') },
    };
  }
  return null;
}

/** The parent address a route names for `url` (see `MobileRoute.parent`). */
export function parentOf(routes: readonly MobileRoute[], url: string): string | undefined {
  const match = matchMobileRoute(routes, url);
  const parent = match?.route.parent;
  if (!match || parent === undefined) return undefined;
  const resolved = typeof parent === 'function' ? parent(match.info) : parent;
  return resolved ?? undefined;
}

export interface ParentChainOptions {
  /** Addresses that start a stack: the chain stops at one. */
  isRoot(url: string): boolean;
  /** Put under a chain that does not end at a root page (omit for none). */
  home?: string;
  /** Only follow parents that pass (a sheet's chain stays inside its group). */
  within?(url: string): boolean;
  /** Longest chain (guards against a cycle in the routes). Default 12. */
  limit?: number;
}

/**
 * The addresses that belong under `url`, bottom first (`url` itself not
 * included): what a deep link to `url` builds so that back walks its own way
 * up instead of landing on the home page.
 */
export function mobileParentChain(routes: readonly MobileRoute[], url: string, options: ParentChainOptions): string[] {
  const chain: string[] = [];
  const limit = options.limit ?? 12;
  let current = url;
  while (chain.length < limit && !options.isRoot(current)) {
    const parent = parentOf(routes, current);
    if (!parent || sameMobileUrl(parent, url) || chain.some(u => sameMobileUrl(u, parent))) break;
    if (options.within && !options.within(parent)) break;
    chain.unshift(parent);
    current = parent;
  }
  const bottom = chain[0] ?? url;
  const home = options.home;
  if (home !== undefined && !options.isRoot(bottom) && !sameMobileUrl(bottom, home) && !sameMobileUrl(url, home)) {
    chain.unshift(home);
  }
  return chain;
}

/** The sheet group an address opens in (`MobileRoute.sheet`), if any. */
export function sheetGroupOf(routes: readonly MobileRoute[], url: string): string | undefined {
  return matchMobileRoute(routes, url)?.route.sheet;
}

interface AsyncWrapper {
  __asyncLoader?: () => Promise<Component>;
}

/** The loader of a route, unwrapping a `defineAsyncComponent` passed as `component`. */
export function routeLoader(route: MobileRoute): MobilePageLoader | undefined {
  if (route.load) return route.load;
  const loader = (route.component as AsyncWrapper | undefined)?.__asyncLoader;
  return loader ? () => loader() : undefined;
}

/** The title a route gives `url` before its page is shown (`MobileRoute.title`). */
export function routeTitleOf(routes: readonly MobileRoute[], url: string): string | undefined {
  const match = matchMobileRoute(routes, url);
  const title = match?.route.title;
  if (typeof title === 'function') return title(match!.info) ?? undefined;
  return title ?? undefined;
}
