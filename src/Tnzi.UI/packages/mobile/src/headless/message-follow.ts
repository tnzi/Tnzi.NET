/**
 * Following the newest message in a conversation's scrolling area, in a way a
 * page can stop: when messages are added while the reader is at the newest
 * edge, glide there; `reveal` scrolls one message into view and stops
 * following until the reader scrolls back to the newest edge; `suspend` stops
 * following until `resume`. A glide in progress is cancelled by `reveal`,
 * `suspend` and the reader's own touch or wheel.
 *
 * `TMobileMessages` uses it; it knows nothing of the engine, so a message area
 * of your own can use it too (`attach(scroller, list)`).
 */
import { shallowRef, type ShallowRef } from 'vue';

/**
 * - `follow`: new messages bring the newest into view (while at the edge, unless `onlyOnEdge` is off)
 * - `untilEdge`: not following until the reader scrolls back to the newest edge (after `reveal`)
 * - `paused`: not following until `resume` (after `suspend`)
 */
export type MessageFollowMode = 'follow' | 'untilEdge' | 'paused';

/** Where `reveal` puts the message in the visible area. */
export type MessageRevealBlock = 'start' | 'center' | 'end';

export interface MessageRevealOptions {
  /** Where the message sits (default `start`; a message taller than the screen always shows its top). */
  block?: MessageRevealBlock;
  /** Space kept above (`start`) or below (`end`) the message, in px (default 0). */
  offset?: number;
  /** Glide there instead of jumping (default false). */
  animate?: boolean;
}

export interface MessageFollowOptions {
  /** Newest message at the top. Read on every use. */
  newestFirst?: () => boolean;
  /** Follow only while the reader is at the newest edge (default true). Read on every use. */
  onlyOnEdge?: () => boolean;
  /** Follow at all (the page's own switch, such as a `follow` prop). Read on every use. */
  enabled?: () => boolean;
  /** Length of a glide in ms (default 300). */
  duration?: number;
  /** How close to the edge counts as at it, in px (default 10). */
  edgeSlack?: number;
  /** Frame scheduling, replaceable in tests. */
  requestFrame?: (callback: (time: number) => void) => number;
  cancelFrame?: (handle: number) => void;
}

export interface MessageFollow {
  /** The current mode. */
  readonly mode: Readonly<ShallowRef<MessageFollowMode>>;
  /** Watch `scroller` (the scrolling element) and `list` (whose children are the messages). Returns a detach function. */
  attach(scroller: HTMLElement, list: HTMLElement): () => void;
  /** Scroll `target` (an element in the list, or a selector inside it) into view and stop following until the reader returns to the newest edge. False when there is no such element. */
  reveal(target: Element | string, options?: MessageRevealOptions): boolean;
  /** Stop following (and stop a glide in progress) until `resume`. */
  suspend(): void;
  /** Follow again; with `scroll`, go to the newest message now. */
  resume(options?: { scroll?: boolean; animate?: boolean }): void;
  /** Go to the newest message (does not change the mode). */
  scrollToNewest(options?: { animate?: boolean }): void;
  /** Stop a glide in progress. */
  cancel(): void;
}

const DEFAULT_DURATION = 300;
const DEFAULT_SLACK = 10;

export function createMessageFollow(options: MessageFollowOptions = {}): MessageFollow {
  const newestFirst = options.newestFirst ?? (() => false);
  const onlyOnEdge = options.onlyOnEdge ?? (() => true);
  const enabled = options.enabled ?? (() => true);
  const duration = options.duration ?? DEFAULT_DURATION;
  const slack = options.edgeSlack ?? DEFAULT_SLACK;
  const requestFrame = options.requestFrame ?? ((cb: (time: number) => void) => requestAnimationFrame(cb));
  const cancelFrame = options.cancelFrame ?? ((handle: number) => cancelAnimationFrame(handle));

  const mode = shallowRef<MessageFollowMode>('follow');
  let scroller: HTMLElement | null = null;
  let list: HTMLElement | null = null;
  /** Whether the reader was at the newest edge when the area last scrolled. */
  let atEdge = true;
  let glide: number | null = null;
  /** Our own scroll writes still to come back as scroll events: they never count as the reader returning. */
  let ownScroll = false;
  let ownScrollFrame: number | null = null;

  const newestTop = (el: HTMLElement) => (newestFirst() ? 0 : Math.max(0, el.scrollHeight - el.clientHeight));
  const isAtEdge = (el: HTMLElement) => Math.abs(el.scrollTop - newestTop(el)) <= slack;

  function markOwnScroll(): void {
    ownScroll = true;
    if (ownScrollFrame !== null) cancelFrame(ownScrollFrame);
    // The scroll event of a write arrives before the next frame; two frames leave room for it.
    ownScrollFrame = requestFrame(() => {
      ownScrollFrame = requestFrame(() => {
        ownScrollFrame = null;
        if (glide === null) ownScroll = false;
      });
    });
  }

  function setTop(el: HTMLElement, top: number): void {
    markOwnScroll();
    el.scrollTop = top;
  }

  function cancel(): void {
    if (glide === null) return;
    cancelFrame(glide);
    glide = null;
    if (scroller) atEdge = isAtEdge(scroller);
  }

  /** Glide from where the area is to `to()` (read every frame, so a moving target is followed), then `done`. */
  function glideTo(el: HTMLElement, to: () => number, done: () => void): void {
    const from = el.scrollTop;
    let start: number | null = null;
    const step = (time: number) => {
      if (start === null) start = time;
      const progress = Math.min(1, Math.max(0, (time - start) / duration));
      const eased = 0.5 - Math.cos(progress * Math.PI) / 2;
      setTop(el, from + (to() - from) * eased);
      if (progress < 1) {
        glide = requestFrame(step);
      } else {
        glide = null;
        done();
      }
    };
    glide = requestFrame(step);
  }

  /** Glide (or jump) to the newest edge; the target follows content that grows meanwhile. */
  function scrollToNewest(opts: { animate?: boolean } = {}): void {
    const el = scroller;
    if (!el) return;
    cancel();
    atEdge = true;
    if (!opts.animate || duration <= 0) {
      setTop(el, newestTop(el));
      return;
    }
    if (Math.abs(newestTop(el) - el.scrollTop) < 1) return;
    glideTo(el, () => newestTop(el), () => (atEdge = true));
  }

  /**
   * Where `target` sits in the content of `el`, from layout offsets rather than the bounding box:
   * a message that has just appeared is still sliding in (a transform), and its box is not where it lands.
   */
  function contentBox(el: HTMLElement, target: Element): { top: number; height: number } {
    if (!(target instanceof HTMLElement)) {
      const box = target.getBoundingClientRect();
      return { top: box.top - el.getBoundingClientRect().top + el.scrollTop, height: box.height };
    }
    const pageTop = (node: HTMLElement): number => {
      let y = node.offsetTop;
      for (let p = node.offsetParent as HTMLElement | null; p; p = p.offsetParent as HTMLElement | null) y += p.offsetTop + p.clientTop;
      return y;
    };
    return { top: pageTop(target) - pageTop(el) - el.clientTop, height: target.offsetHeight };
  }

  function revealTop(el: HTMLElement, target: Element, opts: MessageRevealOptions): number {
    const { top, height } = contentBox(el, target);
    const offset = opts.offset ?? 0;
    const view = el.clientHeight;
    let wanted = top - offset;
    if (opts.block === 'center' && height < view) wanted = top - (view - height) / 2;
    if (opts.block === 'end' && height < view) wanted = top + height - view + offset;
    return Math.min(Math.max(0, wanted), Math.max(0, el.scrollHeight - view));
  }

  function reveal(target: Element | string, opts: MessageRevealOptions = {}): boolean {
    const el = scroller;
    const found = typeof target === 'string' ? list?.querySelector(target) ?? null : target;
    if (!el || !found) return false;
    cancel();
    mode.value = 'untilEdge';
    const to = revealTop(el, found, opts);
    if (!opts.animate || duration <= 0) {
      setTop(el, to);
      atEdge = isAtEdge(el);
      return true;
    }
    glideTo(el, () => to, () => (atEdge = isAtEdge(el)));
    return true;
  }

  function onMessagesAdded(): void {
    if (!scroller || !enabled() || mode.value !== 'follow') return;
    if (onlyOnEdge() && !atEdge) return;
    scrollToNewest({ animate: true });
  }

  function attach(scrollEl: HTMLElement, listEl: HTMLElement): () => void {
    scroller = scrollEl;
    list = listEl;
    atEdge = isAtEdge(scrollEl);

    const onScroll = () => {
      if (glide !== null) return;
      atEdge = isAtEdge(scrollEl);
      if (!ownScroll && atEdge && mode.value === 'untilEdge') mode.value = 'follow';
    };
    // The reader takes over: a glide stops under their finger or wheel.
    const onInput = () => {
      cancel();
      ownScroll = false;
    };
    scrollEl.addEventListener('scroll', onScroll, { passive: true });
    scrollEl.addEventListener('touchstart', onInput, { passive: true });
    scrollEl.addEventListener('wheel', onInput, { passive: true });

    const observer = typeof MutationObserver === 'undefined'
      ? null
      : new MutationObserver((records) => {
          if (records.some((r) => Array.from(r.addedNodes).some((n) => n.nodeType === 1))) onMessagesAdded();
        });
    observer?.observe(listEl, { childList: true });

    return () => {
      cancel();
      if (ownScrollFrame !== null) cancelFrame(ownScrollFrame);
      ownScrollFrame = null;
      ownScroll = false;
      observer?.disconnect();
      scrollEl.removeEventListener('scroll', onScroll);
      scrollEl.removeEventListener('touchstart', onInput);
      scrollEl.removeEventListener('wheel', onInput);
      if (scroller === scrollEl) {
        scroller = null;
        list = null;
      }
    };
  }

  return {
    mode,
    attach,
    reveal,
    suspend() {
      cancel();
      mode.value = 'paused';
    },
    resume(opts = {}) {
      mode.value = 'follow';
      if (opts.scroll) scrollToNewest({ animate: opts.animate });
      else if (scroller) atEdge = isAtEdge(scroller);
    },
    scrollToNewest,
    cancel,
  };
}
