/**
 * usePageSnapshot - a page's own copy of data that other pages share.
 *
 * Two pages in the stack can show one piece of state (two conversation pages
 * reading one store). During a transition both are on screen: the page
 * animating out still shows, and when the incoming page changes the shared
 * data, the outgoing one changes with it mid-animation.
 *
 * The snapshot follows `source` while the page is on screen, freezes a copy
 * when the page starts leaving, and follows again once the page is fully back
 * (`afterIn`, or a cancelled back swipe). Outside a page it simply follows.
 *
 * The frozen value is a deep copy (`clone`, default `structuredClone` of the
 * raw value), because state mutated in place would otherwise change under the
 * frozen reference too. Pass `clone: v => v` for immutable data.
 */
import { computed, getCurrentScope, onScopeDispose, shallowRef, toRaw, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue';
import { usePageLifecycle, type MobilePageLifecycle } from './page-lifecycle';

export interface UsePageSnapshotOptions<T> {
  clone?: (value: T) => T;
  /** Defaults to the lifecycle of the page this component is in. */
  lifecycle?: MobilePageLifecycle | null;
}

function defaultClone<T>(value: T): T {
  if (value === null || typeof value !== 'object') return value;
  try {
    return structuredClone(toRaw(value));
  } catch {
    // Not cloneable (functions, class instances with private state): the
    // reference is frozen instead, which still holds for replaced values.
    return value;
  }
}

export function usePageSnapshot<T>(source: MaybeRefOrGetter<T>, options: UsePageSnapshotOptions<T> = {}): ComputedRef<T> {
  const lifecycle = options.lifecycle === undefined ? usePageLifecycle() : options.lifecycle;
  const clone = options.clone ?? defaultClone;
  const frozen = shallowRef<{ value: T } | null>(null);

  if (lifecycle) {
    const thaw = () => {
      frozen.value = null;
    };
    const offs = [
      lifecycle.on('beforeOut', () => {
        frozen.value = { value: clone(toValue(source)) };
      }),
      lifecycle.on('afterIn', thaw),
      lifecycle.on('restore', thaw),
    ];
    if (getCurrentScope()) onScopeDispose(() => offs.forEach(off => off()));
  }

  return computed(() => (frozen.value ? frozen.value.value : toValue(source)));
}
