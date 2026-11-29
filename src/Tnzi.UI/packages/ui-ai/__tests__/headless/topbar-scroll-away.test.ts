import { describe, expect, it } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import {
  nextTopbarReveal,
  scrollsIn,
  settleTopbarReveal,
  useTopbarScrollAway,
} from '../../src/headless/topbar-scroll-away'

describe('nextTopbarReveal', () => {
  const base = { height: 52, previous: 0, revealed: 52 }

  it('scroll mode: the bar goes with the content and stays gone past its height', () => {
    expect(nextTopbarReveal({ ...base, mode: 'scroll', scrollTop: 0 })).toBe(52)
    expect(nextTopbarReveal({ ...base, mode: 'scroll', scrollTop: 20 })).toBe(32)
    expect(nextTopbarReveal({ ...base, mode: 'scroll', scrollTop: 400, previous: 500, revealed: 0 })).toBe(0)
  })

  it('reveal mode: down takes it away, up brings it back, never past its height', () => {
    expect(nextTopbarReveal({ ...base, mode: 'reveal', scrollTop: 300, previous: 250, revealed: 52 })).toBe(2)
    expect(nextTopbarReveal({ ...base, mode: 'reveal', scrollTop: 400, previous: 300, revealed: 2 })).toBe(0)
    expect(nextTopbarReveal({ ...base, mode: 'reveal', scrollTop: 380, previous: 400, revealed: 0 })).toBe(20)
    expect(nextTopbarReveal({ ...base, mode: 'reveal', scrollTop: 100, previous: 400, revealed: 20 })).toBe(52)
  })

  it('reveal mode: near the top the bar is at least where the page puts it', () => {
    expect(nextTopbarReveal({ ...base, mode: 'reveal', scrollTop: 10, previous: 0, revealed: 0 })).toBe(42)
  })
})

describe('settleTopbarReveal', () => {
  it('settles a half shown bar to the nearer end, below the top only', () => {
    expect(settleTopbarReveal(52, 400, 30)).toBe(52)
    expect(settleTopbarReveal(52, 400, 20)).toBe(0)
    expect(settleTopbarReveal(52, 400, 0)).toBe(0)
    expect(settleTopbarReveal(52, 400, 52)).toBe(52)
    expect(settleTopbarReveal(52, 30, 22)).toBe(22)
  })
})

describe('scrollsIn', () => {
  it('is true only when no element between the page and the scroller clips or scrolls', () => {
    const scroller = document.createElement('section')
    const wrap = document.createElement('div')
    const page = document.createElement('div')
    wrap.append(page)
    scroller.append(wrap)
    document.body.append(scroller)
    expect(scrollsIn(page, scroller)).toBe(true)
    wrap.style.overflowY = 'auto'
    expect(scrollsIn(page, scroller)).toBe(false)
    expect(scrollsIn(scroller, scroller)).toBe(false)
    expect(scrollsIn(document.createElement('div'), scroller)).toBe(false)
    scroller.remove()
  })
})

describe('useTopbarScrollAway', () => {
  function setup(enabled = ref(true)) {
    const shellEl = document.createElement('main')
    const bar = document.createElement('header')
    const scroller = document.createElement('section')
    const page = document.createElement('div')
    scroller.append(page)
    shellEl.append(bar, scroller)
    document.body.append(shellEl)
    // happy-dom lays nothing out: give the bar a height and the page a box.
    Object.defineProperty(bar, 'offsetHeight', { value: 52 })
    page.getClientRects = () => [{}] as unknown as DOMRectList
    const scope = effectScope()
    const api = scope.run(() =>
      useTopbarScrollAway({
        shell: ref(shellEl),
        topbar: ref(bar),
        scrollers: () => [scroller],
        mode: () => 'scroll',
        enabled: () => enabled.value,
      }),
    )!
    return { api, scope, shellEl, bar, scroller, page }
  }

  it('takes over a claimed page in its scroller and lets go on release', async () => {
    const { api, scope, shellEl, page } = setup()
    expect(api.active.value).toBe(false)
    const release = api.shell.claim(page)
    await nextTick()
    await nextTick()
    expect(api.active.value).toBe(true)
    expect(shellEl.style.getPropertyValue('--t-chat-app-topbar-shift')).toBe('0px')
    expect(page.style.getPropertyValue('--t-content-page-stick-offset')).toBe('0px')
    release()
    release()
    await nextTick()
    await nextTick()
    expect(api.active.value).toBe(false)
    expect(page.style.getPropertyValue('--t-content-page-stick-offset')).toBe('')
    expect(shellEl.style.getPropertyValue('--t-chat-app-topbar-shift')).toBe('')
    scope.stop()
    shellEl.remove()
  })

  it('moves the bar with the scroll and shows it whole on focus', async () => {
    const { api, scope, shellEl, bar, scroller, page } = setup()
    Object.defineProperty(scroller, 'scrollHeight', { value: 2000 })
    Object.defineProperty(scroller, 'clientHeight', { value: 600 })
    api.shell.claim(page)
    await nextTick()
    await nextTick()
    scroller.scrollTop = 30
    scroller.dispatchEvent(new Event('scroll'))
    expect(shellEl.style.getPropertyValue('--t-chat-app-topbar-shift')).toBe('30px')
    expect(page.style.getPropertyValue('--t-content-page-stick-offset')).toBe('-30px')
    scroller.scrollTop = 400
    scroller.dispatchEvent(new Event('scroll'))
    expect(shellEl.style.getPropertyValue('--t-chat-app-topbar-shift')).toBe('52px')
    bar.dispatchEvent(new FocusEvent('focusin'))
    expect(shellEl.style.getPropertyValue('--t-chat-app-topbar-shift')).toBe('0px')
    scope.stop()
    expect(page.style.getPropertyValue('--t-content-page-stick-offset')).toBe('')
    shellEl.remove()
  })

  it('lets go of a claimed page once it is hidden, when asked to look again', async () => {
    const { api, scope, shellEl, page } = setup()
    api.shell.claim(page)
    await nextTick()
    await nextTick()
    expect(api.active.value).toBe(true)
    page.getClientRects = () => [] as unknown as DOMRectList
    api.refresh()
    expect(api.active.value).toBe(false)
    expect(page.style.getPropertyValue('--t-content-page-stick-offset')).toBe('')
    scope.stop()
    shellEl.remove()
  })

  it('does nothing while disabled, nor for a page outside its scrollers', async () => {
    const enabled = ref(false)
    const { api, scope, shellEl, page } = setup(enabled)
    api.shell.claim(page)
    await nextTick()
    await nextTick()
    expect(api.active.value).toBe(false)
    enabled.value = true
    await nextTick()
    await nextTick()
    expect(api.active.value).toBe(true)
    const stray = document.createElement('div')
    stray.getClientRects = () => [{}] as unknown as DOMRectList
    document.body.append(stray)
    api.shell.claim(stray)
    api.refresh()
    expect(api.active.value).toBe(true)
    scope.stop()
    stray.remove()
    shellEl.remove()
  })
})
