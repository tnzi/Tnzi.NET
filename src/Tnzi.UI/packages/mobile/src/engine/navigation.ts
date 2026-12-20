/**
 * A view's navigation, gated: every navigate and back of the view (links the
 * engine routes by itself, the back link, the address sync, the shell's
 * `navigate`) goes through one `createNavigationGate`, so a view runs one
 * transition at a time (see `headless/navigation-gate.ts` for the rules).
 *
 * The engine router's own `navigate` / `back` are replaced on the instance.
 * Calls the engine makes to itself while one of them runs (a forced back, a
 * reload) and its internal ones (`preload`, `initial`) pass straight
 * through, as before.
 */
import { createNavigationGate, type MobileNavigationRequest } from '../headless/navigation-gate';
import { sameMobileUrl, type ViewBackOptions } from '../headless/router-sync';
import type { EngineObject } from './framework7';
import { pageLoadsInFlight } from './routes';

export interface GatedViewHooks {
  /**
   * Called first for every navigation of the view by address; return true
   * when it was handled elsewhere (the address opens in a sheet, or leaves
   * one) and this view must not navigate.
   */
  redirect?(url: string, options: Record<string, unknown>): boolean;
  /** Called first for every back of the view; return true when handled elsewhere. */
  back?(): boolean;
}

export interface GatedView {
  /** Navigate this view, through the gate (no redirect). */
  navigate(url: string, options?: Record<string, unknown>): void;
  /**
   * Back in this view, through the gate (no hook): one page, or to
   * `options.to` further down its history (the pages over it go, the ones
   * under it stay; the page itself is loaded again unless it is the one
   * right under).
   */
  back(options?: ViewBackOptions): void;
  /** Address on screen. */
  currentUrl(): string | undefined;
  /** The view's history, bottom first. */
  history(): string[];
  /**
   * Change the address of the page on top in place (its query): the page
   * stays, nothing is loaded, the history's last entry becomes `url`.
   */
  updateCurrentUrl(url: string): void;
  /** Put the original navigate / back back. */
  dispose(): void;
}

const SETTLE_INTERVAL_MS = 100;
/**
 * A view the engine still reports busy this long after the last navigation
 * started, with no page loading, is stuck (a transition whose end never
 * came): the engine's flag is released so taps work again.
 */
const STUCK_AFTER_MS = 5000;

function isInternal(options: unknown): boolean {
  const o = options as Record<string, unknown> | undefined;
  return !!o && typeof o === 'object' && (o.preload === true || o.initial === true);
}

export function gateViewNavigation(view: EngineObject, hooks: GatedViewHooks = {}): GatedView {
  const router = view.router;
  const ownNavigate = router.navigate;
  const ownBack = router.back;
  let depth = 0;
  let timer: ReturnType<typeof setInterval> | null = null;
  let startedAt = 0;

  function call(fn: (...args: unknown[]) => unknown, args: unknown[]): unknown {
    depth += 1;
    try {
      return fn.apply(router, args);
    } finally {
      depth -= 1;
    }
  }

  const engineBusy = (): boolean =>
    router.allowPageChange === false || router.swipeBackActive === true || pageLoadsInFlight() > 0;

  const gate = createNavigationGate({
    busy: engineBusy,
    currentUrl: () => router.currentRoute?.url,
    run(request: MobileNavigationRequest) {
      startedAt = Date.now();
      if (request.kind === 'back' && request.to !== undefined) {
        call(ownBack, backTo(request.to, request.options ?? {}));
      } else if (request.kind === 'back') {
        const args: unknown[] = request.url !== undefined ? [request.url, request.options ?? {}] : request.options ? [request.options] : [];
        call(ownBack, args);
      } else {
        call(ownNavigate, [request.url, request.options ?? {}]);
      }
    },
  });

  /** The engine's arguments for a back to `to`, decided when it runs (the history may have moved meanwhile). */
  function backTo(to: string, options: Readonly<Record<string, unknown>>): unknown[] {
    const history: string[] = router.history ?? [];
    if (history.length > 1 && sameMobileUrl(history[history.length - 2], to)) return [{ ...options }];
    const deeper = history.slice(0, -1).some(url => sameMobileUrl(url, to));
    return deeper ? [history.find(url => sameMobileUrl(url, to)) ?? to, { ...options, force: true }] : [{ ...options }];
  }

  function stopTimer(): void {
    if (timer !== null) clearInterval(timer);
    timer = null;
  }

  function tick(): void {
    if (gate.settle()) {
      stopTimer();
      return;
    }
    if (Date.now() - startedAt > STUCK_AFTER_MS && pageLoadsInFlight() === 0 && router.allowPageChange === false && !router.swipeBackActive) {
      router.allowPageChange = true;
    }
  }

  function watch(): void {
    if (!gate.active || timer !== null) return;
    timer = setInterval(tick, SETTLE_INTERVAL_MS);
  }

  const settleSoon = () => setTimeout(() => {
    if (gate.settle()) stopTimer();
  }, 0);
  const events = ['routeChanged', 'pageAfterIn', 'swipebackAfterChange', 'swipebackAfterReset'];
  events.forEach(e => router.on?.(e, settleSoon));

  function request(r: MobileNavigationRequest): void {
    gate.request(r);
    watch();
  }

  router.navigate = function gatedNavigate(...args: unknown[]) {
    const [url, options] = args;
    if (depth > 0 || typeof url !== 'string' || isInternal(options)) return call(ownNavigate, args);
    const opts = (options as Record<string, unknown> | undefined) ?? {};
    if (hooks.redirect?.(url, opts)) return router;
    request({ kind: 'navigate', url, options: opts });
    return router;
  };

  router.back = function gatedBack(...args: unknown[]) {
    const [first, second] = args;
    if (depth > 0 || isInternal(first) || isInternal(second)) return call(ownBack, args);
    if (hooks.back?.()) return router;
    const url = typeof first === 'string' ? first : undefined;
    const options = (typeof first === 'object' ? first : second) as Record<string, unknown> | undefined;
    request({ kind: 'back', url, options });
    return router;
  };

  return {
    navigate: (url, options = {}) => request({ kind: 'navigate', url, options }),
    back: (options) => {
      if (!options) {
        request({ kind: 'back' });
        return;
      }
      const engineOptions = options.animate === false ? { animate: false } : undefined;
      request({ kind: 'back', to: options.to, ...(engineOptions ? { options: engineOptions } : {}) });
    },
    currentUrl: () => router.currentRoute?.url,
    history: () => [...(router.history ?? [])],
    updateCurrentUrl: (url) => router.updateCurrentUrl(url),
    dispose() {
      stopTimer();
      gate.reset();
      events.forEach(e => router.off?.(e, settleSoon));
      if (router.navigate !== ownNavigate) router.navigate = ownNavigate;
      if (router.back !== ownBack) router.back = ownBack;
    },
  };
}

const RESTORE_RETRY_MS = 50;
const RESTORE_TRIES = 80;

/**
 * Give a view that shows `current` the pages `under` it (bottom first), as
 * after a reload: its history becomes `[...under, current]` and the page
 * right under is loaded behind the current one, so the back link and the
 * swipe back go there. Further pages load as the person goes back.
 *
 * A view inside a sheet reports itself initialised before its first page
 * (a lazy one) is in: until the view shows a page and is free, this waits.
 * `forUrl`: the page the stack is for; when the view has moved to another
 * page by the time it is free (a deep link opened over the start page),
 * nothing is restored. Returns the function that drops a restore still
 * waiting.
 */
export function restoreViewStack(view: EngineObject, under: readonly string[], forUrl?: string): () => void {
  if (under.length === 0) return () => undefined;
  let tries = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let dropped = false;
  const attempt = () => {
    timer = undefined;
    if (dropped) return;
    const router = view?.router;
    if (!router) return;
    const current = router.currentRoute?.url;
    if (!current || !router.currentPageEl || router.allowPageChange === false || pageLoadsInFlight() > 0) {
      tries += 1;
      if (tries < RESTORE_TRIES) timer = setTimeout(attempt, RESTORE_RETRY_MS);
      return;
    }
    if (forUrl !== undefined && !sameMobileUrl(current, forUrl)) return;
    const history = [...under, current];
    router.history = history;
    router.propsHistory = history.map(() => ({}));
    view.history = router.history;
    router.back({ preload: true });
  };
  attempt();
  return () => {
    dropped = true;
    if (timer !== undefined) clearTimeout(timer);
  };
}

/**
 * Run `landed` once the view has brought `url` fully on screen. A request
 * made while a transition runs waits in the gate, so the running page may
 * come in first; that is skipped. When the view goes anywhere else first
 * (the request was superseded in the gate), `landed` is dropped, so a later
 * ordinary visit to the same address does not run it. Returns the function
 * that drops it.
 */
export function whenViewLands(view: EngineObject, url: string, landed: () => void): () => void {
  const router = view.router;
  let done = false;
  const stop = () => {
    if (done) return;
    done = true;
    router.off('routeChange', onRouteChange);
    router.off('pageAfterIn', onAfterIn);
  };
  const onRouteChange = (route: EngineObject) => {
    if (!sameMobileUrl(String(route?.url ?? ''), url)) stop();
  };
  const onAfterIn = (page: EngineObject) => {
    if (!sameMobileUrl(String(page?.route?.url ?? ''), url)) return;
    stop();
    landed();
  };
  router.on('routeChange', onRouteChange);
  router.on('pageAfterIn', onAfterIn);
  return stop;
}

/**
 * End the view's swipe back when the browser takes the finger.
 *
 * Safari has an edge swipe of its own (tabs and home-screen apps alike) that
 * a page cannot turn off. When it takes over a touch the page gets
 * `touchcancel`, which the engine's swipe back does not listen to: it would
 * stay active with both pages frozen where the finger left them, and the view
 * busy, until the next touch. The cancel is handed to the engine as the end of
 * the touch, so it finishes the swipe or springs back as it does on a lift;
 * where Safari's gesture then lands is the address sync's to follow. Returns
 * the function that stops listening.
 */
export function endSwipeBackOnCancel(view: EngineObject): () => void {
  const doc: Document | undefined = typeof document === 'undefined' ? undefined : document;
  if (!doc) return () => undefined;
  const onCancel = (event: Event) => {
    const router = view?.router;
    const app = router?.app ?? view?.app;
    if (!router || router.swipeBackActive !== true || typeof app?.emit !== 'function') return;
    app.emit('touchend:passive', asTouchEnd(event));
  };
  doc.addEventListener('touchcancel', onCancel, { passive: true, capture: true });
  return () => doc.removeEventListener('touchcancel', onCancel, { capture: true });
}

/** The cancel event as the engine's touch-end handlers read it: the same event, typed `touchend`. */
function asTouchEnd(event: Event): Event {
  return new Proxy(event, {
    get(target, key) {
      if (key === 'type') return 'touchend';
      const value = Reflect.get(target, key, target) as unknown;
      return typeof value === 'function' ? (value as (...args: unknown[]) => unknown).bind(target) : value;
    },
  });
}
