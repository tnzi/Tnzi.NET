import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, ref, type EffectScope } from 'vue';
import {
  DEFAULT_DICTATION_SHORTCUT,
  ariaKeyShortcut,
  useDictationShortcut,
  type DictationMode,
} from '../../src/headless/useDictationShortcut';
import { matchesHotkey } from '../../src/headless/hotkey';

/** Ctrl+Shift+Space as the browser reports it. */
function comboDown(init: KeyboardEventInit = {}): KeyboardEvent {
  return new KeyboardEvent('keydown', {
    key: ' ',
    code: 'Space',
    ctrlKey: true,
    shiftKey: true,
    bubbles: true,
    cancelable: true,
    ...init,
  });
}
function spaceUp(): KeyboardEvent {
  return new KeyboardEvent('keyup', { key: ' ', code: 'Space', ctrlKey: true, shiftKey: true, bubbles: true });
}
function ctrlUp(): KeyboardEvent {
  return new KeyboardEvent('keyup', { key: 'Control', code: 'ControlLeft', shiftKey: true, bubbles: true });
}
function escape(): KeyboardEvent {
  return new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true });
}

let scopes: EffectScope[] = [];
let clock = 0;

function setup(mode: DictationMode = 'auto', extra: { enabled?: boolean; busy?: () => boolean } = {}) {
  const listening = ref(false);
  const start = vi.fn(() => {
    listening.value = true;
  });
  const stop = vi.fn(() => {
    listening.value = false;
  });
  const cancel = vi.fn(() => {
    listening.value = false;
  });
  const modeRef = ref<DictationMode>(mode);
  const enabled = ref(extra.enabled ?? true);
  const scope = effectScope();
  scopes.push(scope);
  const api = scope.run(() =>
    useDictationShortcut({
      shortcut: DEFAULT_DICTATION_SHORTCUT,
      mode: modeRef,
      enabled,
      isListening: () => listening.value,
      isBusy: extra.busy ?? (() => listening.value),
      start,
      stop,
      cancel,
      now: () => clock,
    }),
  )!;
  return { api, listening, start, stop, cancel, modeRef, enabled };
}

beforeEach(() => {
  vi.useFakeTimers();
  clock = 0;
});

afterEach(() => {
  for (const scope of scopes) scope.stop();
  scopes = [];
  vi.useRealTimers();
});

function advance(ms: number): void {
  clock += ms;
  vi.advanceTimersByTime(ms);
}

describe('the default shortcut', () => {
  it('is Ctrl+Shift+Space, matched by the package hotkey reader on every platform', () => {
    expect(matchesHotkey(comboDown(), DEFAULT_DICTATION_SHORTCUT, false)).toBe(true);
    expect(matchesHotkey(comboDown(), DEFAULT_DICTATION_SHORTCUT, true)).toBe(true);
    expect(matchesHotkey(comboDown({ shiftKey: false }), DEFAULT_DICTATION_SHORTCUT, false)).toBe(false);
    expect(matchesHotkey(comboDown({ altKey: true }), DEFAULT_DICTATION_SHORTCUT, false)).toBe(false);
  });

  it('is announced as Control+Shift+Space', () => {
    expect(ariaKeyShortcut(DEFAULT_DICTATION_SHORTCUT, false)).toBe('Control+Shift+Space');
    expect(ariaKeyShortcut(['mod', 'd'], true)).toBe('Meta+D');
    expect(ariaKeyShortcut(['mod', 'd'], false)).toBe('Control+D');
  });
});

describe('toggle mode', () => {
  it('starts on one press and stops on the next, however long each is held', () => {
    const { start, stop, listening } = setup('toggle');
    window.dispatchEvent(comboDown());
    advance(2000);
    window.dispatchEvent(spaceUp());
    expect(start).toHaveBeenCalledOnce();
    expect(listening.value).toBe(true);

    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());
    expect(stop).toHaveBeenCalledOnce();
    expect(listening.value).toBe(false);
  });

  it('consumes the shortcut so the page does not type a space', () => {
    setup('toggle');
    const event = comboDown();
    window.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
  });
});

describe('hold mode', () => {
  it('lasts while the shortcut is held and stops on release (of its key or a modifier)', () => {
    const { start, stop, api } = setup('hold');
    window.dispatchEvent(comboDown());
    expect(start).toHaveBeenCalledOnce();
    expect(api.isHolding.value).toBe(true);
    advance(100);
    window.dispatchEvent(spaceUp());
    expect(stop).toHaveBeenCalledOnce();
    expect(api.isHolding.value).toBe(false);

    window.dispatchEvent(comboDown());
    advance(100);
    window.dispatchEvent(ctrlUp());
    expect(stop).toHaveBeenCalledTimes(2);
  });
});

describe('auto mode', () => {
  it('a short press is a toggle: dictation goes on after release', () => {
    const { stop, listening, api } = setup('auto');
    window.dispatchEvent(comboDown());
    advance(150);
    window.dispatchEvent(spaceUp());
    expect(listening.value).toBe(true);
    expect(stop).not.toHaveBeenCalled();
    expect(api.isHolding.value).toBe(false);

    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());
    expect(stop).toHaveBeenCalledOnce();
  });

  it('a press held past 300 ms is a hold: release stops', () => {
    const { stop, api } = setup('auto');
    window.dispatchEvent(comboDown());
    advance(301);
    expect(api.isHolding.value).toBe(true);
    advance(500);
    window.dispatchEvent(spaceUp());
    expect(stop).toHaveBeenCalledOnce();
    expect(api.isHolding.value).toBe(false);
  });

  it('is the default', () => {
    const listening = ref(false);
    const scope = effectScope();
    scopes.push(scope);
    const stop = vi.fn(() => (listening.value = false));
    scope.run(() =>
      useDictationShortcut({
        shortcut: DEFAULT_DICTATION_SHORTCUT,
        enabled: true,
        isListening: () => listening.value,
        isBusy: () => listening.value,
        start: () => (listening.value = true),
        stop,
        cancel: () => undefined,
        now: () => clock,
      }),
    );
    window.dispatchEvent(comboDown());
    advance(400);
    window.dispatchEvent(spaceUp());
    expect(stop).toHaveBeenCalledOnce();
  });
});

describe('auto-repeat, blur and hidden page', () => {
  it('key auto-repeat never restarts or stops', () => {
    const { start, stop } = setup('auto');
    window.dispatchEvent(comboDown());
    for (let i = 0; i < 10; i += 1) {
      advance(30);
      window.dispatchEvent(comboDown({ repeat: true }));
    }
    expect(start).toHaveBeenCalledOnce();
    expect(stop).not.toHaveBeenCalled();
  });

  it('a second keydown without a release in between (a lost repeat flag) is ignored too', () => {
    const { start, stop } = setup('toggle');
    window.dispatchEvent(comboDown());
    window.dispatchEvent(comboDown());
    expect(start).toHaveBeenCalledOnce();
    expect(stop).not.toHaveBeenCalled();
  });

  it('the window losing focus ends a hold', () => {
    const { stop } = setup('hold');
    window.dispatchEvent(comboDown());
    window.dispatchEvent(new Event('blur'));
    expect(stop).toHaveBeenCalledOnce();
  });

  it('the page going hidden ends a hold', () => {
    const { stop } = setup('auto');
    window.dispatchEvent(comboDown());
    advance(500);
    const visibility = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    document.dispatchEvent(new Event('visibilitychange'));
    visibility.mockRestore();
    expect(stop).toHaveBeenCalledOnce();
  });

  it('blur does not end a toggle', () => {
    const { stop, listening } = setup('toggle');
    window.dispatchEvent(comboDown());
    window.dispatchEvent(new Event('blur'));
    expect(stop).not.toHaveBeenCalled();
    expect(listening.value).toBe(true);
  });
});

describe('Escape', () => {
  it('cancels a dictation and is consumed before the page sees it', () => {
    const { cancel } = setup('toggle');
    const pageEscape = vi.fn();
    document.addEventListener('keydown', pageEscape);
    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());

    const event = escape();
    document.body.dispatchEvent(event);
    document.removeEventListener('keydown', pageEscape);
    expect(cancel).toHaveBeenCalledOnce();
    expect(event.defaultPrevented).toBe(true);
    expect(pageEscape).not.toHaveBeenCalled();
  });

  it('cancels while the last words are still on their way (busy, not listening)', () => {
    const busy = ref(true);
    const { cancel } = setup('toggle', { busy: () => busy.value });
    document.body.dispatchEvent(escape());
    expect(cancel).toHaveBeenCalledOnce();
  });

  it('is left to the page when no dictation is under way', () => {
    const { cancel } = setup('toggle');
    const event = escape();
    document.body.dispatchEvent(event);
    expect(cancel).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });

  it('is left to an input method composing text', () => {
    const { cancel } = setup('toggle');
    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());
    const event = new KeyboardEvent('keydown', { key: 'Escape', isComposing: true, bubbles: true, cancelable: true });
    document.body.dispatchEvent(event);
    expect(cancel).not.toHaveBeenCalled();
  });
});

describe('enabled and ownership', () => {
  it('does nothing, and lets the key through, while disabled', () => {
    const { start } = setup('toggle', { enabled: false });
    const event = comboDown();
    window.dispatchEvent(event);
    expect(start).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });

  it('belongs to the instance that took it last, and goes back when that one is gone', () => {
    const first = setup('toggle');
    const second = setup('toggle');
    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());
    expect(second.start).toHaveBeenCalledOnce();
    expect(first.start).not.toHaveBeenCalled();

    second.listening.value = false;
    scopes.pop()!.stop();
    window.dispatchEvent(comboDown());
    window.dispatchEvent(spaceUp());
    expect(first.start).toHaveBeenCalledOnce();
  });

  it('stops listening to the keyboard once its scope is gone', () => {
    const { start } = setup('toggle');
    scopes.pop()!.stop();
    window.dispatchEvent(comboDown());
    expect(start).not.toHaveBeenCalled();
  });
});

describe('key events with no key (Chrome autofill)', () => {
  it('neither starts nor stops dictation', () => {
    const { start, stop, api } = setup('hold');
    window.dispatchEvent(new Event('keydown'));
    expect(start).not.toHaveBeenCalled();
    window.dispatchEvent(comboDown());
    expect(api.isHolding.value).toBe(true);
    window.dispatchEvent(new Event('keyup'));
    expect(stop).not.toHaveBeenCalled();
    expect(api.isHolding.value).toBe(true);
  });
});
