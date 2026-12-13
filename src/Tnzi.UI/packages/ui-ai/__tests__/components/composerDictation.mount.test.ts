/**
 * TThreadComposer dictation, mounted: the recording engine (`transcribe`),
 * the shortcut and its modes, Escape, sending during a dictation, silence
 * auto-stop and the failed-transcription notice. The pieces have their own
 * unit tests (useVoiceInput*, useDictationShortcut, dictation-text,
 * voice-silence); these check the composer puts them together.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import type { TranscribeAudio } from '../../src/headless/useVoiceInput';
import { installFakeMedia, type FakeMedia } from '../support/fake-media';

const { default: TThreadComposer } = await import('../../src/components/chat/TThreadComposer.vue');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;
let media: FakeMedia;

interface Mounted {
  el: HTMLElement;
  text: { value: string };
  send: ReturnType<typeof vi.fn>;
}

function mount(props: Record<string, unknown> = {}, initial = ''): Mounted {
  const text = ref(initial);
  const send = vi.fn();
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(
    defineComponent({
      setup: () => () =>
        h(TThreadComposer as never, {
          modelValue: text.value,
          'onUpdate:modelValue': (v: string) => (text.value = v),
          onSend: (t: string) => {
            send(t);
            text.value = '';
          },
          ...props,
        }),
    }),
  );
  app.mount(host);
  return { el: host, text, send };
}

const flush = async () => {
  await vi.advanceTimersByTimeAsync(0);
  await nextTick();
};

const primary = (el: HTMLElement) => el.querySelector('.t-thread-composer__send') as HTMLButtonElement;
const textarea = (el: HTMLElement) => el.querySelector('textarea') as HTMLTextAreaElement;
const enter = () => new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
const escape = () => new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true });
const shortcutDown = (init: KeyboardEventInit = {}) =>
  new KeyboardEvent('keydown', { key: ' ', code: 'Space', ctrlKey: true, shiftKey: true, bubbles: true, cancelable: true, ...init });
const shortcutUp = () => new KeyboardEvent('keyup', { key: ' ', code: 'Space', ctrlKey: true, shiftKey: true, bubbles: true });

/** A short press of the shortcut (a toggle): the way to dictate into a box that already has text. */
function pressShortcut(): void {
  window.dispatchEvent(shortcutDown());
  window.dispatchEvent(shortcutUp());
}

/** Put the caret at `at` in the textarea, as a click would. */
function caretAt(el: HTMLElement, at: number): void {
  const input = textarea(el);
  input.focus();
  input.setSelectionRange(at, at);
  input.dispatchEvent(new Event('click'));
}

beforeEach(() => {
  vi.useFakeTimers();
  media = installFakeMedia();
});

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('dictation by upload', () => {
  it('records, shows the wait while transcribing, and inserts the text where the caret was', async () => {
    let resolve!: (text: string) => void;
    const transcribe = vi.fn<TranscribeAudio>(() => new Promise((r) => (resolve = r)));
    const { el, text } = mount({ transcribe }, 'Please the report');
    await flush();
    caretAt(el, 7);
    pressShortcut();
    await flush();
    expect(primary(el).dataset.action).toBe('end-dictation');

    primary(el).click();
    await flush();
    expect(primary(el).dataset.action).toBe('transcribing');
    expect(primary(el).disabled).toBe(true);
    expect(primary(el).getAttribute('aria-label')).toBe(en.composer.transcribing);
    expect(transcribe).toHaveBeenCalledOnce();

    resolve('review');
    await flush();
    expect(text.value).toBe('Please review the report');
    expect(primary(el).dataset.action).toBe('send');
  });

  it('uses the browser recogniser without transcribe', async () => {
    let created = 0;
    vi.stubGlobal(
      'SpeechRecognition',
      class {
        constructor() {
          created += 1;
        }
        start() {}
        stop() {}
      },
    );
    const { el } = mount();
    await flush();
    primary(el).click();
    await flush();
    expect(created).toBe(1);
    expect(media.getUserMedia).not.toHaveBeenCalled();
  });
});

describe('sending during a dictation', () => {
  it('Enter while recording ends it, waits for the transcription and sends the message with the last sentence', async () => {
    let resolve!: (text: string) => void;
    const transcribe = vi.fn<TranscribeAudio>(() => new Promise((r) => (resolve = r)));
    const { el, send } = mount({ transcribe }, 'First line.');
    await flush();
    caretAt(el, 11);
    pressShortcut();
    await flush();

    textarea(el).dispatchEvent(enter());
    await flush();
    expect(send).not.toHaveBeenCalled();
    expect(media.latestRecorder().state).toBe('inactive');

    resolve('And the last sentence.');
    await flush();
    expect(send).toHaveBeenCalledExactlyOnceWith('First line. And the last sentence.');
  });

  it('Enter while the transcription is pending waits for it, then sends', async () => {
    let resolve!: (text: string) => void;
    const { el, send } = mount({ transcribe: () => new Promise<string>((r) => (resolve = r)) });
    await flush();
    primary(el).click();
    await flush();
    primary(el).click();
    await flush();
    textarea(el).dispatchEvent(enter());
    await flush();
    expect(send).not.toHaveBeenCalled();
    resolve('hello');
    await flush();
    expect(send).toHaveBeenCalledExactlyOnceWith('hello');
  });

  it('a failed transcription holds the message back: the text stays and Retry is offered', async () => {
    const { el, send, text } = mount({ transcribe: async () => Promise.reject(new Error('503')) }, 'Draft');
    await flush();
    caretAt(el, 5);
    pressShortcut();
    await flush();
    textarea(el).dispatchEvent(enter());
    await flush();
    expect(send).not.toHaveBeenCalled();
    expect(text.value).toBe('Draft');
    expect(el.querySelector('.t-thread-composer__transcribe-failed')).not.toBeNull();
  });
});

describe('Escape', () => {
  it('cancels a recording, restores the text from before it, and is not seen by the page', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => 'never');
    const pageEscape = vi.fn();
    document.addEventListener('keydown', pageEscape);
    const { el, text } = mount({ transcribe }, 'Keep me');
    await flush();
    pressShortcut();
    await flush();
    text.value = 'Keep me plus typing';
    await flush();

    const event = escape();
    textarea(el).dispatchEvent(event);
    await flush();
    document.removeEventListener('keydown', pageEscape);
    expect(event.defaultPrevented).toBe(true);
    expect(pageEscape).not.toHaveBeenCalled();
    expect(text.value).toBe('Keep me');
    expect(transcribe).not.toHaveBeenCalled();
    expect(primary(el).dataset.action).toBe('send');
  });

  it('cancels the browser recogniser and takes its words back out', async () => {
    let instance: { onresult: ((e: unknown) => void) | null; aborted: boolean } | null = null;
    vi.stubGlobal(
      'SpeechRecognition',
      class {
        onresult: ((e: unknown) => void) | null = null;
        aborted = false;
        constructor() {
          // eslint-disable-next-line @typescript-eslint/no-this-alias
          instance = this;
        }
        start() {}
        stop() {}
        abort() {
          this.aborted = true;
        }
      },
    );
    const { el, text } = mount({}, 'Hi');
    await flush();
    caretAt(el, 2);
    pressShortcut();
    instance!.onresult!({ results: [Object.assign([{ transcript: 'there' }], { isFinal: false })] });
    await flush();
    expect(text.value).toBe('Hi there');

    textarea(el).dispatchEvent(escape());
    await flush();
    expect(text.value).toBe('Hi');
    expect(instance!.aborted).toBe(true);
    instance!.onresult!({ results: [Object.assign([{ transcript: 'there again' }], { isFinal: true })] });
    await flush();
    expect(text.value).toBe('Hi');
  });

  it('cancels a pending send along with the dictation', async () => {
    let resolve!: (text: string) => void;
    const { el, send } = mount({ transcribe: () => new Promise<string>((r) => (resolve = r)) }, 'x');
    await flush();
    pressShortcut();
    await flush();
    textarea(el).dispatchEvent(enter());
    await flush();
    textarea(el).dispatchEvent(escape());
    resolve('late');
    await flush();
    expect(send).not.toHaveBeenCalled();
  });
});

describe('the failed-transcription notice', () => {
  it('says so with Retry; a retry that works inserts the words where they were going and closes it', async () => {
    const transcribe = vi
      .fn<TranscribeAudio>()
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValueOnce('second try');
    const { el, text } = mount({ transcribe }, 'Start end');
    await flush();
    caretAt(el, 5);
    pressShortcut();
    await flush();
    primary(el).click();
    await flush();
    const notice = el.querySelector('.t-thread-composer__transcribe-failed')!;
    expect(notice.textContent).toContain(en.composer.transcriptionFailed);

    (el.querySelector('[data-action="retry-transcription"]') as HTMLButtonElement).click();
    await flush();
    expect(text.value).toBe('Start second try end');
    expect(el.querySelector('.t-thread-composer__transcribe-failed')).toBeNull();
  });

  it('closing it drops the recording', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => Promise.reject(new Error('down')));
    const { el } = mount({ transcribe });
    await flush();
    primary(el).click();
    await flush();
    primary(el).click();
    await flush();
    (el.querySelector('[data-action="discard-transcription"]') as HTMLButtonElement).click();
    await flush();
    expect(el.querySelector('.t-thread-composer__transcribe-failed')).toBeNull();
    expect(transcribe).toHaveBeenCalledOnce();
  });
});

describe('the shortcut', () => {
  it('toggle: Ctrl+Shift+Space starts and the next press ends, with the words inserted', async () => {
    const { el, text } = mount({ transcribe: async () => 'by keyboard', dictationMode: 'toggle' });
    await flush();
    textarea(el).dispatchEvent(shortcutDown());
    textarea(el).dispatchEvent(shortcutUp());
    await flush();
    expect(primary(el).dataset.action).toBe('end-dictation');
    await vi.advanceTimersByTimeAsync(2000);
    textarea(el).dispatchEvent(shortcutDown());
    textarea(el).dispatchEvent(shortcutUp());
    await flush();
    expect(text.value).toBe('by keyboard');
  });

  it('hold: letting go ends it', async () => {
    const { el, text } = mount({ transcribe: async () => 'held', dictationMode: 'hold' });
    await flush();
    window.dispatchEvent(shortcutDown());
    await vi.advanceTimersByTimeAsync(800);
    window.dispatchEvent(shortcutUp());
    await flush();
    expect(text.value).toBe('held');
  });

  it('auto: a long press is a hold, a short one a toggle', async () => {
    const { el } = mount({ transcribe: async () => '' });
    await flush();
    window.dispatchEvent(shortcutDown());
    await vi.advanceTimersByTimeAsync(100);
    window.dispatchEvent(shortcutUp());
    await flush();
    expect(primary(el).dataset.action).toBe('end-dictation');
    window.dispatchEvent(shortcutDown());
    window.dispatchEvent(shortcutUp());
    await flush();
    expect(primary(el).dataset.action).not.toBe('end-dictation');

    window.dispatchEvent(shortcutDown());
    await vi.advanceTimersByTimeAsync(500);
    expect(primary(el).dataset.action).toBe('end-dictation');
    window.dispatchEvent(shortcutUp());
    await flush();
    expect(primary(el).dataset.action).not.toBe('end-dictation');
  });

  it('auto-repeat does not restart a dictation', async () => {
    const { el } = mount({ transcribe: async () => '' });
    await flush();
    window.dispatchEvent(shortcutDown());
    for (let i = 0; i < 5; i += 1) window.dispatchEvent(shortcutDown({ repeat: true }));
    await flush();
    expect(media.getUserMedia).toHaveBeenCalledOnce();
  });

  it('is named on the button and announced to assistive technology', async () => {
    const { el } = mount({ transcribe: async () => '' });
    await flush();
    expect(primary(el).getAttribute('title')).toBe(`${en.composer.voiceInput} (Ctrl+Shift+Space)`);
    expect(primary(el).getAttribute('aria-keyshortcuts')).toBe('Control+Shift+Space');
  });

  it('false turns it off', async () => {
    const { el } = mount({ transcribe: async () => '', dictationShortcut: false });
    await flush();
    window.dispatchEvent(shortcutDown());
    await flush();
    expect(media.getUserMedia).not.toHaveBeenCalled();
    expect(primary(el).hasAttribute('aria-keyshortcuts')).toBe(false);
  });
});

describe('silence auto-stop', () => {
  it('stops after 60 s without speech by default, inserts what was said and says why', async () => {
    const { el, text } = mount({ transcribe: async () => 'what I said' });
    await flush();
    primary(el).click();
    await flush();
    media.amplitude = 0.001;
    await vi.advanceTimersByTimeAsync(1000);
    media.amplitude = 0.1;
    await vi.advanceTimersByTimeAsync(2000);
    media.amplitude = 0.001;
    await vi.advanceTimersByTimeAsync(59_000);
    expect(primary(el).dataset.action).toBe('end-dictation');
    await vi.advanceTimersByTimeAsync(1_500);
    await flush();
    expect(text.value).toBe('what I said');
    const notice = el.querySelector('.t-thread-composer__auto-stop')!;
    expect(notice.textContent).toContain('60 seconds');
  });

  it('never stops when off', async () => {
    const { el } = mount({ transcribe: async () => '', dictationSilenceStop: 'off' });
    await flush();
    primary(el).click();
    await flush();
    media.amplitude = 0;
    await vi.advanceTimersByTimeAsync(5 * 60 * 1000);
    expect(primary(el).dataset.action).toBe('end-dictation');
    expect(el.querySelector('.t-thread-composer__auto-stop')).toBeNull();
  });

  it('takes 30 s when set so', async () => {
    const { el } = mount({ transcribe: async () => '', dictationSilenceStop: 30 });
    await flush();
    primary(el).click();
    await flush();
    await vi.advanceTimersByTimeAsync(30_200);
    await flush();
    expect(primary(el).dataset.action).not.toBe('end-dictation');
    expect(el.querySelector('.t-thread-composer__auto-stop')!.textContent).toContain('30 seconds');
  });

  it('is not active while the shortcut is held', async () => {
    const { el } = mount({ transcribe: async () => '', dictationSilenceStop: 30, dictationMode: 'hold' });
    await flush();
    window.dispatchEvent(shortcutDown());
    await vi.advanceTimersByTimeAsync(90_000);
    expect(primary(el).dataset.action).toBe('end-dictation');
    window.dispatchEvent(shortcutUp());
    await flush();
    expect(primary(el).dataset.action).not.toBe('end-dictation');
  });
});
