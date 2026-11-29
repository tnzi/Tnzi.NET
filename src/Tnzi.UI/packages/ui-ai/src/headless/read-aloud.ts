/**
 * Read aloud: the speaker button under an assistant message.
 *
 * The framework owns the button, its playing / stopped state and the rule that
 * one message is read at a time; the voice is the app's. An app opts in by
 * providing a `TtsAdapter` (`provideReadAloud(adapter)`, or `TChatApp`'s
 * `readAloud` prop); without one no message shows the button.
 * `createBrowserTts()` is a ready adapter on the browser's `speechSynthesis`.
 *
 *   const tts: TtsAdapter = {
 *     async speak(text, { signal }) { await playFromMyServer(text, signal) },
 *   }
 *
 * `speak` resolves when the reading ends and should stop when `signal` aborts
 * (the user pressed stop, or started reading another message). A rejection is
 * the end of that reading too; the button goes back to its resting state.
 */
import { inject, provide, readonly, ref, type InjectionKey, type Ref } from 'vue';

export interface TtsSpeakOptions {
  /** Aborted when the reading must stop. */
  signal: AbortSignal;
  /** The language of the text, when known (`zh-CN`, `en`). */
  lang?: string;
}

export interface TtsAdapter {
  /** Reads `text` aloud; resolves when it is done or stopped. */
  speak(text: string, options: TtsSpeakOptions): Promise<void>;
}

export interface ReadAloudController {
  /** The id of the message being read, or null. */
  readonly speakingId: Readonly<Ref<string | null>>;
  /** Reads a message, or stops it when it is the one being read. Another reading stops first. */
  toggle(id: string, text: string, lang?: string): void;
  /** Stops whatever is being read. */
  stop(): void;
}

export const READ_ALOUD_KEY: InjectionKey<ReadAloudController> = Symbol('tnzi-ai-read-aloud');

/** A controller over an adapter: one reading at a time. */
export function createReadAloud(adapter: TtsAdapter): ReadAloudController {
  const speakingId = ref<string | null>(null);
  let current: AbortController | null = null;

  function stop(): void {
    current?.abort();
    current = null;
    speakingId.value = null;
  }

  function toggle(id: string, text: string, lang?: string): void {
    if (speakingId.value === id) {
      stop();
      return;
    }
    stop();
    const spoken = text.trim();
    if (!spoken) return;
    const controller = new AbortController();
    current = controller;
    speakingId.value = id;
    const finish = (): void => {
      if (current !== controller) return;
      current = null;
      speakingId.value = null;
    };
    adapter.speak(spoken, { signal: controller.signal, lang }).then(finish, finish);
  }

  return { speakingId: readonly(speakingId), toggle, stop };
}

/** Makes read aloud available to the messages below (no adapter, no button). */
export function provideReadAloud(adapter: TtsAdapter | null | undefined): ReadAloudController | null {
  const controller = adapter ? createReadAloud(adapter) : null;
  if (controller) provide(READ_ALOUD_KEY, controller);
  return controller;
}

/** The controller a message's speaker button uses, or null when the app has no voice. */
export function useReadAloud(): ReadAloudController | null {
  return inject(READ_ALOUD_KEY, null);
}

export interface BrowserTtsOptions {
  /** Speech rate (1 is normal). */
  rate?: number;
  /** Picks a voice for the text's language; the browser's default otherwise. */
  pickVoice?: (voices: readonly SpeechSynthesisVoice[], lang: string | undefined) => SpeechSynthesisVoice | undefined;
}

/**
 * The browser's own voice (`speechSynthesis`). Null where the browser has none,
 * so `provideReadAloud(createBrowserTts())` shows no button there.
 */
export function createBrowserTts(options: BrowserTtsOptions = {}): TtsAdapter | null {
  if (typeof window === 'undefined' || !window.speechSynthesis || typeof SpeechSynthesisUtterance === 'undefined') {
    return null;
  }
  const synth = window.speechSynthesis;
  return {
    speak(text, { signal, lang }) {
      return new Promise<void>((resolve) => {
        if (signal.aborted) {
          resolve();
          return;
        }
        const utterance = new SpeechSynthesisUtterance(text);
        if (lang) utterance.lang = lang;
        if (options.rate) utterance.rate = options.rate;
        const voice = options.pickVoice?.(synth.getVoices(), lang);
        if (voice) utterance.voice = voice;
        const done = (): void => {
          signal.removeEventListener('abort', onAbort);
          resolve();
        };
        const onAbort = (): void => {
          synth.cancel();
          done();
        };
        utterance.onend = done;
        utterance.onerror = done;
        signal.addEventListener('abort', onAbort, { once: true });
        synth.cancel();
        synth.speak(utterance);
      });
    },
  };
}

/**
 * A message's markdown as words to read: no code blocks, no markup, links read
 * by their text, one space between lines.
 */
export function readableText(markdown: string): string {
  return markdown
    .replace(/```[\s\S]*?```/g, ' ')
    .replace(/`([^`]*)`/g, '$1')
    .replace(/!\[[^\]]*\]\([^)]*\)/g, ' ')
    .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/^\s{0,3}(#{1,6}|>|[-*+]|\d+[.)])\s+/gm, '')
    .replace(/^\s*\|?[-:| ]+\|?\s*$/gm, ' ')
    .replace(/\|/g, ' ')
    .replace(/(\*\*|__|\*|_|~~)(\S[\s\S]*?\S|\S)\1/g, '$2')
    .replace(/\s+/g, ' ')
    .trim();
}
