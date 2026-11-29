/**
 * Page lifecycle in a stack of pages.
 *
 * A page in the shell's view is mounted once and then enters and leaves many
 * times: covered by a pushed page, uncovered by a back swipe. `TMobilePage`
 * feeds these phases to a lifecycle it provides; anything inside the page
 * (and a consumer's own page component, through `providePageLifecycle`)
 * listens with the helpers below.
 *
 * Which phase to use for what:
 *
 * - **Refresh data when the page is back on screen in `onPageReenter`**
 *   (after the transition), never at `beforeIn`. During a back swipe the page
 *   underneath is already "entering" the moment the finger goes down; a
 *   refresh then re-lays the list under the finger and the page visibly jumps.
 * - **Stop following shared data in `onPageLeave`** (see `usePageSnapshot`):
 *   while a page animates out it is still on screen, and data it shares with
 *   the incoming page would change under it.
 */
import { inject, onScopeDispose, provide, readonly, ref, type InjectionKey, type Ref } from 'vue';

export type MobilePagePhase =
  /** Mounted into the view and initialised (once). */
  | 'init'
  /** Starts coming on screen (a push, or the first move of a back swipe). */
  | 'beforeIn'
  /** Fully on screen, transition finished. */
  | 'afterIn'
  /** Starts going off screen. */
  | 'beforeOut'
  /** Fully off screen. */
  | 'afterOut'
  /** A back swipe away from this page was cancelled: it stayed on screen. */
  | 'restore'
  /** About to be removed from the view for good. */
  | 'beforeRemove';

export interface MobilePageTransition {
  phase: MobilePagePhase;
  /** `forward` for a push, `backward` for a back navigation, `none` otherwise. */
  direction: 'forward' | 'backward' | 'none';
  /** The transition is driven by the user's finger (iOS swipe back). */
  swipeBack: boolean;
}

export type MobilePageListener = (transition: MobilePageTransition) => void;

export interface MobilePageLifecycle {
  /** Listen to one phase; returns the unsubscribe function. */
  on(phase: MobilePagePhase, listener: MobilePageListener): () => void;
  /** Feed a phase (the page component calls this). */
  emit(transition: MobilePageTransition): void;
  /** The page is the one on screen (between `afterIn`/`restore` and `beforeOut`). */
  readonly current: Readonly<Ref<boolean>>;
  /** How many times the page finished entering. */
  readonly visits: Readonly<Ref<number>>;
}

export const MOBILE_PAGE_LIFECYCLE_KEY: InjectionKey<MobilePageLifecycle> = Symbol('tnzi-mobile-page-lifecycle');

export function createPageLifecycle(): MobilePageLifecycle {
  const listeners = new Map<MobilePagePhase, Set<MobilePageListener>>();
  const current = ref(false);
  const visits = ref(0);
  return {
    on(phase, listener) {
      const set = listeners.get(phase) ?? new Set<MobilePageListener>();
      set.add(listener);
      listeners.set(phase, set);
      return () => set.delete(listener);
    },
    emit(transition) {
      if (transition.phase === 'afterIn') {
        visits.value += 1;
        current.value = true;
      }
      if (transition.phase === 'restore') current.value = true;
      if (transition.phase === 'beforeOut') current.value = false;
      for (const listener of [...(listeners.get(transition.phase) ?? [])]) listener(transition);
    },
    current: readonly(current),
    visits: readonly(visits),
  };
}

/** Create a lifecycle and provide it to the subtree (a page component calls this). */
export function providePageLifecycle(): MobilePageLifecycle {
  const lifecycle = createPageLifecycle();
  provide(MOBILE_PAGE_LIFECYCLE_KEY, lifecycle);
  return lifecycle;
}

/** The lifecycle of the page this component is in, or `null` outside a page. */
export function usePageLifecycle(): MobilePageLifecycle | null {
  return inject(MOBILE_PAGE_LIFECYCLE_KEY, null);
}

function listen(phase: MobilePagePhase, listener: MobilePageListener, lifecycle = usePageLifecycle()): void {
  if (!lifecycle) return;
  const off = lifecycle.on(phase, listener);
  onScopeDispose(off);
}

/** Every time the page is fully on screen (the first time included). */
export function onPageEnter(listener: MobilePageListener): void {
  listen('afterIn', listener);
}

/** When the page is back on screen after another page covered it (not the first time). */
export function onPageReenter(listener: MobilePageListener): void {
  const lifecycle = usePageLifecycle();
  listen('afterIn', (t) => {
    if (lifecycle && lifecycle.visits.value > 1) listener(t);
  }, lifecycle);
}

/** When the page starts going off screen. */
export function onPageLeave(listener: MobilePageListener): void {
  listen('beforeOut', listener);
}
