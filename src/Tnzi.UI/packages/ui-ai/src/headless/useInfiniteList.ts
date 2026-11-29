/**
 * A list that loads page after page as it is scrolled (or by a "load more").
 *
 *   const list = useInfiniteList((cursor, signal) => api.list({ cursor, signal }))
 *   // list.items, list.status, list.loadMore(), list.retry(), list.reset()
 *
 * `load(cursor, signal)` returns `{ items, next }`; `next` is the cursor of the
 * following page, or null at the end. One load at a time; `reset()` (a new
 * search or filter) drops what was loaded, aborts a load in flight and starts
 * over, so a late answer for the old query never lands in the new list.
 *
 * `status`: `idle` (more to load), `loading`, `error` (the last load failed;
 * `retry()` tries it again), `done` (nothing more). `TListFooter` shows them.
 */
import { ref, shallowRef, type Ref, type ShallowRef } from 'vue';

export type InfiniteListStatus = 'idle' | 'loading' | 'error' | 'done';

export interface InfiniteListPage<T, C> {
  items: readonly T[];
  next: C | null;
}

export interface InfiniteList<T> {
  items: ShallowRef<readonly T[]>;
  status: Ref<InfiniteListStatus>;
  error: ShallowRef<unknown>;
  /** Pages loaded so far. */
  pages: Ref<number>;
  /** Loads the next page, unless one is loading or the list is done. */
  loadMore(): Promise<void>;
  /** Loads the page that failed again. */
  retry(): Promise<void>;
  /** Drops everything and loads the first page. */
  reset(): Promise<void>;
}

export function useInfiniteList<T, C = string>(
  load: (cursor: C | null, signal: AbortSignal) => Promise<InfiniteListPage<T, C>>,
  options: { immediate?: boolean } = {},
): InfiniteList<T> {
  const items = shallowRef<readonly T[]>([]);
  const status = ref<InfiniteListStatus>('idle');
  const error = shallowRef<unknown>(null);
  const pages = ref(0);
  let cursor: C | null = null;
  let controller: AbortController | null = null;

  async function loadMore(): Promise<void> {
    if (status.value === 'loading' || status.value === 'done') return;
    const own = new AbortController();
    controller = own;
    status.value = 'loading';
    error.value = null;
    try {
      const page = await load(cursor, own.signal);
      if (controller !== own) return;
      items.value = [...items.value, ...page.items];
      cursor = page.next;
      pages.value += 1;
      status.value = page.next === null || page.next === undefined ? 'done' : 'idle';
    } catch (failure) {
      if (controller !== own || own.signal.aborted) return;
      error.value = failure;
      status.value = 'error';
    } finally {
      if (controller === own) controller = null;
    }
  }

  async function retry(): Promise<void> {
    if (status.value !== 'error') return;
    status.value = 'idle';
    await loadMore();
  }

  async function reset(): Promise<void> {
    controller?.abort();
    controller = null;
    items.value = [];
    cursor = null;
    pages.value = 0;
    error.value = null;
    status.value = 'idle';
    await loadMore();
  }

  if (options.immediate !== false) void loadMore();

  return { items, status, error, pages, loadMore, retry, reset };
}
