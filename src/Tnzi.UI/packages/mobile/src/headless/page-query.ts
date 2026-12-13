/**
 * `useMobilePageQuery()` - a page reads and changes the query of its own
 * address in place: a root page's segmented control or filter written into
 * the address (`/orders?status=open`), so a reload, a shared link and the back
 * of the page above come back to the same choice.
 *
 * Changing it does not enter the page again: the page stays as it is (no
 * reload, no transition, no re-entry hooks), the view's history and the
 * address bar take the new address, and vue-router's `useRoute()` follows. A
 * `router.replace` with a new query would instead show the page again (a
 * root page) or push it.
 *
 * Only the page on top of its stack can do this; while another page is over
 * it, `setQuery` returns false and changes nothing. Route props computed from
 * the address (`MobileRoute.props`) are not recomputed: read the value from
 * `query`.
 */
import { computed, type ComputedRef } from 'vue';
import { useMobileRoute } from './mobile-routes';
import { useMobileView } from './mobile-shell';

export type MobileQueryPatch = Readonly<Record<string, string | number | boolean | null | undefined>>;

export interface UseMobilePageQueryReturn {
  /** The page's query now. */
  readonly query: ComputedRef<Readonly<Record<string, string>>>;
  /**
   * Merge `patch` into the query (`null` / `undefined` removes a key) and put
   * the result in the address in place. False when nothing changed or the
   * page is not on top.
   */
  setQuery(patch: MobileQueryPatch): boolean;
}

/** `url` with its query replaced by `query` (keys in the order given). */
export function urlWithQuery(url: string, query: Readonly<Record<string, string>>): string {
  const hashAt = url.indexOf('#');
  const hash = hashAt >= 0 ? url.slice(hashAt) : '';
  const beforeHash = hashAt >= 0 ? url.slice(0, hashAt) : url;
  const path = beforeHash.split('?')[0] ?? beforeHash;
  const search = new URLSearchParams(Object.entries(query)).toString();
  return `${path}${search ? `?${search}` : ''}${hash}`;
}

/** `query` with `patch` applied, as a new object. */
export function patchQuery(
  query: Readonly<Record<string, string>>,
  patch: MobileQueryPatch,
): Record<string, string> {
  const next: Record<string, string> = { ...query };
  for (const [key, value] of Object.entries(patch)) {
    if (value === null || value === undefined) delete next[key];
    else next[key] = String(value);
  }
  return next;
}

function sameQuery(a: Readonly<Record<string, string>>, b: Readonly<Record<string, string>>): boolean {
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every((k) => b[k] === a[k]);
}

export function useMobilePageQuery(): UseMobilePageQueryReturn {
  const route = useMobileRoute();
  const view = useMobileView();
  const query = computed(() => route?.query ?? {});

  function setQuery(patch: MobileQueryPatch): boolean {
    if (!route || !view?.replaceUrl) return false;
    const next = patchQuery(route.query, patch);
    if (sameQuery(next, route.query)) return false;
    const from = route.url;
    const to = urlWithQuery(from, next);
    if (!view.replaceUrl(from, to)) return false;
    // The page's route info is reactive (engine/routes.ts): readers follow.
    const info = route as { url: string; query: Readonly<Record<string, string>> };
    info.url = to;
    info.query = next;
    return true;
  }

  return { query, setQuery };
}
