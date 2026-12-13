import { describe, expect, it, vi } from 'vitest'
import { loadUntilMessage, revealTop } from '../../src/headless/message-reveal'

/** A transcript of `total` pages, the newest loaded; the message sits on page `on` (0 = newest). */
function transcript(total: number, on: number) {
  let loaded = 1
  return {
    isLoaded: () => loaded > on,
    hasOlder: () => loaded < total,
    loadOlder: vi.fn(async () => {
      if (loaded >= total) return false
      loaded += 1
      return true
    }),
    pages: () => loaded,
  }
}

describe('loadUntilMessage', () => {
  it('asks for nothing when the message is loaded', async () => {
    const t = transcript(5, 0)
    expect(await loadUntilMessage(t)).toBe(true)
    expect(t.loadOlder).not.toHaveBeenCalled()
  })

  it('asks for older pages until the message arrives, and no further', async () => {
    const t = transcript(5, 3)
    const afterPage = vi.fn(async () => {})
    expect(await loadUntilMessage({ ...t, afterPage })).toBe(true)
    expect(t.pages()).toBe(4)
    expect(afterPage).toHaveBeenCalledTimes(3)
  })

  it('gives up at the oldest page, on a page that brought nothing, or at the limit', async () => {
    const gone = transcript(3, 7)
    expect(await loadUntilMessage(gone)).toBe(false)
    expect(gone.pages()).toBe(3)

    const stuck = { isLoaded: () => false, hasOlder: () => true, loadOlder: vi.fn(async () => false) }
    expect(await loadUntilMessage(stuck)).toBe(false)
    expect(stuck.loadOlder).toHaveBeenCalledTimes(1)

    const far = transcript(100, 90)
    expect(await loadUntilMessage({ ...far, maxPages: 4 })).toBe(false)
    expect(far.loadOlder).toHaveBeenCalledTimes(4)
  })

  it('stops as soon as the reveal is no longer current, and says it was not reached', async () => {
    const t = transcript(10, 5)
    let current = true
    t.loadOlder.mockImplementation(async () => {
      current = false
      return true
    })
    expect(await loadUntilMessage({ ...t, isCurrent: () => current })).toBe(false)
    expect(t.loadOlder).toHaveBeenCalledTimes(1)
  })
})

describe('revealTop', () => {
  const box = { scrollTop: 1000, scrollHeight: 5000, clientHeight: 800, top: 100 }

  it('puts the target the offset below the container’s top', () => {
    // The target is 300px below the container's top edge on screen: scroll down 300, less the offset.
    expect(revealTop(box, 400, 24)).toBe(1276)
    expect(revealTop(box, -200, 0)).toBe(700)
  })

  it('clamps to what the container can scroll', () => {
    expect(revealTop(box, 99_999)).toBe(4200)
    expect(revealTop(box, -99_999)).toBe(0)
  })
})
