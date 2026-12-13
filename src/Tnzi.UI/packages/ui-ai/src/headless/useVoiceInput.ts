import {
  computed,
  getCurrentScope,
  isRef,
  onScopeDispose,
  readonly,
  ref,
  shallowRef,
  toValue,
  type MaybeRefOrGetter,
  type Ref,
} from 'vue';
import {
  DEFAULT_MAX_RECORDING_MS,
  closeLevelContext,
  openLevelContext,
  recordingAvailable,
  startRecording,
  type RecordedAudio,
  type Recording,
  type RecordingAutoStopReason,
  type TranscribeAudio,
} from './voice-recording';

export type { RecordingAutoStopReason, TranscribeAudio, TranscribeContext } from './voice-recording';

// ---------------------------------------------------------------------------
// Web Speech API - local type subset
//
// `lib.dom.d.ts` ships partial Web Speech declarations whose presence varies
// across TS releases (`SpeechRecognitionEvent` / `SpeechRecognitionErrorEvent`
// in particular). Declaring the minimal shape we actually consume keeps this
// composable typecheck-safe regardless of the host lib version.
// ---------------------------------------------------------------------------

interface SpeechRecognitionAlternativeLike {
  readonly transcript: string;
  readonly confidence: number;
}

interface SpeechRecognitionResultLike {
  readonly isFinal: boolean;
  readonly length: number;
  readonly [index: number]: SpeechRecognitionAlternativeLike;
}

interface SpeechRecognitionResultListLike {
  readonly length: number;
  readonly [index: number]: SpeechRecognitionResultLike;
}

interface SpeechRecognitionEventLike extends Event {
  readonly results: SpeechRecognitionResultListLike;
  readonly resultIndex: number;
}

interface SpeechRecognitionErrorEventLike extends Event {
  readonly error: string;
  readonly message?: string;
}

interface SpeechRecognitionLike {
  continuous: boolean;
  interimResults: boolean;
  lang: string;
  onstart: (() => void) | null;
  onresult: ((event: SpeechRecognitionEventLike) => void) | null;
  onerror: ((event: SpeechRecognitionErrorEventLike) => void) | null;
  onend: (() => void) | null;
  start(): void;
  stop(): void;
  abort?(): void;
}

type SpeechRecognitionCtor = new () => SpeechRecognitionLike;

// ---------------------------------------------------------------------------
// Public types
// ---------------------------------------------------------------------------

/**
 * Why voice input stopped, one value per thing the user can do about it. A
 * component turns it into a sentence in the current language (`TThreadComposer`
 * reads `composer.voice*` from the package dictionary).
 *
 * - `mic-blocked`: the microphone is blocked for this site (the browser
 *   remembers a "Block"); the user changes it in the site settings.
 * - `mic-not-granted`: the microphone was refused without a remembered block:
 *   the permission prompt was dismissed, or the browser or the app hosting the
 *   page refused without asking.
 * - `service-not-allowed`: the microphone is allowed, but the browser does not
 *   allow its speech recognition service here.
 * - `no-microphone`: no microphone could be opened (none connected, or another
 *   app holds it).
 * - `network`: the speech service could not be reached. Browsers that expose
 *   the API without shipping the service (embedded webviews) fail this way.
 * - `no-speech`: nothing was heard before the recogniser gave up.
 * - `language-not-supported`: the service does not recognise `lang`.
 * - `aborted`: the browser cut the session short.
 * - `unavailable`: anything else, or the recogniser refused to start.
 *
 * A failed transcription (the recording engine) is not one of these: the
 * recording is kept for a retry (`hasFailedTranscription`, `retry`).
 */
export type VoiceInputErrorCode =
  | 'mic-blocked'
  | 'mic-not-granted'
  | 'service-not-allowed'
  | 'no-microphone'
  | 'network'
  | 'no-speech'
  | 'language-not-supported'
  | 'aborted'
  | 'unavailable';

/**
 * How dictation turns speech into text.
 *
 * - `recording`: the microphone is recorded with `MediaRecorder` and the audio
 *   goes to the consumer's `transcribe` once, when the dictation ends. Used when
 *   `transcribe` is given and the page can record.
 * - `recognition`: the browser's own speech recognition, words arriving as
 *   they are spoken.
 */
export type VoiceInputEngine = 'recording' | 'recognition';

/**
 * How a dictation ended, as `finish()` reports it.
 *
 * - `delivered`: every word that will come has come (possibly none).
 * - `failed`: the transcription failed; the recording is held for `retry()`.
 * - `cancelled`: `cancel()` dropped it.
 */
export type VoiceFinishOutcome = 'delivered' | 'failed' | 'cancelled';

export interface UseVoiceInputOptions {
  /** BCP 47 language tag (default: 'en-US'). Read each time dictation starts, so a ref or getter follows changes. */
  lang?: MaybeRefOrGetter<string | null | undefined>;
  /** Continuous recognition mode (default: false). The browser recogniser only. */
  continuous?: boolean;
  /**
   * Callback invoked each time words arrive. The browser recogniser calls it as
   * it hears (`isFinal` false until the phrase is settled), with everything
   * heard in this dictation so far; the recording engine calls it once, with
   * the transcription (`isFinal` true), and not when it is empty.
   */
  onResult?: (transcript: string, isFinal: boolean) => void;
  /** Recording engine: a transcription failed and its recording is now the held one (`retry`, `discardFailed`). */
  onTranscriptionFailed?: () => void;
  /**
   * The consumer's speech-to-text call. Given (and the page able to record),
   * dictation records the microphone and hands the audio over once it ends; a
   * ref is read at every start. Without it, the browser's speech recognition is
   * used.
   */
  transcribe?: TranscribeAudio | Readonly<Ref<TranscribeAudio | null | undefined>> | null;
  /**
   * Recording engine: stop after this many milliseconds without speech, and
   * transcribe as usual (`autoStopped` becomes `silence`). Null or 0: never
   * (default). Read on every level sample.
   */
  silenceTimeout?: MaybeRefOrGetter<number | null | undefined>;
  /** Recording engine: while true, silence does not add up (a shortcut held down: letting go ends the dictation). */
  silencePaused?: MaybeRefOrGetter<boolean | null | undefined>;
  /** Recording engine: the longest recording in milliseconds; it stops there and is transcribed. Default 10 minutes. */
  maxDuration?: number;
}

export interface UseVoiceInputReturn {
  /** Whether the dictation is listening, or starting to (the browser may be asking for the microphone). */
  isListening: Readonly<Ref<boolean>>;
  /**
   * Whether voice input can work on this page: an engine is available (a
   * recogniser, or recording with `transcribe`), the page is a secure context,
   * and its permissions policy does not turn the microphone off. A recogniser
   * that exists but cannot reach a service is only found out on use (`error`
   * becomes `network`).
   */
  isSupported: Readonly<Ref<boolean>>;
  /** The engine the next dictation uses, or null when none can work here. */
  engine: Readonly<Ref<VoiceInputEngine | null>>;
  /** Why the last attempt stopped, or null. Cleared when dictation starts again. */
  error: Readonly<Ref<VoiceInputErrorCode | null>>;
  /** Recording engine: the dictation has ended and its audio is being transcribed. */
  isTranscribing: Readonly<Ref<boolean>>;
  /** Recording engine: the last transcription failed and its recording is held (in memory only) for `retry()`. */
  hasFailedTranscription: Readonly<Ref<boolean>>;
  /** `retry()` is under way. */
  isRetrying: Readonly<Ref<boolean>>;
  /** Recording engine: the last dictation stopped itself (`silence`, `max-duration`), or null. Cleared on start. */
  autoStopped: Readonly<Ref<RecordingAutoStopReason | null>>;
  /**
   * Start dictation. No-op if not supported, and with the recording engine while
   * the previous recording is still being transcribed. Call it from the click
   * itself: the browser asks for the microphone then.
   */
  start: () => void;
  /** Stop dictation. What was said still arrives (the recording engine transcribes it). */
  stop: () => void;
  /**
   * Stop dictation and wait for its last words: resolves once they reached
   * `onResult` (`delivered`), the transcription failed (`failed`) or the
   * dictation was cancelled. With no dictation under way, resolves at once.
   */
  finish: () => Promise<VoiceFinishOutcome>;
  /** End dictation and drop it: nothing more reaches `onResult`, a recording is not transcribed. */
  cancel: () => void;
  /**
   * Transcribe the held recording again. Resolves with the text (the held
   * recording is then dropped), or null when it failed again (still held), was
   * discarded meanwhile, or nothing is held. Does not call `onResult`: the text
   * belongs where the failed dictation was going, which the caller knows.
   */
  retry: () => Promise<string | null>;
  /** Drop the held recording (the user closed the notice). */
  discardFailed: () => void;
}

// ---------------------------------------------------------------------------
// Environment probes
// ---------------------------------------------------------------------------

function resolveRecognitionCtor(): SpeechRecognitionCtor | null {
  const g = globalThis as unknown as {
    SpeechRecognition?: SpeechRecognitionCtor;
    webkitSpeechRecognition?: SpeechRecognitionCtor;
  };
  return g.SpeechRecognition ?? g.webkitSpeechRecognition ?? null;
}

interface PolicyLike {
  allowsFeature?: (feature: string) => boolean;
}

/**
 * Whether the page may use the microphone at all: a secure context, and no
 * permissions policy (a `Permissions-Policy: microphone=()` header, an iframe
 * without `allow="microphone"`) turning it off. On such a page the recogniser
 * fails every time with the same `not-allowed` a user's refusal gives, so the
 * button is not offered rather than offered and refused.
 */
function pageMayUseMicrophone(): boolean {
  const g = globalThis as unknown as {
    isSecureContext?: boolean;
    document?: { permissionsPolicy?: PolicyLike; featurePolicy?: PolicyLike };
  };
  if (g.isSecureContext === false) return false;
  const policy = g.document?.permissionsPolicy ?? g.document?.featurePolicy;
  try {
    return policy?.allowsFeature?.('microphone') ?? true;
  } catch {
    return true;
  }
}

type MicrophonePermission = 'granted' | 'denied' | 'prompt' | 'unknown';

/** The site's microphone permission, where the browser can say (not every one names `microphone`). */
async function queryMicrophonePermission(): Promise<MicrophonePermission> {
  const permissions = (globalThis as unknown as { navigator?: { permissions?: Permissions } }).navigator?.permissions;
  if (!permissions?.query) return 'unknown';
  try {
    const status = await permissions.query({ name: 'microphone' as PermissionName });
    return status.state;
  } catch {
    return 'unknown';
  }
}

/**
 * `not-allowed` is the same event for "you blocked the microphone" and "this
 * browser will not do it": only the permission state tells them apart, and the
 * two need opposite advice.
 */
async function classifyNotAllowed(): Promise<VoiceInputErrorCode> {
  const state = await queryMicrophonePermission();
  if (state === 'denied') return 'mic-blocked';
  if (state === 'granted') return 'service-not-allowed';
  return 'mic-not-granted';
}

const ERROR_CODES: Readonly<Record<string, VoiceInputErrorCode>> = {
  'service-not-allowed': 'service-not-allowed',
  'audio-capture': 'no-microphone',
  network: 'network',
  'no-speech': 'no-speech',
  'language-not-supported': 'language-not-supported',
  aborted: 'aborted',
};

// ---------------------------------------------------------------------------
// Composable
// ---------------------------------------------------------------------------

/** How long `finish()` waits for the browser recogniser's last result before giving up on it. */
const RECOGNITION_FINISH_TIMEOUT_MS = 2000;

/** One dictation, from `start` until its last words arrived (or it failed, or was cancelled). */
interface Session {
  readonly own: number;
  readonly kind: VoiceInputEngine;
  readonly done: Promise<VoiceFinishOutcome>;
  outcome: VoiceFinishOutcome | null;
  settle(outcome: VoiceFinishOutcome): void;
}

interface HeldRecording {
  readonly audio: RecordedAudio;
  readonly language: string;
  readonly transcribe: TranscribeAudio;
}

function stopTracks(stream: MediaStream): void {
  for (const track of stream.getTracks()) track.stop();
}

/** What a refused or failed `getUserMedia` means for the user. */
async function classifyMediaError(error: unknown): Promise<VoiceInputErrorCode> {
  const name = (error as { name?: string } | null)?.name;
  if (name === 'NotAllowedError' || name === 'SecurityError' || name === 'PermissionDeniedError') {
    return (await queryMicrophonePermission()) === 'denied' ? 'mic-blocked' : 'mic-not-granted';
  }
  if (name === 'NotFoundError' || name === 'NotReadableError' || name === 'OverconstrainedError' || name === 'AbortError') {
    return 'no-microphone';
  }
  return 'unavailable';
}

export function useVoiceInput(options: UseVoiceInputOptions = {}): UseVoiceInputReturn {
  const isListening = ref(false);
  const Ctor = resolveRecognitionCtor();
  const pageOk = pageMayUseMicrophone();
  const recognitionOk = Ctor != null && pageOk;
  const recorderOk = recordingAvailable() && pageOk;
  const transcribeFn = (): TranscribeAudio | null => {
    const given = options.transcribe;
    return (isRef(given) ? given.value : given) ?? null;
  };
  const engine = computed<VoiceInputEngine | null>(() =>
    transcribeFn() && recorderOk ? 'recording' : recognitionOk ? 'recognition' : null,
  );
  const isSupported = computed(() => engine.value != null);
  const error = ref<VoiceInputErrorCode | null>(null);
  const isTranscribing = ref(false);
  const isRetrying = ref(false);
  const held = shallowRef<HeldRecording | null>(null);
  const hasFailedTranscription = computed(() => held.value != null);
  const autoStopped = ref<RecordingAutoStopReason | null>(null);

  /**
   * Bumped by every start (and by cancel). Events count only while their
   * session is the latest one: starting again before the previous session
   * ended used to let the old session's `end` switch the new one's state off.
   */
  let attempt = 0;
  /** The attempt the user stopped (its `no-speech` / `aborted` is not news to them). */
  let stoppedAttempt = -1;
  let session: Session | null = null;
  let recognition: SpeechRecognitionLike | null = null;
  let recording: Recording | null = null;
  /** Recording engine: stop was asked for before the microphone had opened. */
  let stopBeforeOpen = false;
  let transcription: AbortController | null = null;
  let retryController: AbortController | null = null;

  function openSession(kind: VoiceInputEngine): Session {
    let resolve!: (outcome: VoiceFinishOutcome) => void;
    const done = new Promise<VoiceFinishOutcome>((r) => {
      resolve = r;
    });
    const s: Session = {
      own: ++attempt,
      kind,
      done,
      outcome: null,
      settle(outcome) {
        if (s.outcome != null) return;
        s.outcome = outcome;
        resolve(outcome);
      },
    };
    session = s;
    return s;
  }

  function report(raw: string, own: number): void {
    if (own === stoppedAttempt && (raw === 'no-speech' || raw === 'aborted')) return;
    if (raw === 'not-allowed') {
      void classifyNotAllowed().then((code) => {
        if (own === attempt) error.value = code;
      });
      return;
    }
    error.value = ERROR_CODES[raw] ?? 'unavailable';
  }

  function start(): void {
    const kind = engine.value;
    if (!kind) return;
    if (kind === 'recording') {
      if (isListening.value || isTranscribing.value) return;
    } else {
      stop();
    }
    error.value = null;
    autoStopped.value = null;
    if (kind === 'recording') startRecorder();
    else startRecognition();
  }

  // -- the browser's speech recognition --------------------------------------

  function startRecognition(): void {
    if (!Ctor) return;
    const s = openSession('recognition');
    const own = s.own;
    const instance = new Ctor();
    recognition = instance;
    instance.continuous = options.continuous ?? false;
    instance.interimResults = true;
    instance.lang = toValue(options.lang) || 'en-US';

    instance.onstart = () => {
      if (own === attempt && recognition === instance) isListening.value = true;
    };

    instance.onresult = (event) => {
      // After its end nothing more belongs to this dictation (a message may have gone with it).
      if (own !== attempt || s.outcome != null) return;
      const results = event.results;
      let transcript = '';
      for (let i = 0; i < results.length; i++) {
        transcript += results[i]?.[0]?.transcript ?? '';
      }
      const isFinal = results[0]?.isFinal ?? false;
      options.onResult?.(transcript, isFinal);
    };

    instance.onerror = (event) => {
      s.settle('delivered');
      if (own !== attempt) return;
      if (recognition === instance) recognition = null;
      isListening.value = false;
      report(event.error, own);
    };

    instance.onend = () => {
      s.settle('delivered');
      if (own !== attempt) return;
      if (recognition === instance) recognition = null;
      isListening.value = false;
    };

    // Listening from the click, not from the recogniser's `start` event: the
    // browser may first ask for the microphone, and a button that did not react
    // meanwhile read as broken (and invited a second, overlapping start).
    isListening.value = true;
    try {
      instance.start();
    } catch {
      recognition = null;
      isListening.value = false;
      error.value = 'unavailable';
      s.settle('delivered');
    }
  }

  function stopRecognition(): void {
    const instance = recognition;
    recognition = null;
    isListening.value = false;
    if (!instance) return;
    stoppedAttempt = attempt;
    instance.stop();
  }

  // -- recording and transcribing ----------------------------------------------

  function startRecorder(): void {
    const transcribe = transcribeFn();
    if (!transcribe) return;
    const s = openSession('recording');
    const own = s.own;
    const language = toValue(options.lang) || 'en-US';
    stopBeforeOpen = false;
    isListening.value = true;
    // Made now, inside the click or key press: iOS keeps a context made after the
    // microphone prompt suspended, and a suspended one hears nothing.
    const levelContext = openLevelContext();

    let media: Promise<MediaStream>;
    try {
      media = navigator.mediaDevices.getUserMedia({ audio: true });
    } catch (e) {
      media = Promise.reject(e);
    }

    media.then(
      (stream) => {
        if (own !== attempt || s.outcome != null) {
          stopTracks(stream);
          closeLevelContext(levelContext);
          return;
        }
        if (stopBeforeOpen) {
          stopTracks(stream);
          closeLevelContext(levelContext);
          isListening.value = false;
          s.settle('delivered');
          return;
        }
        let rec: Recording;
        try {
          rec = startRecording(stream, {
            silenceMs: () => toValue(options.silenceTimeout) ?? null,
            silencePaused: () => !!toValue(options.silencePaused),
            maxMs: options.maxDuration ?? DEFAULT_MAX_RECORDING_MS,
            levelContext,
            onAutoStop: (reason) => {
              if (own !== attempt) return;
              autoStopped.value = reason;
              stopRecorder();
            },
          });
        } catch {
          stopTracks(stream);
          closeLevelContext(levelContext);
          isListening.value = false;
          error.value = 'unavailable';
          s.settle('delivered');
          return;
        }
        recording = rec;
        void rec.audio.then((audio) => transcribeLive(s, transcribe, language, audio));
      },
      (e: unknown) => {
        closeLevelContext(levelContext);
        s.settle('delivered');
        if (own !== attempt) return;
        isListening.value = false;
        void classifyMediaError(e).then((code) => {
          if (own === attempt) error.value = code;
        });
      },
    );
  }

  function stopRecorder(): void {
    if (!isListening.value) return;
    isListening.value = false;
    const rec = recording;
    recording = null;
    if (!rec) {
      stopBeforeOpen = true;
      return;
    }
    isTranscribing.value = true;
    rec.stop();
  }

  async function transcribeLive(
    s: Session,
    transcribe: TranscribeAudio,
    language: string,
    audio: RecordedAudio | null,
  ): Promise<void> {
    if (s.outcome != null || s.own !== attempt) return;
    if (!audio || audio.blob.size === 0) {
      isTranscribing.value = false;
      s.settle('delivered');
      return;
    }
    isTranscribing.value = true;
    const controller = new AbortController();
    transcription = controller;
    try {
      const text = await transcribe(audio.blob, audio.mimeType, { signal: controller.signal, language });
      if (controller.signal.aborted || s.outcome != null) return;
      transcription = null;
      isTranscribing.value = false;
      const clean = (text ?? '').trim();
      if (clean) options.onResult?.(clean, true);
      s.settle('delivered');
    } catch {
      if (controller.signal.aborted || s.outcome != null) return;
      transcription = null;
      isTranscribing.value = false;
      // A later failure replaces an earlier held recording: one notice, one retry.
      retryController?.abort();
      held.value = { audio, language, transcribe };
      options.onTranscriptionFailed?.();
      s.settle('failed');
    }
  }

  async function retry(): Promise<string | null> {
    const failed = held.value;
    if (!failed || isRetrying.value) return null;
    const transcribe = transcribeFn() ?? failed.transcribe;
    const controller = new AbortController();
    retryController = controller;
    isRetrying.value = true;
    try {
      const text = await transcribe(failed.audio.blob, failed.audio.mimeType, {
        signal: controller.signal,
        language: failed.language,
      });
      if (controller.signal.aborted || held.value !== failed) return null;
      held.value = null;
      return (text ?? '').trim();
    } catch {
      return null;
    } finally {
      if (retryController === controller) {
        retryController = null;
        isRetrying.value = false;
      }
    }
  }

  function discardFailed(): void {
    retryController?.abort();
    retryController = null;
    isRetrying.value = false;
    held.value = null;
  }

  // -- both engines ------------------------------------------------------------

  function stop(): void {
    if (session?.kind === 'recording') stopRecorder();
    else stopRecognition();
  }

  function finish(): Promise<VoiceFinishOutcome> {
    const s = session;
    if (!s) return Promise.resolve('delivered');
    if (s.outcome != null) return Promise.resolve(s.outcome);
    stop();
    if (s.kind === 'recording') return s.done;
    // The recogniser delivers its last result before `end`; one that never
    // ends must not hold a message back for ever.
    let timer: ReturnType<typeof setTimeout> | undefined;
    const timeout = new Promise<VoiceFinishOutcome>((resolve) => {
      timer = setTimeout(() => resolve('delivered'), RECOGNITION_FINISH_TIMEOUT_MS);
    });
    return Promise.race([s.done, timeout]).finally(() => clearTimeout(timer));
  }

  function cancel(): void {
    session?.settle('cancelled');
    attempt += 1;
    stoppedAttempt = attempt;
    const instance = recognition;
    recognition = null;
    if (instance) {
      if (instance.abort) instance.abort();
      else instance.stop();
    }
    recording?.cancel();
    recording = null;
    stopBeforeOpen = true;
    transcription?.abort();
    transcription = null;
    isListening.value = false;
    isTranscribing.value = false;
  }

  // Guarded: usable outside a component (a store, a test), where registering a
  // lifecycle hook would only warn. A recording is dropped rather than
  // transcribed into a composer that is gone; the held one goes with it.
  if (getCurrentScope()) {
    onScopeDispose(() => {
      if (session?.kind === 'recording') cancel();
      else stop();
      discardFailed();
    });
  }

  // `readonly()`, NOT `Object.freeze()`: freezing a ref makes its own
  // `_rawValue` / `_value` data properties non-writable, so every later
  // `isListening.value = …` from the recogniser callbacks throws
  // `TypeError: Cannot assign to read only property '_rawValue'` in strict
  // mode. `readonly()` returns a read-only PROXY and leaves the source ref
  // writable, which is what the `Readonly<Ref<…>>` return type means.
  return {
    isListening: readonly(isListening),
    isSupported,
    engine,
    error: readonly(error),
    isTranscribing: readonly(isTranscribing),
    hasFailedTranscription,
    isRetrying: readonly(isRetrying),
    autoStopped: readonly(autoStopped),
    start,
    stop,
    finish,
    cancel,
    retry,
    discardFailed,
  };
}
