/**
 * useDeferredBusy - what a control shows while an operation runs, by how long it has run.
 *
 * Given whether something is busy, it answers two things:
 *   `disabled`     follows `busy` at once: the control refuses a second click from
 *                  the first instant, with nothing drawn for it.
 *   `showSpinner`  turns on only once the operation has lasted `delay` (200 ms by
 *                  default), so a quick save shows nothing at all; once on, it stays
 *                  on for at least `minDuration` (500 ms), so a spinner never flashes
 *                  by. Busy again while it is held, it simply stays on.
 *
 * The tiers it serves are in the design-system document (waiting feedback tiers).
 * The timers end with the effect scope (the component) that created them.
 *
 * Imports only `vue`: `@tnzi/ui-ai/controls` carries it.
 */
import { computed, getCurrentScope, onScopeDispose, readonly, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue';

/** How long an operation runs before its spinner shows. */
export const BUSY_SPINNER_DELAY_MS = 200;
/** The shortest time a spinner stays once shown. */
export const BUSY_SPINNER_MIN_DURATION_MS = 500;

export interface DeferredBusyOptions {
  /** Milliseconds of busy before the spinner shows (default 200). */
  delay?: number;
  /** Milliseconds the spinner stays at least, once shown (default 500). */
  minDuration?: number;
}

export interface DeferredBusy {
  /** True while busy, from the first instant. */
  disabled: Readonly<Ref<boolean>>;
  /** True once busy has lasted `delay`, held for at least `minDuration`. */
  showSpinner: Readonly<Ref<boolean>>;
}

function nonNegative(value: number | undefined, fallback: number): number {
  return typeof value === 'number' && Number.isFinite(value) && value >= 0 ? value : fallback;
}

export function useDeferredBusy(busy: MaybeRefOrGetter<boolean>, options: DeferredBusyOptions = {}): DeferredBusy {
  const delay = nonNegative(options.delay, BUSY_SPINNER_DELAY_MS);
  const minDuration = nonNegative(options.minDuration, BUSY_SPINNER_MIN_DURATION_MS);

  const disabled = computed(() => Boolean(toValue(busy)));
  const showSpinner = ref(false);
  let shownAt = 0;
  let showTimer: ReturnType<typeof setTimeout> | null = null;
  let hideTimer: ReturnType<typeof setTimeout> | null = null;

  function clearTimers(): void {
    if (showTimer !== null) clearTimeout(showTimer);
    if (hideTimer !== null) clearTimeout(hideTimer);
    showTimer = null;
    hideTimer = null;
  }

  function show(): void {
    showTimer = null;
    shownAt = Date.now();
    showSpinner.value = true;
  }

  function hide(): void {
    hideTimer = null;
    showSpinner.value = false;
  }

  watch(
    disabled,
    (isBusy) => {
      if (isBusy) {
        // Busy again while the spinner is held: keep it, drop the pending hide.
        if (hideTimer !== null) {
          clearTimeout(hideTimer);
          hideTimer = null;
        }
        if (showSpinner.value || showTimer !== null) return;
        if (delay === 0) show();
        else showTimer = setTimeout(show, delay);
        return;
      }
      // Done before the spinner showed: nothing was drawn, nothing to undo.
      if (showTimer !== null) {
        clearTimeout(showTimer);
        showTimer = null;
      }
      if (!showSpinner.value || hideTimer !== null) return;
      const remaining = minDuration - (Date.now() - shownAt);
      if (remaining <= 0) hide();
      else hideTimer = setTimeout(hide, remaining);
    },
    // Synchronous, so the timers count from the moment busy changed, not the next tick.
    { immediate: true, flush: 'sync' },
  );

  if (getCurrentScope()) onScopeDispose(clearTimers);

  return { disabled, showSpinner: readonly(showSpinner) };
}
