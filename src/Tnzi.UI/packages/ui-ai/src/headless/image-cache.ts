/**
 * `createImageCache` - pictures a plain `<img src>` cannot load: ones behind
 * the signed-in session (a project's logo, a stored news image), which the
 * browser would request without the Authorization header.
 *
 * The app gives it a loader (fetch the address with the session, return the
 * Blob); the cache turns each Blob into an object URL and hands it out:
 *
 * - **One request per address.** Every `acquire` of an address shares one
 *   load and one URL.
 * - **A few at a time.** At most `concurrency` loads run together (4 by
 *   default); the rest wait their turn, so a page of 60 pictures does not
 *   open 60 requests at once.
 * - **Counted references.** Each `acquire` is one reference, given back with
 *   `release()`. A URL is revoked only when nothing holds it, so a picture on
 *   screen never loses its URL; the last `keepUnused` released ones (32 by
 *   default) are kept a while for a picture scrolled back into view. A load
 *   nothing waits for any more is cancelled.
 * - **`clear()`** cancels every load, revokes every URL and tells the
 *   holders (`onClear`): call it on sign-out, so the next person on the
 *   device sees none of them.
 *
 * The loader may also return a string, an address to show as it is (a public
 * picture that needs no session; it is not revoked), or null when the
 * picture cannot be had. Its `signal` is aborted when the load is cancelled.
 *
 * No Vue and no HTTP client here: `TImage` is the component that uses it, and
 * the app's client is the app's (`client.download(src)` from `@tnzi/core`).
 */

/** Fetches one address: the picture's data, an address to show as it is, or null. */
export type ImageLoader = (src: string, signal: AbortSignal) => Promise<Blob | string | null>

export interface ImageCacheOptions {
  load: ImageLoader
  /** How many loads run at once. Default 4. */
  concurrency?: number
  /** How many released pictures keep their URL for a later `acquire`. Default 32. */
  keepUnused?: number
}

export interface ImageHandle {
  /** The URL to show, or null when the picture could not be loaded (or the cache was cleared). */
  readonly url: Promise<string | null>
  /** Gives the reference back; a second call does nothing. */
  release(): void
}

export interface ImageCache {
  acquire(src: string): ImageHandle
  /** Cancels every load and revokes every URL; the holders are told through `onClear`. */
  clear(): void
  /** Called after each `clear()`; returns the unsubscribe. */
  onClear(listener: () => void): () => void
  /** How many addresses the cache holds (loading, shown or kept). */
  readonly size: number
}

export const IMAGE_CACHE_CONCURRENCY = 4
export const IMAGE_CACHE_KEEP_UNUSED = 32

interface Entry {
  readonly src: string
  refs: number
  state: 'queued' | 'loading' | 'done'
  /** Counted in `active` (its request is open and not given up). */
  running: boolean
  /** An object URL this cache made (revoked when the entry goes), or null. */
  objectUrl: string | null
  readonly controller: AbortController
  readonly url: Promise<string | null>
  settle: (url: string | null) => void
}

export function createImageCache(options: ImageCacheOptions): ImageCache {
  const concurrency = Math.max(1, options.concurrency ?? IMAGE_CACHE_CONCURRENCY)
  const keepUnused = Math.max(0, options.keepUnused ?? IMAGE_CACHE_KEEP_UNUSED)
  const entries = new Map<string, Entry>()
  /* Released pictures with a URL, oldest first. */
  const unused: string[] = []
  const queue: Entry[] = []
  const listeners = new Set<() => void>()
  let active = 0

  /* Its slot freed once, whether the request ended or was given up. */
  function finish(entry: Entry): void {
    if (!entry.running) return
    entry.running = false
    active--
  }

  function drop(entry: Entry): void {
    finish(entry)
    if (entries.get(entry.src) === entry) entries.delete(entry.src)
    const at = unused.indexOf(entry.src)
    if (at >= 0) unused.splice(at, 1)
    const queued = queue.indexOf(entry)
    if (queued >= 0) queue.splice(queued, 1)
    if (entry.state !== 'done') entry.controller.abort()
    if (entry.objectUrl) URL.revokeObjectURL(entry.objectUrl)
    entry.objectUrl = null
    entry.settle(null)
  }

  function pump(): void {
    while (active < concurrency && queue.length > 0) start(queue.shift()!)
  }

  function start(entry: Entry): void {
    entry.state = 'loading'
    entry.running = true
    active++
    let result: Promise<Blob | string | null>
    try {
      result = options.load(entry.src, entry.controller.signal)
    } catch (error) {
      result = Promise.reject(error)
    }
    result
      .then((data) => {
        if (entry.controller.signal.aborted || entries.get(entry.src) !== entry) return null
        if (data === null || data === undefined) return null
        if (typeof data === 'string') return data
        entry.objectUrl = URL.createObjectURL(data)
        return entry.objectUrl
      }, () => null)
      .then((url) => {
        finish(entry)
        entry.state = 'done'
        entry.settle(url)
        /* A failure is not kept: the next acquire tries again. */
        if (url === null && entries.get(entry.src) === entry) entries.delete(entry.src)
        pump()
      })
  }

  function evict(): void {
    while (unused.length > keepUnused) {
      const entry = entries.get(unused[0]!)
      if (entry) drop(entry)
      else unused.shift()
    }
  }

  function acquire(src: string): ImageHandle {
    let entry = entries.get(src)
    if (!entry) {
      let settle!: (url: string | null) => void
      const url = new Promise<string | null>((resolve) => (settle = resolve))
      let settled = false
      entry = {
        src,
        refs: 0,
        state: 'queued',
        running: false,
        objectUrl: null,
        controller: new AbortController(),
        url,
        settle: (value) => {
          if (settled) return
          settled = true
          settle(value)
        },
      }
      entries.set(src, entry)
      queue.push(entry)
      pump()
    }
    const held = entry
    held.refs++
    const at = unused.indexOf(src)
    if (at >= 0) unused.splice(at, 1)
    let released = false
    return {
      url: held.url,
      release() {
        if (released) return
        released = true
        held.refs--
        if (held.refs > 0 || entries.get(src) !== held) return
        if (held.state === 'done' && held.objectUrl) {
          unused.push(src)
          evict()
        } else if (held.state !== 'done') {
          /* Nobody waits for it any more: its turn or its request is given up. */
          drop(held)
          pump()
        } else {
          drop(held)
        }
      },
    }
  }

  function clear(): void {
    for (const entry of [...entries.values()]) drop(entry)
    queue.length = 0
    unused.length = 0
    for (const listener of [...listeners]) listener()
  }

  return {
    acquire,
    clear,
    onClear(listener) {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
    get size() {
      return entries.size
    },
  }
}
