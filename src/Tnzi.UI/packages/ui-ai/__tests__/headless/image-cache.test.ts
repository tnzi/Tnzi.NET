/**
 * `createImageCache`: one load per address, at most `concurrency` at once,
 * URLs counted so a held one is never revoked, released ones kept up to
 * `keepUnused`, loads nobody waits for cancelled, failures not kept, and
 * `clear()` revoking everything and telling the holders.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createImageCache, type ImageLoader } from '../../src/headless/image-cache'

let made = 0
const revoked: string[] = []

beforeEach(() => {
  made = 0
  revoked.length = 0
  vi.spyOn(URL, 'createObjectURL').mockImplementation(() => `blob:test/${++made}`)
  vi.spyOn(URL, 'revokeObjectURL').mockImplementation((url: string) => void revoked.push(url))
})
afterEach(() => vi.restoreAllMocks())

/* A loader whose requests the test finishes by hand. */
function manualLoader() {
  const pending = new Map<string, { resolve: (v: Blob | string | null) => void; signal: AbortSignal }>()
  const calls: string[] = []
  const load: ImageLoader = (src, signal) =>
    new Promise((resolve) => {
      calls.push(src)
      pending.set(src, { resolve, signal })
    })
  const finish = async (src: string, value: Blob | string | null = new Blob(['x'])) => {
    pending.get(src)!.resolve(value)
    pending.delete(src)
    await new Promise((r) => setTimeout(r, 0))
  }
  return { load, calls, pending, finish }
}

const flush = () => new Promise((r) => setTimeout(r, 0))

describe('createImageCache', () => {
  it('loads an address once for every holder', async () => {
    const loader = manualLoader()
    const cache = createImageCache({ load: loader.load })
    const a = cache.acquire('/logo/1')
    const b = cache.acquire('/logo/1')
    expect(loader.calls).toEqual(['/logo/1'])
    await loader.finish('/logo/1')
    expect(await a.url).toBe('blob:test/1')
    expect(await b.url).toBe('blob:test/1')
  })

  it('runs at most `concurrency` loads, the rest in turn', async () => {
    const loader = manualLoader()
    const cache = createImageCache({ load: loader.load, concurrency: 2 })
    for (const n of [1, 2, 3, 4]) cache.acquire(`/img/${n}`)
    expect(loader.calls).toEqual(['/img/1', '/img/2'])
    await loader.finish('/img/1')
    expect(loader.calls).toEqual(['/img/1', '/img/2', '/img/3'])
    await loader.finish('/img/2', null)
    expect(loader.calls).toHaveLength(4)
  })

  it('never revokes a URL that is held, and keeps released ones up to keepUnused', async () => {
    const loader = manualLoader()
    const cache = createImageCache({ load: loader.load, keepUnused: 1 })
    const first = cache.acquire('/a')
    const second = cache.acquire('/a')
    await loader.finish('/a')
    first.release()
    first.release()
    expect(revoked).toEqual([])
    second.release()
    expect(revoked).toEqual([])
    // Kept: acquiring again needs no load and gets the same URL.
    const again = cache.acquire('/a')
    expect(await again.url).toBe('blob:test/1')
    expect(loader.calls).toEqual(['/a'])
    again.release()
    const b = cache.acquire('/b')
    await loader.finish('/b')
    b.release()
    // Two released, one kept: the older one goes.
    expect(revoked).toEqual(['blob:test/1'])
    expect(cache.size).toBe(1)
  })

  it('cancels a load nobody waits for, and lets the queue move on', async () => {
    const loader = manualLoader()
    const cache = createImageCache({ load: loader.load, concurrency: 1 })
    const a = cache.acquire('/a')
    const b = cache.acquire('/b')
    const c = cache.acquire('/c')
    b.release()
    a.release()
    expect(loader.pending.get('/a')?.signal.aborted).toBe(true)
    expect(await a.url).toBeNull()
    expect(loader.calls).toEqual(['/a', '/c'])
    await loader.finish('/c')
    expect(await c.url).toBe('blob:test/1')
  })

  it('does not keep a failure, so the next acquire tries again', async () => {
    let attempts = 0
    const cache = createImageCache({
      load: async () => {
        attempts++
        if (attempts === 1) throw new Error('offline')
        return new Blob(['x'])
      },
    })
    const first = cache.acquire('/x')
    expect(await first.url).toBeNull()
    const second = cache.acquire('/x')
    expect(await second.url).toBe('blob:test/1')
    expect(attempts).toBe(2)
  })

  it('shows a string the loader returns as it is, and never revokes it', async () => {
    const cache = createImageCache({ load: async (src) => `https://cdn.example${src}` })
    const handle = cache.acquire('/public.png')
    expect(await handle.url).toBe('https://cdn.example/public.png')
    handle.release()
    expect(revoked).toEqual([])
  })

  it('clear() cancels loads, revokes every URL, held ones too, and tells the holders', async () => {
    const loader = manualLoader()
    const cache = createImageCache({ load: loader.load })
    const shown = cache.acquire('/shown')
    await loader.finish('/shown')
    const loading = cache.acquire('/loading')
    const told = vi.fn()
    const stop = cache.onClear(told)
    cache.clear()
    expect(revoked).toEqual(['blob:test/1'])
    expect(loader.pending.get('/loading')?.signal.aborted).toBe(true)
    expect(await loading.url).toBeNull()
    expect(told).toHaveBeenCalledTimes(1)
    expect(cache.size).toBe(0)
    // A release after the clear does nothing more.
    shown.release()
    expect(revoked).toEqual(['blob:test/1'])
    // A load that finishes after the clear makes no URL.
    await loader.finish('/loading')
    expect(made).toBe(1)
    stop()
    cache.clear()
    expect(told).toHaveBeenCalledTimes(1)
    await flush()
  })
})
