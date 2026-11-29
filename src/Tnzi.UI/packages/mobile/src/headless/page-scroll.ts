/**
 * The scrolling area of a page, for behaviour the built-in components do not
 * cover: load earlier messages when the reader reaches the top, move a sent
 * message to the top of the screen, jump to the end.
 *
 * `TMobilePage` fills it with its scrolling element; anything in the page
 * (the page component's own setup included: the route wrapper provides it
 * above the page component, as it does the lifecycle) reads it with
 * `usePageScroll()`. A page component of your own calls `providePageScroll()`
 * and sets `element`.
 */
import { inject, nextTick, onScopeDispose, provide, shallowRef, watch, type InjectionKey, type ShallowRef } from 'vue';

export interface MobilePageScroll {
  /** The scrolling element, once the page is mounted. */
  readonly element: ShallowRef<HTMLElement | null>;
}

export const MOBILE_PAGE_SCROLL_KEY: InjectionKey<MobilePageScroll> = Symbol('tnzi-mobile-page-scroll');

export function createPageScroll(): MobilePageScroll {
  return { element: shallowRef<HTMLElement | null>(null) };
}

/** Create the page's scroll holder and provide it to the subtree. */
export function providePageScroll(): MobilePageScroll {
  const scroll = createPageScroll();
  provide(MOBILE_PAGE_SCROLL_KEY, scroll);
  return scroll;
}

export interface EdgeOptions {
  /** How close to the edge counts as reaching it (px, default 80). */
  threshold?: number;
}

export interface UsePageScrollReturn {
  /** The scrolling element (null outside a page or before it mounts). */
  readonly element: ShallowRef<HTMLElement | null>;
  scrollToTop(options?: { smooth?: boolean }): void;
  scrollToBottom(options?: { smooth?: boolean }): void;
  /** Scroll so that `target` (an element inside the page) sits at the top of the visible area. */
  scrollIntoTop(target: Element, options?: { smooth?: boolean; offset?: number }): void;
  /**
   * Run `change` (which adds content above what is on screen, such as earlier
   * messages) and keep what the reader is looking at in place.
   */
  keepPosition<T>(change: () => T | Promise<T>): Promise<T>;
  /** Called each time the reader scrolls up to the top edge (not again until they leave it). */
  onReachTop(listener: () => void, options?: EdgeOptions): void;
  /** Called each time the reader scrolls down to the bottom edge. */
  onReachBottom(listener: () => void, options?: EdgeOptions): void;
}

const DEFAULT_THRESHOLD = 80;

/** Whether `el` is within `threshold` px of its top / bottom edge. */
export function scrollEdges(el: { scrollTop: number; scrollHeight: number; clientHeight: number }, threshold = DEFAULT_THRESHOLD): { top: boolean; bottom: boolean } {
  return {
    top: el.scrollTop <= threshold,
    bottom: el.scrollHeight - el.scrollTop - el.clientHeight <= threshold,
  };
}

export function usePageScroll(): UsePageScrollReturn {
  const holder = inject(MOBILE_PAGE_SCROLL_KEY, null);
  const element = holder?.element ?? shallowRef<HTMLElement | null>(null);

  const behavior = (smooth?: boolean): ScrollBehavior => (smooth ? 'smooth' : 'auto');

  function onEdge(edge: 'top' | 'bottom', listener: () => void, options: EdgeOptions = {}): void {
    let at = false;
    let detach: (() => void) | null = null;
    const stop = watch(element, (el) => {
      detach?.();
      detach = null;
      if (!el) return;
      at = scrollEdges(el, options.threshold)[edge];
      const onScroll = () => {
        const now = scrollEdges(el, options.threshold)[edge];
        if (now && !at) listener();
        at = now;
      };
      el.addEventListener('scroll', onScroll, { passive: true });
      detach = () => el.removeEventListener('scroll', onScroll);
    }, { immediate: true });
    onScopeDispose(() => {
      stop();
      detach?.();
    });
  }

  return {
    element,
    scrollToTop(options = {}) {
      element.value?.scrollTo({ top: 0, behavior: behavior(options.smooth) });
    },
    scrollToBottom(options = {}) {
      const el = element.value;
      el?.scrollTo({ top: el.scrollHeight, behavior: behavior(options.smooth) });
    },
    scrollIntoTop(target, options = {}) {
      const el = element.value;
      if (!el) return;
      const top = target.getBoundingClientRect().top - el.getBoundingClientRect().top + el.scrollTop - (options.offset ?? 0);
      el.scrollTo({ top, behavior: behavior(options.smooth) });
    },
    async keepPosition(change) {
      const el = element.value;
      const fromBottom = el ? el.scrollHeight - el.scrollTop : 0;
      const result = await change();
      await nextTick();
      if (el) el.scrollTop = el.scrollHeight - fromBottom;
      return result;
    },
    onReachTop(listener, options) {
      onEdge('top', listener, options);
    },
    onReachBottom(listener, options) {
      onEdge('bottom', listener, options);
    },
  };
}
