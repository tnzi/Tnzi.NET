/**
 * One navigation of a view at a time.
 *
 * A page transition takes a few hundred milliseconds, a lazy page first loads
 * its chunk, and the engine underneath has no queue of its own: a navigation
 * asked for while one is running is either dropped (the view and vue-router
 * no longer agree on where the person is) or, while a chunk is still on its
 * way, run alongside the first one, two transitions over one stack, which is
 * what leaves a view that no tap reaches any more. The gate sits in front of
 * the view's own navigate and back:
 *
 * - a navigation to the page already on screen, or to the one already being
 *   opened, or already waiting, is ignored (two quick taps on one row open it
 *   once);
 * - a back while a back is running is ignored (a double tap on Back goes back
 *   once), and so is a back for a page the view already shows;
 * - anything else asked for while the view is busy waits and runs when the
 *   running one has finished; only the latest waiting request is kept, since
 *   each request names where the person wants to be now.
 *
 * The gate never decides alone that the view is idle again: `settle()` is
 * called on the view's events and on a timer, and asks `busy()`.
 */
import { sameMobileUrl } from './router-sync';

export interface MobileNavigationRequest {
  kind: 'navigate' | 'back';
  /** Address of a `navigate`. */
  url?: string;
  /** Engine options, passed through (`reload` ones skip the "already there" check). */
  options?: Readonly<Record<string, unknown>>;
  /**
   * The page a `back` is for. It is dropped when the view already shows it
   * by the time it would run (the view's own swipe back got there first).
   */
  to?: string;
}

export type NavigationGateOutcome = 'run' | 'queued' | 'ignored';

export interface NavigationGateHost {
  /** The view is in a transition, a swipe or a page load. */
  busy(): boolean;
  /** Address on screen. */
  currentUrl(): string | undefined;
  /** Perform the request now. */
  run(request: MobileNavigationRequest): void;
}

export interface NavigationGate {
  request(request: MobileNavigationRequest): NavigationGateOutcome;
  /** The view may have finished; run what waits if it has. Returns whether the gate is idle. */
  settle(): boolean;
  /** Something runs or waits. */
  readonly active: boolean;
  /** Drop what runs and waits (the view goes away). */
  reset(): void;
}

function forcesReload(options: Readonly<Record<string, unknown>> | undefined): boolean {
  return !!options && (options.reloadAll === true || options.reloadCurrent === true || options.reloadPrevious === true);
}

function sameRequest(a: MobileNavigationRequest | null, b: MobileNavigationRequest): boolean {
  if (!a || a.kind !== b.kind) return false;
  if (a.kind === 'back') return a.to === undefined || b.to === undefined || sameMobileUrl(a.to, b.to);
  return sameMobileUrl(a.url, b.url) && forcesReload(a.options) === forcesReload(b.options);
}

export function createNavigationGate(host: NavigationGateHost): NavigationGate {
  let running: MobileNavigationRequest | null = null;
  let waiting: MobileNavigationRequest | null = null;

  function start(request: MobileNavigationRequest): NavigationGateOutcome {
    if (request.kind === 'navigate' && !forcesReload(request.options) && sameMobileUrl(request.url, host.currentUrl())) {
      return 'ignored';
    }
    if (request.kind === 'back' && request.to !== undefined && sameMobileUrl(request.to, host.currentUrl())) {
      return 'ignored';
    }
    running = request;
    host.run(request);
    return 'run';
  }

  const gate: NavigationGate = {
    request(request) {
      if (sameRequest(running, request) || sameRequest(waiting, request)) return 'ignored';
      if (running || host.busy()) {
        waiting = request;
        return 'queued';
      }
      return start(request);
    },

    settle() {
      if (host.busy()) return false;
      running = null;
      const next = waiting;
      waiting = null;
      if (next) {
        start(next);
        return running === null;
      }
      return true;
    },

    get active() {
      return running !== null || waiting !== null;
    },

    reset() {
      running = null;
      waiting = null;
    },
  };
  return gate;
}
