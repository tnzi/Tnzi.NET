/**
 * Silence detection for a dictation recording: whether the speaker has gone
 * quiet, measured against the room rather than against a fixed level.
 *
 * The caller samples the microphone's level (dBFS) every 50 ms and hands it
 * over with the wall-clock time. The detector keeps an adaptive noise floor:
 * it falls at once to a quieter level and rises slowly (`floorRiseDbPerSecond`)
 * toward a louder one, so a fan or a busy room becomes the new "quiet" while
 * speech, which comes in bursts with pauses between words, stays above it. A
 * level counts as speech when it is `speechMarginDb` above the floor and above
 * `minSpeechDb`, for at least `minSpeechSamples` samples in a row (a click or a
 * cough is one sample).
 *
 * Silence is measured on the wall clock: `silentFor(now)` is the time since the
 * last speech, whether or not samples kept arriving. A stalled audio stream (no
 * new audio, a throttled timer) therefore counts as silence; hand over `null`
 * for a sample without fresh audio.
 */

export interface SilenceDetectorOptions {
  /** How far above the noise floor a level must be to count as speech. Default 10 dB. */
  readonly speechMarginDb?: number
  /** Below this, nothing counts as speech whatever the floor (digital silence, a muted input). Default -60 dBFS. */
  readonly minSpeechDb?: number
  /** How fast the floor follows a louder room. Default 1 dB per second. */
  readonly floorRiseDbPerSecond?: number
  /** Consecutive loud samples needed to count as speech. Default 2 (100 ms at 50 ms sampling). */
  readonly minSpeechSamples?: number
}

export interface SilenceDetector {
  /** Feed one level (dBFS), or null when no fresh audio arrived. Returns whether it counted as speech. */
  sample(levelDb: number | null, now: number): boolean
  /** Milliseconds since the last speech (or since the start / last reset). */
  silentFor(now: number): number
  /** Count silence from `now` again (a pause in which silence must not add up). */
  reset(now: number): void
  /** The current noise floor in dBFS, or null before the first sample. */
  readonly noiseFloorDb: number | null
}

/** Quietest level the detector reasons about; `-Infinity` (all-zero samples) is clamped to it. */
export const SILENCE_LEVEL_MIN_DB = -100

export function createSilenceDetector(startedAt: number, options: SilenceDetectorOptions = {}): SilenceDetector {
  const margin = options.speechMarginDb ?? 10
  const minSpeech = options.minSpeechDb ?? -60
  const rise = options.floorRiseDbPerSecond ?? 1
  const needed = Math.max(1, options.minSpeechSamples ?? 2)

  let floor: number | null = null
  let lastSampleAt = startedAt
  let lastSpeechAt = startedAt
  let loudRun = 0

  return {
    sample(levelDb, now) {
      const elapsed = Math.max(0, now - lastSampleAt)
      lastSampleAt = now
      if (levelDb == null || Number.isNaN(levelDb)) {
        loudRun = 0
        return false
      }
      const level = Math.max(SILENCE_LEVEL_MIN_DB, levelDb)
      if (floor == null || level <= floor) floor = level
      else floor = Math.min(level, floor + (rise * elapsed) / 1000)

      const loud = level >= minSpeech && level >= floor + margin
      loudRun = loud ? loudRun + 1 : 0
      if (loudRun >= needed) {
        lastSpeechAt = now
        return true
      }
      return false
    },
    silentFor(now) {
      return Math.max(0, now - lastSpeechAt)
    },
    reset(now) {
      lastSpeechAt = now
      lastSampleAt = now
      loudRun = 0
    },
    get noiseFloorDb() {
      return floor
    },
  }
}

/** Root-mean-square level of a block of samples in dBFS (`-Infinity` for all zeros). */
export function rmsLevelDb(samples: ArrayLike<number>): number {
  if (samples.length === 0) return -Infinity
  let sum = 0
  for (let i = 0; i < samples.length; i += 1) {
    const v = samples[i] ?? 0
    sum += v * v
  }
  const rms = Math.sqrt(sum / samples.length)
  return rms > 0 ? 20 * Math.log10(rms) : -Infinity
}
