/**
 * useVoiceInput's recording engine: dictation by upload through the
 * consumer's `transcribe`, the length limit and silence auto-stop, a failed
 * transcription held for retry, finish/cancel. The browser recogniser's side
 * is in useVoiceInput.test.ts.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, ref, type EffectScope } from 'vue';
import { useVoiceInput, type TranscribeAudio, type UseVoiceInputOptions } from '../../src/headless/useVoiceInput';
import { installFakeMedia, type FakeMedia } from '../support/fake-media';

let media: FakeMedia;
let scope: EffectScope | null = null;

function voice(options: UseVoiceInputOptions) {
  scope = effectScope();
  return scope.run(() => useVoiceInput(options))!;
}

/** Let the microphone open and promises settle. */
const flush = () => vi.advanceTimersByTimeAsync(0);

beforeEach(() => {
  vi.useFakeTimers();
  media = installFakeMedia();
});

afterEach(() => {
  scope?.stop();
  scope = null;
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('engine choice', () => {
  it('records when transcribe is given and the page can record', () => {
    const v = voice({ transcribe: async () => '' });
    expect(v.engine.value).toBe('recording');
    expect(v.isSupported.value).toBe(true);
  });

  it('falls back to the browser recogniser without transcribe', () => {
    vi.stubGlobal('SpeechRecognition', vi.fn());
    const v = voice({});
    expect(v.engine.value).toBe('recognition');
  });

  it('follows a transcribe ref', () => {
    vi.stubGlobal('SpeechRecognition', vi.fn());
    const fn = ref<TranscribeAudio | null>(null);
    const v = voice({ transcribe: fn });
    expect(v.engine.value).toBe('recognition');
    fn.value = async () => '';
    expect(v.engine.value).toBe('recording');
  });

  it('is unsupported with transcribe but no way to record and no recogniser', () => {
    vi.stubGlobal('MediaRecorder', undefined);
    const v = voice({ transcribe: async () => '' });
    expect(v.engine.value).toBeNull();
    expect(v.isSupported.value).toBe(false);
  });
});

describe('recording and transcribing', () => {
  it('records until stopped, then uploads once and delivers the text', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => '  hello world  ');
    const onResult = vi.fn();
    const v = voice({ transcribe, onResult, lang: 'fr-CA' });
    v.start();
    expect(v.isListening.value).toBe(true);
    await flush();
    expect(media.getUserMedia).toHaveBeenCalledOnce();
    expect(media.latestRecorder().state).toBe('recording');

    v.stop();
    expect(v.isListening.value).toBe(false);
    expect(v.isTranscribing.value).toBe(true);
    // The microphone is released as soon as the recording ends.
    expect(media.track.stop).toHaveBeenCalled();
    await flush();
    expect(transcribe).toHaveBeenCalledOnce();
    const [blob, mime, context] = transcribe.mock.calls[0]!;
    expect(blob).toBeInstanceOf(Blob);
    expect(mime).toBe('audio/webm;codecs=opus');
    expect(context.language).toBe('fr-CA');
    expect(context.signal.aborted).toBe(false);
    expect(onResult).toHaveBeenCalledExactlyOnceWith('hello world', true);
    expect(v.isTranscribing.value).toBe(false);
  });

  it('does not start a second dictation while the first is being transcribed', async () => {
    let resolve!: (text: string) => void;
    const transcribe = vi.fn<TranscribeAudio>(() => new Promise((r) => (resolve = r)));
    const v = voice({ transcribe });
    v.start();
    await flush();
    v.stop();
    await flush();
    v.start();
    expect(v.isListening.value).toBe(false);
    expect(media.getUserMedia).toHaveBeenCalledOnce();
    resolve('x');
    await flush();
    v.start();
    expect(v.isListening.value).toBe(true);
  });

  it('a stop before the microphone has opened records nothing and releases it', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => 'x');
    const v = voice({ transcribe });
    v.start();
    v.stop();
    await flush();
    expect(transcribe).not.toHaveBeenCalled();
    expect(media.track.stop).toHaveBeenCalled();
    expect(await v.finish()).toBe('delivered');
  });

  it('an empty recording is not uploaded', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => 'x');
    const v = voice({ transcribe });
    v.start();
    await flush();
    media.latestRecorder().payload = '';
    v.stop();
    await flush();
    expect(transcribe).not.toHaveBeenCalled();
    expect(v.isTranscribing.value).toBe(false);
  });

  it('says why when the microphone is refused', async () => {
    media = installFakeMedia({ refuse: 'NotFoundError' });
    const v = voice({ transcribe: async () => '' });
    v.start();
    await flush();
    await flush();
    expect(v.isListening.value).toBe(false);
    expect(v.error.value).toBe('no-microphone');
  });

  it('tells a blocked microphone from one never granted', async () => {
    media = installFakeMedia({ refuse: 'NotAllowedError' });
    vi.stubGlobal('navigator', {
      ...globalThis.navigator,
      mediaDevices: { getUserMedia: media.getUserMedia },
      permissions: { query: async () => ({ state: 'denied' }) },
    });
    const v = voice({ transcribe: async () => '' });
    v.start();
    await flush();
    await flush();
    expect(v.error.value).toBe('mic-blocked');
  });
});

describe('finish and cancel', () => {
  it('finish() stops and resolves once the words were delivered', async () => {
    const onResult = vi.fn();
    const v = voice({ transcribe: async () => 'last words', onResult });
    v.start();
    await flush();
    const done = v.finish();
    await flush();
    expect(await done).toBe('delivered');
    expect(onResult).toHaveBeenCalledWith('last words', true);
  });

  it('finish() reports a failed transcription', async () => {
    const v = voice({ transcribe: async () => Promise.reject(new Error('503')) });
    v.start();
    await flush();
    const done = v.finish();
    await flush();
    expect(await done).toBe('failed');
  });

  it('finish() resolves at once with nothing under way', async () => {
    const v = voice({ transcribe: async () => '' });
    expect(await v.finish()).toBe('delivered');
  });

  it('cancel() while recording drops the audio: nothing is uploaded', async () => {
    const transcribe = vi.fn<TranscribeAudio>(async () => 'x');
    const v = voice({ transcribe });
    v.start();
    await flush();
    const done = v.finish;
    v.cancel();
    await flush();
    expect(transcribe).not.toHaveBeenCalled();
    expect(v.isListening.value).toBe(false);
    expect(media.track.stop).toHaveBeenCalled();
    expect(await done()).toBe('cancelled');
  });

  it('cancel() while transcribing aborts the upload and drops its text', async () => {
    let signal: AbortSignal | null = null;
    let resolve!: (text: string) => void;
    const onResult = vi.fn();
    const v = voice({
      transcribe: (_a, _m, context) => {
        signal = context.signal;
        return new Promise((r) => (resolve = r));
      },
      onResult,
    });
    v.start();
    await flush();
    const pending = v.finish();
    await flush();
    v.cancel();
    expect(signal!.aborted).toBe(true);
    resolve('too late');
    await flush();
    expect(onResult).not.toHaveBeenCalled();
    expect(v.isTranscribing.value).toBe(false);
    expect(await pending).toBe('cancelled');
  });
});

describe('a failed transcription', () => {
  it('is held in memory for a retry, which returns the text and drops it', async () => {
    const transcribe = vi
      .fn<TranscribeAudio>()
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValueOnce('second time lucky');
    const onResult = vi.fn();
    const onTranscriptionFailed = vi.fn();
    const v = voice({ transcribe, onResult, onTranscriptionFailed });
    v.start();
    await flush();
    v.stop();
    await flush();
    expect(v.hasFailedTranscription.value).toBe(true);
    expect(onTranscriptionFailed).toHaveBeenCalledOnce();
    expect(onResult).not.toHaveBeenCalled();

    const text = await v.retry();
    expect(text).toBe('second time lucky');
    expect(v.hasFailedTranscription.value).toBe(false);
    // The same recording went up again.
    expect(transcribe.mock.calls[1]![0]).toBe(transcribe.mock.calls[0]![0]);
    expect(onResult).not.toHaveBeenCalled();
  });

  it('stays held when the retry fails too', async () => {
    const v = voice({ transcribe: async () => Promise.reject(new Error('down')) });
    v.start();
    await flush();
    v.stop();
    await flush();
    expect(await v.retry()).toBeNull();
    expect(v.hasFailedTranscription.value).toBe(true);
  });

  it('is dropped when the notice is closed, and a retry under way is abandoned', async () => {
    let resolve!: (text: string) => void;
    const transcribe = vi
      .fn<TranscribeAudio>()
      .mockRejectedValueOnce(new Error('down'))
      .mockImplementationOnce(() => new Promise((r) => (resolve = r)));
    const v = voice({ transcribe });
    v.start();
    await flush();
    v.stop();
    await flush();
    const retried = v.retry();
    expect(v.isRetrying.value).toBe(true);
    v.discardFailed();
    resolve('ignored');
    expect(await retried).toBeNull();
    expect(v.hasFailedTranscription.value).toBe(false);
    expect(v.isRetrying.value).toBe(false);
  });

  it('is dropped with the scope (never kept past the composer)', async () => {
    const v = voice({ transcribe: async () => Promise.reject(new Error('down')) });
    v.start();
    await flush();
    v.stop();
    await flush();
    scope!.stop();
    scope = null;
    expect(v.hasFailedTranscription.value).toBe(false);
  });
});

describe('length limit', () => {
  it('stops at 10 minutes by default and transcribes as usual', async () => {
    const onResult = vi.fn();
    const v = voice({ transcribe: async () => 'a long talk', onResult });
    v.start();
    await flush();
    media.amplitude = 0.1; // talking all along: silence never stops it
    await vi.advanceTimersByTimeAsync(10 * 60 * 1000 - 100);
    expect(v.isListening.value).toBe(true);
    await vi.advanceTimersByTimeAsync(200);
    expect(v.isListening.value).toBe(false);
    expect(v.autoStopped.value).toBe('max-duration');
    await flush();
    expect(onResult).toHaveBeenCalledWith('a long talk', true);
  });

  it('takes a shorter limit', async () => {
    const v = voice({ transcribe: async () => '', maxDuration: 1000 });
    v.start();
    await flush();
    await vi.advanceTimersByTimeAsync(1100);
    expect(v.autoStopped.value).toBe('max-duration');
  });
});

describe('silence auto-stop', () => {
  /** Speak for `ms` at -20 dBFS over a -60 dBFS room, then go quiet. */
  async function speak(ms: number): Promise<void> {
    media.amplitude = 0.1;
    await vi.advanceTimersByTimeAsync(ms);
    media.amplitude = 0.001;
  }

  it('stops after the configured silence and transcribes what was said', async () => {
    const onResult = vi.fn();
    const v = voice({ transcribe: async () => 'what was said', onResult, silenceTimeout: 60_000 });
    v.start();
    await flush();
    media.amplitude = 0.001;
    await vi.advanceTimersByTimeAsync(1000);
    await speak(3000);
    await vi.advanceTimersByTimeAsync(59_000);
    expect(v.isListening.value).toBe(true);
    await vi.advanceTimersByTimeAsync(1200);
    expect(v.isListening.value).toBe(false);
    expect(v.autoStopped.value).toBe('silence');
    await flush();
    expect(onResult).toHaveBeenCalledWith('what was said', true);
  });

  it('speech keeps it going', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 30_000 });
    v.start();
    await flush();
    media.amplitude = 0.001;
    for (let i = 0; i < 4; i += 1) {
      await vi.advanceTimersByTimeAsync(20_000);
      await speak(1000);
    }
    expect(v.isListening.value).toBe(true);
  });

  it('counts a stalled audio stream as silence', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 10_000 });
    v.start();
    await flush();
    media.amplitude = 0.001;
    await vi.advanceTimersByTimeAsync(1000);
    await speak(2000);
    // The stream stalls on a loud buffer: the analyser would go on reading speech from it.
    media.amplitude = 0.1;
    media.stalled = true;
    await vi.advanceTimersByTimeAsync(9_000);
    expect(v.isListening.value).toBe(true);
    await vi.advanceTimersByTimeAsync(1_200);
    expect(v.autoStopped.value).toBe('silence');
  });

  it('the same loud level with a live stream is speech (the stall is what makes it silence)', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 10_000 });
    v.start();
    await flush();
    media.amplitude = 0.001;
    await vi.advanceTimersByTimeAsync(1000);
    media.amplitude = 0.1;
    await vi.advanceTimersByTimeAsync(12_000);
    expect(v.isListening.value).toBe(true);
  });

  it('never stops when off', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 0 });
    v.start();
    await flush();
    media.amplitude = 0;
    await vi.advanceTimersByTimeAsync(9 * 60 * 1000);
    expect(v.isListening.value).toBe(true);
    expect(v.autoStopped.value).toBeNull();
  });

  it('does not count while paused (a held shortcut), and counts afresh after', async () => {
    const paused = ref(true);
    const v = voice({ transcribe: async () => '', silenceTimeout: 30_000, silencePaused: paused });
    v.start();
    await flush();
    media.amplitude = 0;
    await vi.advanceTimersByTimeAsync(120_000);
    expect(v.isListening.value).toBe(true);
    paused.value = false;
    await vi.advanceTimersByTimeAsync(29_000);
    expect(v.isListening.value).toBe(true);
    await vi.advanceTimersByTimeAsync(1_200);
    expect(v.autoStopped.value).toBe('silence');
  });

  it('opens its audio context inside the gesture, before the microphone answers, and closes it after', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 30_000 });
    v.start();
    expect(media.contextsOpened).toBe(1);
    await flush();
    v.stop();
    await flush();
    expect(media.contextsClosed).toBe(1);
  });

  it('closes the audio context when the microphone is refused', async () => {
    media = installFakeMedia({ refuse: 'NotAllowedError' });
    const v = voice({ transcribe: async () => '' });
    v.start();
    await flush();
    expect(media.contextsClosed).toBe(media.contextsOpened);
  });

  it('a suspended audio context hears nothing, which is not silence: no auto-stop', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 30_000 });
    media.contextState = 'suspended';
    v.start();
    await flush();
    await vi.advanceTimersByTimeAsync(120_000);
    expect(v.isListening.value).toBe(true);
    // Once it runs, silence counts from then.
    media.contextState = 'running';
    media.amplitude = 0;
    await vi.advanceTimersByTimeAsync(29_000);
    expect(v.isListening.value).toBe(true);
    await vi.advanceTimersByTimeAsync(1_200);
    expect(v.autoStopped.value).toBe('silence');
  });

  it('clears the reason when dictation starts again', async () => {
    const v = voice({ transcribe: async () => '', silenceTimeout: 30_000 });
    v.start();
    await flush();
    await vi.advanceTimersByTimeAsync(30_200);
    expect(v.autoStopped.value).toBe('silence');
    await flush();
    v.start();
    expect(v.autoStopped.value).toBeNull();
  });
});
