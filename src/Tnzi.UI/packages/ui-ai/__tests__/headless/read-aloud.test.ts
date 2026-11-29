import { afterEach, describe, expect, it, vi } from 'vitest'
import { createBrowserTts, createReadAloud, readableText, type TtsAdapter } from '../../src/headless/read-aloud'

/** An adapter whose readings end when the test says so (or when aborted). */
function fakeAdapter() {
  const readings: { text: string; signal: AbortSignal; end: () => void }[] = []
  const adapter: TtsAdapter = {
    speak: vi.fn(
      (text: string, { signal }: { signal: AbortSignal }) =>
        new Promise<void>((resolve) => {
          readings.push({ text, signal, end: resolve })
          signal.addEventListener('abort', () => resolve())
        }),
    ),
  }
  return { adapter, readings }
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0))

describe('createReadAloud', () => {
  it('reads one message, and its id is the one speaking until the reading ends', async () => {
    const { adapter, readings } = fakeAdapter()
    const tts = createReadAloud(adapter)
    tts.toggle('a', 'Hello there', 'en')
    expect(tts.speakingId.value).toBe('a')
    expect(adapter.speak).toHaveBeenCalledWith('Hello there', expect.objectContaining({ lang: 'en' }))
    readings[0]!.end()
    await flush()
    expect(tts.speakingId.value).toBeNull()
  })

  it('stops a reading when its button is pressed again', async () => {
    const { adapter, readings } = fakeAdapter()
    const tts = createReadAloud(adapter)
    tts.toggle('a', 'Hello')
    tts.toggle('a', 'Hello')
    expect(readings[0]!.signal.aborted).toBe(true)
    expect(tts.speakingId.value).toBeNull()
  })

  it('reads one message at a time: starting another stops the first', async () => {
    const { adapter, readings } = fakeAdapter()
    const tts = createReadAloud(adapter)
    tts.toggle('a', 'First')
    tts.toggle('b', 'Second')
    expect(readings[0]!.signal.aborted).toBe(true)
    expect(tts.speakingId.value).toBe('b')
    await flush()
    // The first reading ending late does not clear the second.
    expect(tts.speakingId.value).toBe('b')
  })

  it('goes back to rest when the voice fails', async () => {
    const adapter: TtsAdapter = { speak: vi.fn(() => Promise.reject(new Error('no voice'))) }
    const tts = createReadAloud(adapter)
    tts.toggle('a', 'Hello')
    await flush()
    expect(tts.speakingId.value).toBeNull()
  })

  it('reads nothing for an empty text', () => {
    const { adapter } = fakeAdapter()
    const tts = createReadAloud(adapter)
    tts.toggle('a', '   ')
    expect(adapter.speak).not.toHaveBeenCalled()
    expect(tts.speakingId.value).toBeNull()
  })
})

describe('createBrowserTts', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('is null where the browser has no voice', () => {
    vi.stubGlobal('speechSynthesis', undefined)
    expect(createBrowserTts()).toBeNull()
  })

  it('speaks through speechSynthesis and cancels on abort', async () => {
    const spoken: { text: string; lang: string; onend?: () => void }[] = []
    const synth = {
      cancel: vi.fn(),
      speak: vi.fn((u: { text: string; lang: string }) => spoken.push(u)),
      getVoices: () => [],
    }
    class Utterance {
      lang = ''
      rate = 1
      voice: unknown = null
      onend: (() => void) | null = null
      onerror: (() => void) | null = null
      constructor(public text: string) {}
    }
    vi.stubGlobal('speechSynthesis', synth)
    vi.stubGlobal('SpeechSynthesisUtterance', Utterance)
    const tts = createBrowserTts()!
    const controller = new AbortController()
    const done = tts.speak('Hello', { signal: controller.signal, lang: 'en-US' })
    expect(synth.speak).toHaveBeenCalledTimes(1)
    expect(spoken[0]).toMatchObject({ text: 'Hello', lang: 'en-US' })
    controller.abort()
    await done
    expect(synth.cancel).toHaveBeenCalled()
  })
})

describe('readableText', () => {
  it('reads the words of a markdown answer, not its markup or code', () => {
    const md = '# Plans\n\nThe **Team** plan, see [pricing](https://x).\n\n- One\n- Two\n\n```js\nconst a = 1\n```\n\nCall `plan.update()`.'
    expect(readableText(md)).toBe('Plans The Team plan, see pricing. One Two Call plan.update().')
  })
})
