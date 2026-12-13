/**
 * useDeferredBusy: `disabled` follows busy at once; `showSpinner` waits for the
 * delay, then stays at least the minimum, so a quick operation shows nothing and
 * a shown spinner never flashes by.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, ref } from 'vue';
import { BUSY_SPINNER_DELAY_MS, BUSY_SPINNER_MIN_DURATION_MS, useDeferredBusy } from '../../src/headless/useDeferredBusy';

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

function setup(initial = false, options?: Parameters<typeof useDeferredBusy>[1]) {
  const busy = ref(initial);
  const scope = effectScope();
  const state = scope.run(() => useDeferredBusy(busy, options))!;
  return { busy, scope, ...state };
}

describe('useDeferredBusy', () => {
  it('defaults to a 200 ms delay and a 500 ms minimum', () => {
    expect(BUSY_SPINNER_DELAY_MS).toBe(200);
    expect(BUSY_SPINNER_MIN_DURATION_MS).toBe(500);
  });

  it('disables at once and never shows a spinner for a 50 ms operation', () => {
    const { busy, disabled, showSpinner } = setup();
    busy.value = true;
    expect(disabled.value).toBe(true);
    expect(showSpinner.value).toBe(false);
    vi.advanceTimersByTime(50);
    busy.value = false;
    expect(disabled.value).toBe(false);
    vi.advanceTimersByTime(2000);
    expect(showSpinner.value).toBe(false);
  });

  it('shows the spinner at 200 ms of a 2 s operation and hides it when the operation ends', () => {
    const { busy, showSpinner } = setup();
    busy.value = true;
    vi.advanceTimersByTime(199);
    expect(showSpinner.value).toBe(false);
    vi.advanceTimersByTime(1);
    expect(showSpinner.value).toBe(true);
    vi.advanceTimersByTime(1800);
    busy.value = false;
    expect(showSpinner.value).toBe(false);
  });

  it('keeps a spinner that just appeared for at least 500 ms', () => {
    const { busy, disabled, showSpinner } = setup();
    busy.value = true;
    vi.advanceTimersByTime(210);
    expect(showSpinner.value).toBe(true);
    busy.value = false;
    expect(disabled.value).toBe(false);
    vi.advanceTimersByTime(489);
    expect(showSpinner.value).toBe(true);
    vi.advanceTimersByTime(1);
    expect(showSpinner.value).toBe(false);
  });

  it('stays on, without restarting, when busy again while the spinner is held', () => {
    const { busy, showSpinner } = setup();
    busy.value = true;
    vi.advanceTimersByTime(200);
    busy.value = false;
    vi.advanceTimersByTime(100);
    busy.value = true;
    vi.advanceTimersByTime(1000);
    expect(showSpinner.value).toBe(true);
    busy.value = false;
    expect(showSpinner.value).toBe(false);
  });

  it('counts the delay afresh after a quick operation', () => {
    const { busy, showSpinner } = setup();
    busy.value = true;
    vi.advanceTimersByTime(150);
    busy.value = false;
    busy.value = true;
    vi.advanceTimersByTime(150);
    expect(showSpinner.value).toBe(false);
    vi.advanceTimersByTime(50);
    expect(showSpinner.value).toBe(true);
  });

  it('starts counting when created busy, and takes its own timings', () => {
    const { showSpinner } = setup(true, { delay: 1000, minDuration: 0 });
    vi.advanceTimersByTime(999);
    expect(showSpinner.value).toBe(false);
    vi.advanceTimersByTime(1);
    expect(showSpinner.value).toBe(true);
  });

  it('shows at once with a zero delay and falls back on invalid timings', () => {
    expect(setup(true, { delay: 0 }).showSpinner.value).toBe(true);
    const { showSpinner } = setup(true, { delay: -5, minDuration: Number.NaN });
    vi.advanceTimersByTime(199);
    expect(showSpinner.value).toBe(false);
    vi.advanceTimersByTime(1);
    expect(showSpinner.value).toBe(true);
  });

  it('drops its timers with its scope', () => {
    const { busy, scope, showSpinner } = setup();
    busy.value = true;
    scope.stop();
    vi.advanceTimersByTime(1000);
    expect(showSpinner.value).toBe(false);
    expect(vi.getTimerCount()).toBe(0);
  });
});
