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
 * `keyboardOpen` is true while what is visible is more than
 * `keyboardThreshold` px (default 150) shorter than the full height: the
 * keyboard, not a browser toolbar collapsing or a hardware keyboard's
 * shortcut bar. The shell uses it to drop the bottom safe-area gap, which
 * would otherwise sit between the composer and the keyboard.
 *
 * The full height is the tallest `innerHeight` or `visualViewport.height`
 * seen at the current layout width, not the window's height now. In a
 * Safari tab the window keeps its height under the keyboard, but in a
 * home-screen app (and other WebKit contexts) `innerHeight` shrinks together
 * with the visual viewport, so window and viewport agree while the keyboard
 * is up. The keyboard only ever lowers both, so the tallest height seen is
 * the keyboard-closed one. Each layout width (`documentElement.clientWidth`:
 * a rotation, an iPad split-view size) keeps its own full height, since the
 * screen is a different shape there; pinch zoom does not change that width.
 *
 * The keyboard only opens for a field being typed in, so focus without the
 * drop (a hardware keyboard) is closed. When no text field has focus, a
 * visual viewport that short is a stale one: iOS
 * (a home-screen app above all) can leave `visualViewport.height` at its
 * keyboard-open value after the keyboard has gone. Then nothing is written
 * (the shell fills the window again, its composer back at the bottom),
 * `keyboardOpen` is false (the bottom safe area returns), and a page the
 * browser left scrolled is put back. Losing focus re-checks a few times
 * while the keyboard slides away, since iOS does not always report it.
 *
 * Not covered: rotating with the keyboard up into an orientation not yet
 * seen with it down, where the window shrank with the keyboard (a
 * home-screen app), reads closed until the field is left and focused again;
 * a window made shorter at the same width (iPad Stage Manager) reads open
 * while a field has focus.
 *
 * Without `visualViewport` (old browsers, tests) nothing is written and the
 * CSS fallbacks fill the window.
 */
import { onScopeDispose, readonly, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue';

export const MOBILE_VIEWPORT_HEIGHT_VAR = '--tnzi-mobile-viewport-height';
export const MOBILE_VIEWPORT_TOP_VAR = '--tnzi-mobile-viewport-top';
export const DEFAULT_KEYBOARD_THRESHOLD = 150;

/** The keyboard is open when the full height is this much taller than what is visible. */
export function isKeyboardOpen(fullHeight: number, visibleHeight: number, threshold = DEFAULT_KEYBOARD_THRESHOLD): boolean {
  return fullHeight - visibleHeight > threshold;
}

/**
 * Remembers the keyboard-closed height per layout width: `observe(width,
 * heights...)` records the tallest of the heights for that width and
 * returns the tallest seen there so far.
 */
export function createFullHeightTracker(): { observe: (width: number, ...heights: number[]) => number } {
  const byWidth = new Map<number, number>();
  return {
    observe(width, ...heights) {
      const key = Math.round(width);
      const full = Math.max(byWidth.get(key) ?? 0, ...heights.filter((h) => Number.isFinite(h)));
      byWidth.set(key, full);
      return full;
    },
  };
}

/** Input types that bring up no keyboard. */
const KEYLESS_INPUT_TYPES = new Set(['button', 'checkbox', 'color', 'file', 'hidden', 'image', 'radio', 'range', 'reset', 'submit']);

/**
 * Whether `el` (the focused element) is one the on-screen keyboard (or the
 * system picker that takes its place) is open for: a text input, a
 * textarea, a select, an editable element, or a frame (whose own focus this
 * document cannot see).
 */
export function isTextEntryElement(el: Element | null | undefined): boolean {
  if (!el || typeof el.tagName !== 'string') return false;
  const tag = el.tagName.toLowerCase();
  if (tag === 'textarea' || tag === 'select' || tag === 'iframe') return true;
  if (tag === 'input') return !KEYLESS_INPUT_TYPES.has(((el as HTMLInputElement).type || 'text').toLowerCase());
  return (el as HTMLElement).isContentEditable === true;
}

/** Re-checks after focus leaves a field: the keyboard slides away over about 300 ms. */
const SETTLE_CHECKS_MS = [0, 120, 350, 700];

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
  // Kept across enable / disable: the full height of a width does not change.
  const fullHeights = createFullHeightTracker();
  let stop: (() => void) | null = null;

  function start(el: HTMLElement): () => void {
    const root = typeof document === 'undefined' ? null : document.documentElement;
    const previousOverscroll = root?.style.getPropertyValue('overscroll-behavior') ?? '';
    root?.style.setProperty('overscroll-behavior', 'none');

    const vv = typeof window === 'undefined' ? undefined : window.visualViewport ?? undefined;
    const apply = (): void => {
      if (!vv) return;
      const width = root?.clientWidth || window.innerWidth;
      const full = fullHeights.observe(width, window.innerHeight, vv.height);
      const shrunk = isKeyboardOpen(full, vv.height, options.keyboardThreshold);
      if (shrunk && !isTextEntryElement(document.activeElement)) {
        // A stale viewport: the keyboard is gone whatever the browser still reports.
        el.style.removeProperty(MOBILE_VIEWPORT_HEIGHT_VAR);
        el.style.removeProperty(MOBILE_VIEWPORT_TOP_VAR);
        keyboardOpen.value = false;
        if (window.scrollY !== 0 || window.scrollX !== 0) window.scrollTo(0, 0);
        return;
      }
      el.style.setProperty(MOBILE_VIEWPORT_HEIGHT_VAR, `${Math.round(vv.height)}px`);
      el.style.setProperty(MOBILE_VIEWPORT_TOP_VAR, `${Math.round(vv.offsetTop)}px`);
      keyboardOpen.value = shrunk;
    };
    const timers = new Set<ReturnType<typeof setTimeout>>();
    const settle = (): void => {
      SETTLE_CHECKS_MS.forEach((ms) => {
        const timer = setTimeout(() => {
          timers.delete(timer);
          apply();
        }, ms);
        timers.add(timer);
      });
    };
    const onVisible = (): void => {
      if (document.visibilityState === 'visible') apply();
    };
    apply();
    vv?.addEventListener('resize', apply);
    vv?.addEventListener('scroll', apply);
    if (vv) {
      window.addEventListener('resize', apply);
      window.addEventListener('pageshow', apply);
      document.addEventListener('focusin', apply);
      document.addEventListener('focusout', settle);
      document.addEventListener('visibilitychange', onVisible);
    }

    return () => {
      vv?.removeEventListener('resize', apply);
      vv?.removeEventListener('scroll', apply);
      if (vv) {
        window.removeEventListener('resize', apply);
        window.removeEventListener('pageshow', apply);
        document.removeEventListener('focusin', apply);
        document.removeEventListener('focusout', settle);
        document.removeEventListener('visibilitychange', onVisible);
      }
      timers.forEach(clearTimeout);
      timers.clear();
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
