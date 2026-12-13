/**
 * The recording half of dictation by upload: one microphone recording made
 * with `MediaRecorder`, held in memory until it is stopped, plus the level
 * monitor that stops it after a stretch of silence or at its length limit.
 * `useVoiceInput` opens the microphone, starts one of these and hands the audio
 * to the consumer's transcribe function. Nothing here touches storage: the
 * audio lives in the returned Blob only.
 */
import { createSilenceDetector, rmsLevelDb } from './voice-silence'

/**
 * Turns one recording into text: the consumer's call to its speech-to-text
 * service. `mimeType` is the container the browser recorded (`audio/webm`,
 * `audio/mp4` on Safari, ...). `signal` aborts when the user cancels the
 * dictation; `language` is the composer's voice language (BCP 47).
 */
export type TranscribeAudio = (audio: Blob, mimeType: string, context: TranscribeContext) => Promise<string>

export interface TranscribeContext {
  readonly signal: AbortSignal
  readonly language: string
}

/** Why a recording stopped without the user stopping it. */
export type RecordingAutoStopReason = 'silence' | 'max-duration'

/** Ten minutes: a recording stops by itself there and is transcribed as usual. */
export const DEFAULT_MAX_RECORDING_MS = 10 * 60 * 1000

/** How often the level is measured. */
export const LEVEL_INTERVAL_MS = 50

/** Containers in order of preference: Opus in WebM (Chromium, Firefox), then MP4/AAC (Safari). */
const MIME_CANDIDATES = ['audio/webm;codecs=opus', 'audio/webm', 'audio/mp4', 'audio/ogg;codecs=opus', 'audio/aac'] as const

interface MediaRecorderStatic {
  new (stream: MediaStream, options?: { mimeType?: string }): MediaRecorder
  isTypeSupported?: (type: string) => boolean
}

function mediaRecorderCtor(): MediaRecorderStatic | null {
  return (globalThis as unknown as { MediaRecorder?: MediaRecorderStatic }).MediaRecorder ?? null
}

/** Whether this page can record the microphone: `MediaRecorder` and `getUserMedia` both exist. */
export function recordingAvailable(): boolean {
  const nav = (globalThis as unknown as { navigator?: { mediaDevices?: { getUserMedia?: unknown } } }).navigator
  return mediaRecorderCtor() != null && typeof nav?.mediaDevices?.getUserMedia === 'function'
}

/** The first container the browser records, or '' to let it choose. */
export function pickRecordingMimeType(isTypeSupported = mediaRecorderCtor()?.isTypeSupported): string {
  if (!isTypeSupported) return ''
  for (const type of MIME_CANDIDATES) {
    try {
      if (isTypeSupported(type)) return type
    } catch {
      // A browser that throws on an unknown type has simply not got it.
    }
  }
  return ''
}

export interface RecordedAudio {
  readonly blob: Blob
  readonly mimeType: string
}

export interface StartRecordingOptions {
  /** Stop after this long without speech; null or 0 for never. Read on every level sample. */
  readonly silenceMs: () => number | null
  /** While true, silence does not add up (a held shortcut: the speaker ends it by letting go). */
  readonly silencePaused: () => boolean
  /** Stop at this length. */
  readonly maxMs: number
  /** The recording stopped itself; its audio still arrives through `audio`. */
  readonly onAutoStop: (reason: RecordingAutoStopReason) => void
  /**
   * The Web Audio context the level is measured in, made by `openLevelContext()` while the
   * user's click or key press is still being handled (iOS keeps a context made later suspended).
   * The recording takes it over and closes it. Without one it makes its own.
   */
  readonly levelContext?: AudioContext | null
  /** Clock, for tests. Default `Date.now`. */
  readonly now?: () => number
}

type AudioContextCtor = new () => AudioContext

/**
 * A Web Audio context for the level monitor, or null without Web Audio. Call it
 * from the user's gesture (the click or key press that starts dictation), before
 * waiting for the microphone: a context made outside one may stay suspended.
 */
export function openLevelContext(): AudioContext | null {
  const g = globalThis as unknown as { AudioContext?: AudioContextCtor; webkitAudioContext?: AudioContextCtor }
  const Ctx = g.AudioContext ?? g.webkitAudioContext
  if (!Ctx) return null
  try {
    const context = new Ctx()
    if (context.state === 'suspended') void context.resume().catch(() => undefined)
    return context
  } catch {
    return null
  }
}

/** Close a level context that no recording took over (the microphone was refused, the dictation cancelled). */
export function closeLevelContext(context: AudioContext | null | undefined): void {
  if (context) void context.close().catch(() => undefined)
}

export interface Recording {
  /** The audio once the recorder has stopped; null when cancelled or when it recorded nothing it could hand over. */
  readonly audio: Promise<RecordedAudio | null>
  /** End the recording; its audio arrives through `audio`. */
  stop(): void
  /** End the recording and drop its audio. */
  cancel(): void
}

/**
 * Record `stream` until stopped. The stream's tracks are stopped as soon as
 * the recorder is (the browser's microphone indicator goes off), whatever ends
 * the recording.
 */
export function startRecording(stream: MediaStream, options: StartRecordingOptions): Recording {
  const Recorder = mediaRecorderCtor()
  if (!Recorder) throw new Error('MediaRecorder is not available')
  const now = options.now ?? Date.now
  const preferred = pickRecordingMimeType(Recorder.isTypeSupported?.bind(Recorder))

  let recorder: MediaRecorder
  try {
    recorder = preferred ? new Recorder(stream, { mimeType: preferred }) : new Recorder(stream)
  } catch {
    recorder = new Recorder(stream)
  }

  const chunks: Blob[] = []
  let cancelled = false
  let ended = false
  let resolveAudio!: (audio: RecordedAudio | null) => void
  const audio = new Promise<RecordedAudio | null>((resolve) => {
    resolveAudio = resolve
  })

  const monitor = startLevelMonitor(stream, options, now, (reason) => {
    if (ended) return
    options.onAutoStop(reason)
    end()
  })

  function release(): void {
    monitor.dispose()
    for (const track of stream.getTracks()) track.stop()
  }

  recorder.ondataavailable = (event: BlobEvent) => {
    if (event.data && event.data.size > 0) chunks.push(event.data)
  }
  recorder.onstop = () => {
    release()
    if (cancelled) {
      resolveAudio(null)
      return
    }
    const mimeType = recorder.mimeType || preferred || chunks[0]?.type || 'audio/webm'
    resolveAudio({ blob: new Blob(chunks, { type: mimeType }), mimeType })
  }
  recorder.onerror = () => {
    release()
    if (!ended) {
      ended = true
      resolveAudio(null)
    }
  }

  function end(): void {
    if (ended) return
    ended = true
    if (recorder.state === 'inactive') {
      release()
      resolveAudio(null)
      return
    }
    try {
      recorder.stop()
    } catch {
      release()
      resolveAudio(null)
    }
  }

  try {
    // A timeslice so the audio is collected as it is recorded, not in one piece at the end.
    recorder.start(1000)
  } catch (error) {
    release()
    throw error
  }

  return {
    audio,
    stop: end,
    cancel() {
      cancelled = true
      end()
    },
  }
}

interface LevelMonitor {
  dispose(): void
}

/**
 * Every 50 ms: the level through an analyser, then the silence and length
 * checks on the wall clock. Without Web Audio there is no level, so silence is
 * not detected; the length limit still holds. While the context is not running
 * (suspended by the browser) nothing is heard, which is not the speaker being
 * silent: silence does not add up then. A context that runs but whose clock
 * stands still, or a stream that delivers no sound, does count as silence.
 */
function startLevelMonitor(
  stream: MediaStream,
  options: StartRecordingOptions,
  now: () => number,
  autoStop: (reason: RecordingAutoStopReason) => void,
): LevelMonitor {
  const startedAt = now()
  const detector = createSilenceDetector(startedAt)
  let context: AudioContext | null = options.levelContext ?? openLevelContext()
  let analyser: AnalyserNode | null = null
  let buffer: Float32Array<ArrayBuffer> | null = null
  let lastContextTime = -1
  if (context) {
    try {
      const source = context.createMediaStreamSource(stream)
      analyser = context.createAnalyser()
      analyser.fftSize = 2048
      source.connect(analyser)
      buffer = new Float32Array(analyser.fftSize)
    } catch {
      analyser = null
    }
  }

  /** The level of the audio since the last tick, or null when none arrived (the context's clock did not move). */
  function readLevel(): number | null {
    if (!context || !analyser || !buffer) return null
    const time = context.currentTime
    if (time === lastContextTime) return null
    lastContextTime = time
    analyser.getFloatTimeDomainData(buffer)
    return rmsLevelDb(buffer)
  }

  const tick = (): void => {
    const at = now()
    if (at - startedAt >= options.maxMs) {
      autoStop('max-duration')
      return
    }
    if (!analyser || !context) return
    if (context.state !== 'running') {
      detector.reset(at)
      if (context.state === 'suspended') void context.resume().catch(() => undefined)
      return
    }
    detector.sample(readLevel(), at)
    if (options.silencePaused()) {
      detector.reset(at)
      return
    }
    const limit = options.silenceMs()
    if (limit && limit > 0 && detector.silentFor(at) >= limit) autoStop('silence')
  }

  const interval = setInterval(tick, LEVEL_INTERVAL_MS)
  // A throttled interval (a background tab) must not stretch the length limit.
  const limitTimer = setTimeout(tick, options.maxMs)

  return {
    dispose() {
      clearInterval(interval)
      clearTimeout(limitTimer)
      closeLevelContext(context)
      context = null
      analyser = null
    },
  }
}
