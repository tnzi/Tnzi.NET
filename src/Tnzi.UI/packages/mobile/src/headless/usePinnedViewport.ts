/**
 * usePinnedViewport - keep the app shell exactly over the part of the screen
 * the user can see, and say whether the on-screen keyboard is open.
 *
 * With the keyboard open, iOS keeps the layout viewport at full height and
 * scrolls the page to reveal the focused field: a shell sized with `100%` or
 * `100dvh` slides up, its navbar leaves the screen, and the page can be
 * dragged around under the keyboard. While `enabled`, this writes the visual
 * viewport's height and offset to `target` as `--tnzi-mobile-viewport-height`
 * / `--tnzi-mobile-viewport-top` (the shell root positions itself with them:
 * `position: fixed`, that top, that height) and sets
 * `overscroll-behavior: none` on the document, put back afterwards.
 *
 * `keyboardOpen` is true while the window is more than `keyboardThreshold`
 * px (default 150) taller than the visual viewport: the keyboard, not a
 * browser toolbar collapsing. The shell uses it to drop the bottom safe-area
 * gap, which would otherwise sit between the composer and the keyboard.
 *
 * Without `visualViewport` (old browsers, tests) nothing is written and the
 * CSS fallbacks fill the window.
 */
import { onScopeDispose, readonly, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue';

export const MOBILE_VIEWPORT_HEIGHT_VAR = '--tnzi-mobile-viewport-height';
export const MOBILE_VIEWPORT_TOP_VAR = '--tnzi-mobile-viewport-top';
export const DEFAULT_KEYBOARD_THRESHOLD = 150;

/** The keyboard is open when the window is this much taller than what is visible. */
export function isKeyboardOpen(windowHeight: number, visibleHeight: number, threshold = DEFAULT_KEYBOARD_THRESHOLD): boolean {
  return windowHeight - visibleHeight > threshold;
}

export interface UsePinnedViewportOptions {
  keyboardThreshold?: number;
}

export interface UsePinnedViewportReturn {
  keyboardOpen: Readonly<Ref<boolean>>;
}

export function usePinnedViewport(
  target: Ref<HTMLElement | null>,
  enabled: MaybeRefOrGetter<boolean> = true,
  options: UsePinnedViewportOptions = {},
): UsePinnedViewportReturn {
  const keyboardOpen = ref(false);
  let stop: (() => void) | null = null;

  function start(el: HTMLElement): () => void {
    const root = typeof document === 'undefined' ? null : document.documentElement;
    const previousOverscroll = root?.style.getPropertyValue('overscroll-behavior') ?? '';
    root?.style.setProperty('overscroll-behavior', 'none');

    const vv = typeof window === 'undefined' ? undefined : window.visualViewport ?? undefined;
    const apply = (): void => {
      if (!vv) return;
      el.style.setProperty(MOBILE_VIEWPORT_HEIGHT_VAR, `${Math.round(vv.height)}px`);
      el.style.setProperty(MOBILE_VIEWPORT_TOP_VAR, `${Math.round(vv.offsetTop)}px`);
      keyboardOpen.value = isKeyboardOpen(window.innerHeight, vv.height, options.keyboardThreshold);
    };
    apply();
    vv?.addEventListener('resize', apply);
    vv?.addEventListener('scroll', apply);

    return () => {
      vv?.removeEventListener('resize', apply);
      vv?.removeEventListener('scroll', apply);
      el.style.removeProperty(MOBILE_VIEWPORT_HEIGHT_VAR);
      el.style.removeProperty(MOBILE_VIEWPORT_TOP_VAR);
      keyboardOpen.value = false;
      if (!root) return;
      if (previousOverscroll) root.style.setProperty('overscroll-behavior', previousOverscroll);
      else root.style.removeProperty('overscroll-behavior');
    };
  }

  watch(
    [target, () => toValue(enabled)],
    ([el, on]) => {
      stop?.();
      stop = el && on ? start(el) : null;
    },
    { flush: 'post', immediate: true },
  );

  onScopeDispose(() => {
    stop?.();
    stop = null;
  });

  return { keyboardOpen: readonly(keyboardOpen) };
}
