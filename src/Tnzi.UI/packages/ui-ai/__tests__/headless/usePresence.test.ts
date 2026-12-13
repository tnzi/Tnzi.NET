import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { effectScope, ref, type EffectScope } from 'vue';
import { usePresence, PRESENCE_IDLE_MS } from '../../src/headless/usePresence';

/** An input event as the browser would send it (`isTrusted` true), or as a script would. */
function input(type: string, trusted = true, target: EventTarget = document): void {
  const event = new Event(type, { bubbles: true });
  Object.defineProperty(event, 'isTrusted', { value: trusted });
  target.dispatchEvent(event);
}

/** Every presence a test makes is stopped after it, so a failed assertion cannot leak the shared listeners into the next test. */
let testScope: EffectScope;
const make = (options?: Parameters<typeof usePresence>[0]) => testScope.run(() => usePresence(options))!;

let visibility: DocumentVisibilityState = 'visible';
let focused = true;

function setVisibility(next: DocumentVisibilityState): void {
  visibility = next;
  document.dispatchEvent(new Event('visibilitychange'));
}

function blurWindow(): void {
  focused = false;
  window.dispatchEvent(new Event('blur'));
}

function focusWindow(): void {
  focused = true;
  window.dispatchEvent(new Event('focus'));
}

beforeEach(() => {
  testScope = effectScope();
  vi.useFakeTimers();
  visibility = 'visible';
  focused = true;
  vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => visibility);
  vi.spyOn(document, 'hasFocus').mockImplementation(() => focused);
});

afterEach(() => {
  testScope.stop();
  vi.restoreAllMocks();
  vi.useRealTimers();
});

describe('usePresence', () => {
  it('is absent before any input, even visible and focused', () => {
    const presence = make();
    expect(presence.present.value).toBe(false);
    expect(presence.lastInputAt.value).toBeNull();
    presence.dispose();
  });

  it('is present after a trusted input and records its time', () => {
    const presence = make();
    const before = Date.now();
    input('pointerdown');
    expect(presence.present.value).toBe(true);
    expect(presence.lastInputAt.value).toBe(before);
    presence.dispose();
  });

  it.each(['pointerdown', 'pointermove', 'wheel', 'keydown'])('counts a trusted %s', (type) => {
    const presence = make();
    input(type);
    expect(presence.present.value).toBe(true);
    presence.dispose();
  });

  it('ignores synthetic (untrusted) events', () => {
    const presence = make();
    input('pointerdown', false);
    input('keydown', false);
    input('wheel', false);
    expect(presence.present.value).toBe(false);
    expect(presence.lastInputAt.value).toBeNull();
    presence.dispose();
  });

  it('turns absent once visible but untouched for longer than the threshold', () => {
    const presence = make();
    input('keydown');
    vi.advanceTimersByTime(PRESENCE_IDLE_MS - 1);
    expect(presence.present.value).toBe(true);
    vi.advanceTimersByTime(1);
    expect(presence.present.value).toBe(false);
    presence.dispose();
  });

  it('takes a configurable, reactive threshold', () => {
    const idleMs = ref(10_000);
    const presence = make({ idleMs });
    input('keydown');
    vi.advanceTimersByTime(9_999);
    expect(presence.present.value).toBe(true);
    idleMs.value = 5_000;
    expect(presence.present.value).toBe(false);
    idleMs.value = 60_000;
    expect(presence.present.value).toBe(true);
    presence.dispose();
  });

  it('keeps a person present through input that arrived within the coalescing second', () => {
    const presence = make({ idleMs: 10_000 });
    input('pointerdown');
    const first = presence.lastInputAt.value;
    vi.advanceTimersByTime(500);
    input('pointerdown');
    expect(presence.lastInputAt.value).toBe(first);
    vi.advanceTimersByTime(9_500);
    expect(presence.present.value).toBe(true);
    expect(presence.lastInputAt.value).toBe(first! + 500);
    vi.advanceTimersByTime(500);
    expect(presence.present.value).toBe(false);
    presence.dispose();
  });

  it('turns absent at once when the page goes to the background, and back when it returns', () => {
    const presence = make();
    input('pointerdown');
    setVisibility('hidden');
    expect(presence.present.value).toBe(false);
    setVisibility('visible');
    expect(presence.present.value).toBe(true);
    presence.dispose();
  });

  it('turns absent when the window loses focus', () => {
    const presence = make();
    input('pointerdown');
    blurWindow();
    expect(presence.present.value).toBe(false);
    vi.advanceTimersByTime(0);
    expect(presence.present.value).toBe(false);
    focusWindow();
    expect(presence.present.value).toBe(true);
    presence.dispose();
  });

  it('stays focused when blur only moved focus into an iframe of the page', () => {
    const presence = make();
    input('pointerdown');
    window.dispatchEvent(new Event('blur'));
    vi.advanceTimersByTime(0);
    expect(presence.present.value).toBe(true);
    presence.dispose();
  });

  it('does not count pointer moves over an unfocused window', () => {
    focused = false;
    const presence = make();
    input('pointermove');
    expect(presence.lastInputAt.value).toBeNull();
    input('pointerdown');
    expect(presence.lastInputAt.value).not.toBeNull();
    presence.dispose();
  });

  it('is absent when focus cannot be told', () => {
    (document.hasFocus as unknown as { mockRestore(): void }).mockRestore();
    const original = document.hasFocus;
    Object.defineProperty(document, 'hasFocus', { value: undefined, configurable: true });
    try {
      const presence = make();
      input('pointerdown');
      expect(presence.present.value).toBe(false);
      presence.dispose();
    } finally {
      Object.defineProperty(document, 'hasFocus', { value: original, configurable: true, writable: true });
    }
  });

  it('is absent when visibility cannot be told', () => {
    vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => undefined as never);
    const presence = make();
    input('pointerdown');
    expect(presence.present.value).toBe(false);
    presence.dispose();
  });

  describe('whenPresent', () => {
    it('runs at once when present', () => {
      const presence = make();
      input('pointerdown');
      const callback = vi.fn();
      presence.whenPresent(callback);
      expect(callback).toHaveBeenCalledTimes(1);
      presence.dispose();
    });

    it('holds the callback while absent and runs it once when presence returns', () => {
      const presence = make();
      input('pointerdown');
      setVisibility('hidden');
      const callback = vi.fn();
      presence.whenPresent(callback);
      expect(callback).not.toHaveBeenCalled();

      setVisibility('visible');
      expect(callback).toHaveBeenCalledTimes(1);

      setVisibility('hidden');
      setVisibility('visible');
      expect(callback).toHaveBeenCalledTimes(1);
      presence.dispose();
    });

    it('waits for input after an idle spell', () => {
      const presence = make({ idleMs: 1_000 });
      const callback = vi.fn();
      presence.whenPresent(callback);
      vi.advanceTimersByTime(5_000);
      expect(callback).not.toHaveBeenCalled();
      input('wheel');
      expect(callback).toHaveBeenCalledTimes(1);
      presence.dispose();
    });

    it('runs every held callback even when one throws, and reports the error', () => {
      const report = vi.spyOn(globalThis, 'queueMicrotask').mockImplementation(() => {});
      const presence = make();
      const failing = vi.fn(() => {
        throw new Error('boom');
      });
      const next = vi.fn();
      presence.whenPresent(failing);
      presence.whenPresent(next);
      input('pointerdown');
      expect(failing).toHaveBeenCalledTimes(1);
      expect(next).toHaveBeenCalledTimes(1);
      expect(report).toHaveBeenCalledTimes(1);
    });

    it('can be cancelled before it runs', () => {
      const presence = make();
      const callback = vi.fn();
      const cancel = presence.whenPresent(callback);
      cancel();
      input('pointerdown');
      expect(callback).not.toHaveBeenCalled();
      presence.dispose();
    });

    it('drops pending callbacks when disposed', () => {
      const presence = make();
      const callback = vi.fn();
      presence.whenPresent(callback);
      presence.dispose();
      input('pointerdown');
      expect(callback).not.toHaveBeenCalled();
    });
  });

  describe('shared listeners', () => {
    it('installs one set of listeners for many callers and removes it with the last', () => {
      const add = vi.spyOn(document, 'addEventListener');
      const remove = vi.spyOn(document, 'removeEventListener');
      const windowAdd = vi.spyOn(window, 'addEventListener');
      const windowRemove = vi.spyOn(window, 'removeEventListener');

      const a = make();
      const added = add.mock.calls.length;
      expect(added).toBe(5);
      expect(windowAdd.mock.calls.map((c) => c[0]).sort()).toEqual(['blur', 'focus']);

      const scope = effectScope();
      const b = scope.run(() => usePresence({ idleMs: 1_000 }))!;
      expect(add.mock.calls.length).toBe(added);

      input('keydown');
      expect(a.present.value).toBe(true);
      expect(b.present.value).toBe(true);
      expect(a.lastInputAt.value).toBe(b.lastInputAt.value);

      a.dispose();
      expect(remove).not.toHaveBeenCalled();
      scope.stop();
      expect(remove.mock.calls.length).toBe(5);
      expect(windowRemove.mock.calls.map((c) => c[0]).sort()).toEqual(['blur', 'focus']);

      // A later caller starts afresh.
      const c = make();
      expect(c.lastInputAt.value).toBeNull();
      expect(add.mock.calls.length).toBe(10);
      c.dispose();
    });

    it('ignores a second dispose', () => {
      const a = make();
      const b = make();
      a.dispose();
      a.dispose();
      input('pointerdown');
      expect(b.present.value).toBe(true);
      b.dispose();
    });
  });
});
