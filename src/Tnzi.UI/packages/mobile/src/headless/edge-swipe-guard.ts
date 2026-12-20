/**
 * Keep Safari's edge swipe off the shell.
 *
 * iOS and iPadOS give every page (in a tab and on the home screen) a back and
 * a forward swipe from the screen's edges, which a page cannot turn off. Over
 * the shell it competes with the view's own swipe back for the same finger:
 * one may take it from the other halfway, or both may finish and go back two
 * pages. A touch that starts within `edge` pixels of the left or right edge
 * has its `touchstart` cancelled, which in practice keeps Safari's gesture from
 * starting while the view's swipe back (which reads the same touches) still
 * works. WebKit does not promise this, so the address sync copes with the
 * gesture either way; the guard only makes it rarer.
 *
 * Cancelling `touchstart` also cancels the tap and the scroll that touch would
 * have made, so a touch that starts on something to press or type in (a link,
 * a button, a field) is left alone, and a page scrolled with a thumb on the
 * very edge does not scroll from there.
 */
import { onScopeDispose, toValue, watch, type MaybeRefOrGetter } from 'vue';

export interface EdgeSwipeGuardOptions {
  /** Width of the guarded strip at each edge (px). Default 20. */
  edge?: number;
  /** Whether the platform has the edge swipe. Default: iOS and iPadOS. */
  applies?: () => boolean;
}

const DEFAULT_EDGE = 20;

/** A touch that starts on one of these is a tap or typing, never cancelled. */
const PRESSABLE = 'a[href], button, input, textarea, select, label, summary, [contenteditable=""], [contenteditable="true"], [role="button"], [role="link"], [role="switch"], [role="checkbox"], [role="tab"]';

/** iOS, or iPadOS (which reports itself as a Mac with touch). */
export function hasBrowserEdgeSwipe(nav: Pick<Navigator, 'userAgent' | 'maxTouchPoints'> | undefined = typeof navigator === 'undefined' ? undefined : navigator): boolean {
  if (!nav) return false;
  const ua = nav.userAgent ?? '';
  return /iPhone|iPad|iPod/.test(ua) || (/Macintosh/.test(ua) && (nav.maxTouchPoints ?? 0) > 1);
}

/** Cancel `touchstart` at the screen's edges on `target`. Returns the function that stops. */
export function installEdgeSwipeGuard(target: Document, options: EdgeSwipeGuardOptions = {}): () => void {
  const edge = options.edge ?? DEFAULT_EDGE;
  if (!(options.applies ?? (() => hasBrowserEdgeSwipe()))()) return () => undefined;
  const onStart = (event: Event) => {
    const touch = (event as TouchEvent).touches?.[0];
    if (!touch || !event.cancelable) return;
    const width = target.defaultView?.innerWidth ?? target.documentElement.clientWidth;
    if (touch.clientX > edge && touch.clientX < width - edge) return;
    const element = event.target as Element | null;
    if (element && typeof element.closest === 'function' && element.closest(PRESSABLE)) return;
    event.preventDefault();
  };
  target.addEventListener('touchstart', onStart, { passive: false, capture: true });
  return () => target.removeEventListener('touchstart', onStart, { capture: true });
}

/** `installEdgeSwipeGuard` on the document while `enabled` is true, for the life of the calling scope. */
export function useEdgeSwipeGuard(enabled: MaybeRefOrGetter<boolean>, options: EdgeSwipeGuardOptions = {}): void {
  if (typeof document === 'undefined') return;
  let stop: (() => void) | null = null;
  watch(() => toValue(enabled), (on) => {
    stop?.();
    stop = on ? installEdgeSwipeGuard(document, options) : null;
  }, { immediate: true });
  onScopeDispose(() => {
    stop?.();
    stop = null;
  });
}
