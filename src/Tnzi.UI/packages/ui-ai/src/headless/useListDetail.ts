/**
 * A list and the detail of one of its items, through the address.
 *
 *   const detail = useListDetail({ router })           // ?item=<id>
 *   detail.selectedId.value                            // the open item, or null
 *   detail.open(id)                                    // push ?item=<id>
 *   detail.close()                                     // back to the list
 *
 * Opening pushes a history entry, so the browser's back (and a phone's back
 * gesture) returns to the list, and a copied address opens the detail
 * directly. `close()` (the page's back button) goes back in history when the
 * detail was opened from the list in this visit; when the page was opened on
 * the detail (a shared link, a reload) there is no list behind it, so it
 * replaces the address with the list's instead of leaving the app.
 *
 * With vue-router pass `router` (`useRouter()`): the parameter is a query
 * parameter of the current route. Without it the browser history is used
 * directly. Other query parameters (a filter, a search) are kept.
 */
import { computed, onBeforeUnmount, ref, type ComputedRef } from 'vue';

/** The part of a vue-router `Router` this needs. */
export interface ListDetailRouter {
  readonly currentRoute: { readonly value: { readonly query: Record<string, unknown> } };
  push(to: { query: Record<string, never> }): Promise<unknown>;
  replace(to: { query: Record<string, never> }): Promise<unknown>;
  back(): void;
}

export interface UseListDetailOptions {
  /** The query parameter that holds the open item's id. Default `item`. */
  param?: string;
  router?: ListDetailRouter;
}

export interface ListDetail {
  selectedId: ComputedRef<string | null>;
  open(id: string): void;
  close(): void;
}

function firstString(value: unknown): string | null {
  const one = Array.isArray(value) ? value[0] : value;
  return typeof one === 'string' && one !== '' ? one : null;
}

export function useListDetail(options: UseListDetailOptions = {}): ListDetail {
  const param = options.param ?? 'item';
  const router = options.router;
  /* Whether the open detail was pushed from the list in this visit. */
  let openedHere = false;

  if (router) {
    const selectedId = computed(() => firstString(router.currentRoute.value.query[param]));
    const withId = (id: string | null) => {
      const query: Record<string, unknown> = { ...router.currentRoute.value.query };
      if (id === null) delete query[param];
      else query[param] = id;
      return { query: query as Record<string, never> };
    };
    return {
      selectedId,
      open(id) {
        if (selectedId.value === id) return;
        openedHere = selectedId.value === null;
        void router.push(withId(id));
      },
      close() {
        if (selectedId.value === null) return;
        if (openedHere) {
          openedHere = false;
          router.back();
        } else {
          void router.replace(withId(null));
        }
      },
    };
  }

  const read = () => (typeof window === 'undefined' ? null : new URL(window.location.href).searchParams.get(param) || null);
  const current = ref<string | null>(read());
  const onPop = () => {
    current.value = read();
    if (current.value === null) openedHere = false;
  };
  if (typeof window !== 'undefined') window.addEventListener('popstate', onPop);
  onBeforeUnmount(() => {
    if (typeof window !== 'undefined') window.removeEventListener('popstate', onPop);
  });
  const address = (id: string | null) => {
    const url = new URL(window.location.href);
    if (id === null) url.searchParams.delete(param);
    else url.searchParams.set(param, id);
    return url.toString();
  };
  return {
    selectedId: computed(() => current.value),
    open(id) {
      if (current.value === id) return;
      openedHere = current.value === null;
      window.history.pushState(window.history.state, '', address(id));
      current.value = id;
    },
    close() {
      if (current.value === null) return;
      if (openedHere) {
        openedHere = false;
        window.history.back();
      } else {
        window.history.replaceState(window.history.state, '', address(null));
        current.value = null;
      }
    },
  };
}
