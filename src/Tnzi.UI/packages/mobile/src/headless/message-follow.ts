/**
 * Following the newest message in a conversation's scrolling area, in a way a
 * page can stop: when messages are added while the reader is at the newest
 * edge, glide there; when the content grows in place (a reply streaming into
 * the last message, an image loading, messages wrapped in layers of the
 * page's own) or the area itself shrinks (the keyboard opening), stay at the
 * newest edge. A reader who scrolled away is never pulled back.
 * `reveal` scrolls one message into view and stops following until the
 * reader scrolls back to the newest edge; `suspend` stops following until
 * `resume`. A glide in progress is cancelled by `reveal`, `suspend`, the
 * reader's own touch or wheel, and any scroll the glide did not make (the
 * keyboard, the scrollbar, a script's `scrollTo`).
 *
 * Where the reader is comes from the scroll position itself, not only from the
 * last scroll event: a script that scrolls away and adds content in the same
 * frame (before its scroll event arrives) is not followed. Changes inside an
 * element marked `data-tnzi-follow-ignore` (the area's own buttons and badges)
 * are not content and are left alone.
 *
 * `distanceFromEnd` / `atEnd` say where the reader is (for a "back to latest"
 * button).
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
  /** Size observation, replaceable in tests (default: `ResizeObserver` where there is one). */
  observeSize?: (targets: readonly Element[], changed: () => void) => () => void;
  /** Frame scheduling, replaceable in tests. */
  requestFrame?: (callback: (time: number) => void) => number;
  cancelFrame?: (handle: number) => void;
}

export interface MessageFollow {
  /** The current mode. */
  readonly mode: Readonly<ShallowRef<MessageFollowMode>>;
  /** Pixels between what is visible and the newest edge (0 at the end). */
  readonly distanceFromEnd: Readonly<ShallowRef<number>>;
  /** At the newest edge (within the slack), or gliding there. */
  readonly atEnd: Readonly<ShallowRef<boolean>>;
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
/** Marks an element in the list whose changes are not content (a button or badge of the area's own). */
export const MESSAGE_FOLLOW_IGNORE_ATTRIBUTE = 'data-tnzi-follow-ignore';
/** A position this close to the one last seen or written is the same position (rounding to device pixels). */
const SAME_POSITION = 1;

function observeWithResizeObserver(targets: readonly Element[], changed: () => void): () => void {
  if (typeof ResizeObserver === 'undefined') return () => undefined;
  const observer = new ResizeObserver(() => changed());
  targets.forEach(t => observer.observe(t));
  return () => observer.disconnect();
}

/** `node` is inside (or is) an element of `list` marked as not content. */
function isChrome(node: Node, list: HTMLElement): boolean {
  const element = node.nodeType === 1 ? (node as Element) : node.parentElement;
  const marked = element?.closest(`[${MESSAGE_FOLLOW_IGNORE_ATTRIBUTE}]`) ?? null;
  return marked !== null && list.contains(marked);
}

export function createMessageFollow(options: MessageFollowOptions = {}): MessageFollow {
  const newestFirst = options.newestFirst ?? (() => false);
  const onlyOnEdge = options.onlyOnEdge ?? (() => true);
  const enabled = options.enabled ?? (() => true);
  const duration = options.duration ?? DEFAULT_DURATION;
  const slack = options.edgeSlack ?? DEFAULT_SLACK;
  const requestFrame = options.requestFrame ?? ((cb: (time: number) => void) => requestAnimationFrame(cb));
  const cancelFrame = options.cancelFrame ?? ((handle: number) => cancelAnimationFrame(handle));
  const observeSize = options.observeSize ?? observeWithResizeObserver;

  const mode = shallowRef<MessageFollowMode>('follow');
  const distanceFromEnd = shallowRef(0);
  const atEnd = shallowRef(true);
  /** A glide toward the newest edge is running (the reader counts as at the end meanwhile). */
  let glidingToNewest = false;
  let scroller: HTMLElement | null = null;
  let list: HTMLElement | null = null;
  /** Whether the reader was at the newest edge when the area last scrolled. */
  let atEdge = true;
  let glide: number | null = null;
  /** Our own scroll writes still to come back as scroll events: they never count as the reader returning. */
  let ownScroll = false;
  let ownScrollFrame: number | null = null;
  /** The scroll position last seen in a scroll event or written by us; a different one means somebody else scrolled. */
  let knownTop = 0;
  /** A write of ours is under way (its scroll event may come at once). */
  let writing = false;

  const newestTop = (el: HTMLElement) => (newestFirst() ? 0 : Math.max(0, el.scrollHeight - el.clientHeight));
  const isAtEdge = (el: HTMLElement) => Math.abs(el.scrollTop - newestTop(el)) <= slack;

  function measure(): void {
    const el = scroller;
    if (!el) return;
    const distance = Math.max(0, Math.round(Math.abs(newestTop(el) - el.scrollTop)));
    if (distanceFromEnd.value !== distance) distanceFromEnd.value = distance;
    const end = distance <= slack || glidingToNewest;
    if (atEnd.value !== end) atEnd.value = end;
  }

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
    writing = true;
    try {
      el.scrollTop = top;
    } finally {
      writing = false;
    }
    knownTop = el.scrollTop;
  }

  /**
   * The position differs from the one last seen or written: the reader (or a script) scrolled, and
   * its scroll event may not have come yet. Content shrinking under the position (the browser
   * pulling it back to the new end) is not a move.
   */
  function movedByOthers(el: HTMLElement): boolean {
    const top = el.scrollTop;
    if (Math.abs(top - knownTop) <= SAME_POSITION) return false;
    const end = Math.max(0, el.scrollHeight - el.clientHeight);
    return !(knownTop > end && Math.abs(top - end) <= SAME_POSITION);
  }

  /** Take in a move made by others: it ends a glide, and says anew whether the reader is at the edge. */
  function takeOver(el: HTMLElement): void {
    if (glide !== null) {
      cancelFrame(glide);
      glide = null;
      glidingToNewest = false;
      ownScroll = false;
    }
    knownTop = el.scrollTop;
    atEdge = isAtEdge(el);
  }

  function cancel(): void {
    if (glide === null) return;
    cancelFrame(glide);
    glide = null;
    glidingToNewest = false;
    if (scroller) atEdge = isAtEdge(scroller);
    measure();
  }

  /** Glide from where the area is to `to()` (read every frame, so a moving target is followed), then `done`. */
  function glideTo(el: HTMLElement, to: () => number, done: () => void): void {
    const from = el.scrollTop;
    let start: number | null = null;
    const step = (time: number) => {
      // Somebody else scrolled since the last frame (their scroll event may still be on its way): theirs wins.
      if (movedByOthers(el)) {
        takeOver(el);
        measure();
        return;
      }
      if (start === null) start = time;
      const progress = Math.min(1, Math.max(0, (time - start) / duration));
      const eased = 0.5 - Math.cos(progress * Math.PI) / 2;
      setTop(el, from + (to() - from) * eased);
      if (progress < 1) {
        glide = requestFrame(step);
      } else {
        glide = null;
        glidingToNewest = false;
        done();
        measure();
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
      measure();
      return;
    }
    if (Math.abs(newestTop(el) - el.scrollTop) < 1) {
      measure();
      return;
    }
    glideTo(el, () => newestTop(el), () => (atEdge = true));
    glidingToNewest = true;
    measure();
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
      measure();
      return true;
    }
    glideTo(el, () => to, () => (atEdge = isAtEdge(el)));
    return true;
  }

  function following(): boolean {
    return !!scroller && enabled() && mode.value === 'follow' && (!onlyOnEdge() || atEdge);
  }

  function onMessagesAdded(): void {
    if (scroller && movedByOthers(scroller)) takeOver(scroller);
    if (!following()) return;
    scrollToNewest({ animate: true });
  }

  /**
   * The content or the area changed size. While following, the newest edge
   * stays in view: a glide in progress reads its target every frame, so it
   * only needs to be left running; otherwise jump (a reply streaming in grows
   * every frame, and a glide per growth would lag behind it).
   */
  function onResized(): void {
    const el = scroller;
    if (!el) return;
    if (movedByOthers(el)) takeOver(el);
    // Growth never pulls a reader who is elsewhere, even with `onlyOnEdge` off (that is for new messages).
    if (following() && atEdge && glide === null && !isAtEdge(el)) {
      setTop(el, newestTop(el));
      atEdge = true;
    }
    measure();
  }

  function attach(scrollEl: HTMLElement, listEl: HTMLElement): () => void {
    scroller = scrollEl;
    list = listEl;
    atEdge = isAtEdge(scrollEl);
    knownTop = scrollEl.scrollTop;

    measure();

    const onScroll = () => {
      if (writing) return;
      if (glide !== null && !movedByOthers(scrollEl)) {
        measure();
        return;
      }
      takeOver(scrollEl);
      if (!ownScroll && atEdge && mode.value === 'untilEdge') mode.value = 'follow';
      measure();
    };
    // The reader takes over: a glide stops under their finger or wheel.
    const onInput = () => {
      cancel();
      ownScroll = false;
    };
    scrollEl.addEventListener('scroll', onScroll, { passive: true });
    scrollEl.addEventListener('touchstart', onInput, { passive: true });
    scrollEl.addEventListener('wheel', onInput, { passive: true });

    // A message is a direct child, or deeper when the page wraps its messages (a group per day, a transition).
    const observer = typeof MutationObserver === 'undefined'
      ? null
      : new MutationObserver((records) => {
          const content = records.filter((r) => !isChrome(r.target, listEl));
          if (content.length === 0) return;
          if (content.some((r) => r.target === listEl && Array.from(r.addedNodes).some((n) => n.nodeType === 1 && !isChrome(n, listEl)))) onMessagesAdded();
          else onResized();
        });
    observer?.observe(listEl, { childList: true, subtree: true, characterData: true });
    const stopSize = observeSize([listEl, scrollEl], onResized);

    return () => {
      cancel();
      stopSize();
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
    distanceFromEnd,
    atEnd,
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
