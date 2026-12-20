/**
 * createMessageFollow: following the newest message, and a page positioning itself without
 * being carried away (reveal, suspend). The scrolling area is a happy-dom element with its
 * metrics defined here; frames run when the test says so.
 */
import { describe, expect, it } from 'vitest'
import { createMessageFollow } from '../src/headless/message-follow'

const VIEW = 600

function area(contentHeight: number) {
  const scroller = document.createElement('div')
  const list = document.createElement('div')
  scroller.appendChild(list)
  document.body.appendChild(scroller)
  let height = contentHeight
  let top = 0
  Object.defineProperty(scroller, 'clientHeight', { get: () => VIEW })
  Object.defineProperty(scroller, 'scrollHeight', { get: () => height })
  Object.defineProperty(scroller, 'scrollTop', {
    get: () => top,
    set: (v: number) => {
      top = Math.max(0, Math.min(v, Math.max(0, height - VIEW)))
      scroller.dispatchEvent(new Event('scroll'))
    },
  })
  Object.defineProperty(scroller, 'offsetTop', { get: () => 0 })
  Object.defineProperty(scroller, 'offsetParent', { get: () => null })
  return {
    scroller,
    list,
    get top() { return top },
    /** The reader scrolls (a scroll event that is not ours). */
    readerScrollsTo(v: number) {
      top = Math.max(0, Math.min(v, Math.max(0, height - VIEW)))
      scroller.dispatchEvent(new Event('scroll'))
    },
    /** A script scrolls (`scrollTo`): the position changes now, its scroll event comes a frame later. */
    scriptScrollsTo(v: number) {
      top = Math.max(0, Math.min(v, Math.max(0, height - VIEW)))
    },
    /** The scroll event of `scriptScrollsTo`, arriving. */
    scrollEventArrives() { scroller.dispatchEvent(new Event('scroll')) },
    /** A message at `at` px in the content, `h` tall (layout offsets; its box is off by a slide-in transform). */
    message(at: number, h = 100) {
      const el = document.createElement('div')
      Object.defineProperty(el, 'offsetTop', { get: () => at })
      Object.defineProperty(el, 'offsetHeight', { get: () => h })
      Object.defineProperty(el, 'offsetParent', { get: () => scroller })
      el.getBoundingClientRect = () => ({ top: at - top + h, height: h } as DOMRect)
      return el
    },
    grow(by: number) { height += by },
  }
}

function frames() {
  const queue = new Map<number, (t: number) => void>()
  let next = 1
  let now = 0
  return {
    requestFrame: (cb: (t: number) => void) => { const id = next++; queue.set(id, cb); return id },
    cancelFrame: (id: number) => { queue.delete(id) },
    /** Run frames for `ms` milliseconds, 16 ms apart. */
    run(ms: number) {
      const end = now + ms
      while (now < end && queue.size > 0) {
        now += 16
        const due = [...queue.entries()]
        queue.clear()
        for (const [, cb] of due) cb(now)
      }
    },
    get pending() { return queue.size },
  }
}

/** Add a message to the list and let the observer see it. */
async function addMessage(a: ReturnType<typeof area>, grow = 200) {
  a.grow(grow)
  a.list.appendChild(document.createElement('div'))
  await new Promise((done) => setTimeout(done, 0))
}

describe('createMessageFollow', () => {
  it('glides to a new message while the reader is at the newest edge', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    expect(a.top).toBe(1400)

    await addMessage(a)
    expect(f.pending).toBeGreaterThan(0)
    f.run(400)
    expect(a.top).toBe(1600)
  })

  it('does not follow when the reader has scrolled away from the edge', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    a.readerScrollsTo(300)

    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(300)
  })

  it('reveal stops a glide in progress and keeps the revealed message in view as more messages arrive', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()

    await addMessage(a)
    f.run(48) // the glide has started
    expect(follow.reveal(a.message(500), { offset: 20 })).toBe(true)
    expect(a.top).toBe(480)
    f.run(400)
    expect(a.top).toBe(480)
    expect(follow.mode.value).toBe('untilEdge')

    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(480)
  })

  it('after reveal, follows again once the reader scrolls back to the newest edge', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.reveal(a.message(300))
    f.run(48)

    a.readerScrollsTo(1400)
    expect(follow.mode.value).toBe('follow')
    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1600)
  })

  it('a reveal landing at the newest edge does not count as the reader returning', () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.reveal(a.message(1900))
    expect(a.top).toBe(1400)
    expect(follow.mode.value).toBe('untilEdge')
  })

  it('centres or ends a message, and a message taller than the screen shows its top', () => {
    const a = area(3000)
    const follow = createMessageFollow(frames())
    follow.attach(a.scroller, a.list)
    follow.reveal(a.message(1000, 200), { block: 'center' })
    expect(a.top).toBe(800)
    follow.reveal(a.message(1000, 200), { block: 'end' })
    expect(a.top).toBe(600)
    follow.reveal(a.message(1000, 900), { block: 'center' })
    expect(a.top).toBe(1000)
  })

  it('reveal by selector inside the list; false when nothing matches', () => {
    const a = area(2000)
    const follow = createMessageFollow(frames())
    follow.attach(a.scroller, a.list)
    const turn = a.message(700)
    turn.setAttribute('data-turn', '7')
    a.list.appendChild(turn)
    expect(follow.reveal('[data-turn="7"]')).toBe(true)
    expect(a.top).toBe(700)
    expect(follow.reveal('[data-turn="99"]')).toBe(false)
  })

  it('suspend holds still until resume, whatever the reader does', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    follow.suspend()

    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1400)
    a.readerScrollsTo(1600)
    expect(follow.mode.value).toBe('paused')

    follow.resume()
    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1800)
  })

  it('resume with scroll goes to the newest message', () => {
    const a = area(2000)
    const follow = createMessageFollow(frames())
    follow.attach(a.scroller, a.list)
    follow.suspend()
    follow.resume({ scroll: true })
    expect(a.top).toBe(1400)
  })

  it('does not follow while disabled', async () => {
    const a = area(2000)
    const f = frames()
    let enabled = false
    const follow = createMessageFollow({ ...f, enabled: () => enabled })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()

    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1400)

    enabled = true
    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1800)
  })

  it('the reader touching the area stops a glide', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()

    await addMessage(a)
    f.run(48)
    const during = a.top
    a.scroller.dispatchEvent(new Event('touchstart'))
    f.run(400)
    expect(a.top).toBe(during)
    expect(during).toBeLessThan(1600)
  })

  it('newest first: the edge is the top', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow({ ...f, newestFirst: () => true })
    follow.attach(a.scroller, a.list)
    a.readerScrollsTo(0)
    follow.reveal(a.message(800))
    expect(a.top).toBe(800)
    f.run(48)
    a.readerScrollsTo(0)
    expect(follow.mode.value).toBe('follow')
  })

  it('detach stops observing', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow(f)
    const detach = follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    detach()

    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(1400)
  })
})

describe('createMessageFollow: content growing in place, and where the reader is', () => {
  /** Size observation the test fires by hand (`resized()`), as a ResizeObserver would. */
  function sizes() {
    let changed: (() => void) | null = null
    return {
      observeSize: (_targets: readonly Element[], cb: () => void) => { changed = cb; return () => { changed = null } },
      resized: () => changed?.(),
      get watching() { return changed !== null },
    }
  }

  it('stays at the newest edge while the newest message grows (a reply streaming in)', () => {
    const a = area(2000)
    const s = sizes()
    const follow = createMessageFollow({ ...frames(), observeSize: s.observeSize })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    expect(a.top).toBe(1400)
    for (let i = 0; i < 5; i++) {
      a.grow(24)
      s.resized()
      expect(a.top).toBe(1400 + 24 * (i + 1))
    }
    expect(follow.atEnd.value).toBe(true)
    expect(follow.distanceFromEnd.value).toBe(0)
  })

  it('never pulls a reader who scrolled up, even with onlyOnEdge off', () => {
    const a = area(2000)
    const s = sizes()
    const follow = createMessageFollow({ ...frames(), observeSize: s.observeSize, onlyOnEdge: () => false })
    follow.attach(a.scroller, a.list)
    a.readerScrollsTo(300)
    a.grow(240)
    s.resized()
    expect(a.top).toBe(300)
    expect(follow.atEnd.value).toBe(false)
    expect(follow.distanceFromEnd.value).toBe(2240 - 600 - 300)
  })

  it('does not grow-follow while paused or after a reveal', () => {
    const a = area(2000)
    const s = sizes()
    const follow = createMessageFollow({ ...frames(), observeSize: s.observeSize })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    follow.suspend()
    a.grow(100)
    s.resized()
    expect(a.top).toBe(1400)
    follow.resume()
    follow.reveal(a.message(1000))
    a.grow(100)
    s.resized()
    expect(a.top).toBe(1000)
  })

  it('a change deep inside the list (messages wrapped in layers) keeps the edge without a size observer', async () => {
    const a = area(2000)
    const follow = createMessageFollow({ ...frames(), observeSize: () => () => undefined })
    const wrapper = document.createElement('section')
    a.list.appendChild(wrapper)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    a.grow(150)
    wrapper.appendChild(document.createElement('p'))
    await new Promise((done) => setTimeout(done, 0))
    expect(a.top).toBe(1550)
  })

  it('atEnd follows the reader, and holds during a glide to the newest edge', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow({ ...f, observeSize: () => () => undefined })
    follow.attach(a.scroller, a.list)
    a.readerScrollsTo(1400)
    expect(follow.atEnd.value).toBe(true)
    a.readerScrollsTo(1000)
    expect(follow.atEnd.value).toBe(false)
    expect(follow.distanceFromEnd.value).toBe(400)
    follow.resume({ scroll: true, animate: true })
    f.run(32)
    expect(follow.atEnd.value).toBe(true)
    f.run(400)
    expect(a.top).toBe(1400)
    expect(follow.distanceFromEnd.value).toBe(0)
  })

  it('detach stops the size observation', () => {
    const a = area(2000)
    const s = sizes()
    const follow = createMessageFollow({ ...frames(), observeSize: s.observeSize })
    const detach = follow.attach(a.scroller, a.list)
    expect(s.watching).toBe(true)
    detach()
    expect(s.watching).toBe(false)
  })
})

describe('createMessageFollow: a reader moving before their scroll event arrives', () => {
  it('a script scrolling up, then a reply growing in the same frame: the reader stays', () => {
    const a = area(2000)
    let resized: () => void = () => undefined
    const follow = createMessageFollow({ ...frames(), observeSize: (_t, cb) => { resized = cb; return () => undefined } })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    a.scriptScrollsTo(800)
    a.grow(120)
    resized()
    expect(a.top).toBe(800)
    a.scrollEventArrives()
    expect(follow.atEnd.value).toBe(false)
  })

  it('a script scrolling up, then a new message in the same frame: no glide', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow({ ...f, observeSize: () => () => undefined })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    a.scriptScrollsTo(800)
    await addMessage(a)
    f.run(400)
    expect(a.top).toBe(800)
  })

  it('a scroll during the glide that the glide did not make cancels it', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow({ ...f, observeSize: () => () => undefined })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    await addMessage(a)
    f.run(48)
    a.readerScrollsTo(500)
    f.run(400)
    expect(a.top).toBe(500)
    expect(follow.atEnd.value).toBe(false)
  })

  it('a script scrolling during the glide cancels it before its scroll event arrives', async () => {
    const a = area(2000)
    const f = frames()
    const follow = createMessageFollow({ ...f, observeSize: () => () => undefined })
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    await addMessage(a)
    f.run(48)
    a.scriptScrollsTo(500)
    f.run(400)
    expect(a.top).toBe(500)
  })

  it('changes inside the area\'s own chrome (data-tnzi-follow-ignore) are not content', async () => {
    const a = area(2000)
    const follow = createMessageFollow({ ...frames(), observeSize: () => () => undefined })
    const chrome = document.createElement('div')
    chrome.setAttribute('data-tnzi-follow-ignore', '')
    a.list.appendChild(chrome)
    follow.attach(a.scroller, a.list)
    follow.scrollToNewest()
    a.grow(150)
    chrome.appendChild(document.createElement('button'))
    await new Promise((done) => setTimeout(done, 0))
    expect(a.top).toBe(1400)
  })
})
