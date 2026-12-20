/**
 * The address sync, the navigation gate and the edge guard against the browser's own back
 * gestures (Safari's edge swipe): a back the browser made is shown without a transition, an
 * address further down the view's history goes back to it, a second back from the same swipe is
 * undone, and a queued back for a page the view already reached is dropped.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createRouterSync, type RouterSyncView, type ViewBackOptions } from '../src/headless/router-sync'
import { createNavigationGate, type MobileNavigationRequest } from '../src/headless/navigation-gate'
import { hasBrowserEdgeSwipe, installEdgeSwipeGuard } from '../src/headless/edge-swipe-guard'

function setup(start: string[]) {
  const stack = [...start]
  const backs: Array<ViewBackOptions | undefined> = []
  const navigations: Array<{ url: string; mode: string; animate?: boolean }> = []
  const view: RouterSyncView = {
    currentUrl: () => stack[stack.length - 1],
    previousUrl: () => stack[stack.length - 2],
    history: () => [...stack],
    navigate: (url, mode, options) => navigations.push({ url, mode, animate: options?.animate }),
    back: (options) => backs.push(options),
  }
  const calls: string[] = []
  let path = stack[stack.length - 1]!
  const sync = createRouterSync(view, {
    currentPath: () => path,
    replace: (p) => { calls.push(`replace ${p}`); path = p },
    push: (p) => { calls.push(`push ${p}`); path = p },
    back: () => calls.push('back'),
    previousPath: () => null,
  }, url => url === '/')
  const at = (p: string) => { path = p }
  return { stack, backs, navigations, calls, sync, at }
}

describe('router sync and the browser back gestures', () => {
  beforeEach(() => { vi.useFakeTimers() })
  afterEach(() => { vi.useRealTimers() })

  it('a back the browser made is shown without a transition; one made by code is animated', () => {
    const a = setup(['/', '/a'])
    a.at('/')
    expect(a.sync.routerChanged('/', undefined, 'back')).toBe('back')
    expect(a.backs).toEqual([{ to: '/', animate: false }])

    const b = setup(['/', '/a'])
    b.at('/')
    expect(b.sync.routerChanged('/')).toBe('back')
    expect(b.backs).toEqual([{ to: '/', animate: true }])
  })

  it('an address further down the view history goes back to it, never rebuilding the stack', () => {
    const { sync, backs, navigations, at } = setup(['/', '/a', '/a/b', '/a/b/c'])
    at('/a')
    expect(sync.routerChanged('/a', undefined, 'back')).toBe('back')
    expect(backs).toEqual([{ to: '/a', animate: false }])
    expect(navigations).toEqual([])
  })

  it('a browser forward is pushed without a transition', () => {
    const { sync, navigations, at } = setup(['/'])
    at('/a')
    expect(sync.routerChanged('/a', undefined, 'forward')).toBe('push')
    expect(navigations).toEqual([{ url: '/a', mode: 'push', animate: false }])
  })

  it('a second back right after the view\'s own swipe back is undone (one finger, two backs)', () => {
    const { stack, sync, calls, backs, at } = setup(['/', '/list'])
    stack.push('/list/1')
    expect(sync.viewChanged('/list/1')).toBe('router-pushed')
    stack.pop()
    expect(sync.viewChanged('/list', undefined, 'swipe')).toBe('router-back')
    at('/list')
    expect(sync.routerChanged('/list', undefined, 'back')).toBe('echo')
    // Safari finishes its own edge swipe a moment later: one entry further back.
    vi.advanceTimersByTime(300)
    at('/')
    expect(sync.routerChanged('/', undefined, 'back')).toBe('kept')
    expect(calls).toEqual(['push /list/1', 'back', 'push /list'])
    expect(backs).toEqual([])
    // The push comes back as an echo.
    expect(sync.routerChanged('/list')).toBe('echo')
  })

  it('a back after the swipe has long ended, or after a tapped back, is the person\'s own', () => {
    const late = setup(['/', '/list'])
    late.stack.push('/list/1')
    late.sync.viewChanged('/list/1')
    late.stack.pop()
    late.sync.viewChanged('/list', undefined, 'swipe')
    late.at('/list')
    late.sync.routerChanged('/list', undefined, 'back')
    vi.advanceTimersByTime(1500)
    late.at('/')
    expect(late.sync.routerChanged('/', undefined, 'back')).toBe('back')

    const tapped = setup(['/', '/list'])
    tapped.stack.push('/list/1')
    tapped.sync.viewChanged('/list/1')
    tapped.stack.pop()
    tapped.sync.viewChanged('/list')
    tapped.at('/list')
    tapped.sync.routerChanged('/list', undefined, 'back')
    tapped.at('/')
    expect(tapped.sync.routerChanged('/', undefined, 'back')).toBe('back')
  })

  it('the browser landing first (its back before the view\'s swipe finished) moves the view once', () => {
    const { stack, sync, calls, backs, at } = setup(['/', '/list'])
    stack.push('/list/1')
    sync.viewChanged('/list/1')
    // The swipe has lifted: the view already reports the page under as current.
    stack.pop()
    at('/list')
    expect(sync.routerChanged('/list', undefined, 'back')).toBe('in-step')
    // Its slide ends: the history has it, the router is there, nothing more.
    expect(sync.viewChanged('/list', undefined, 'swipe')).toBe('in-step')
    expect(calls).toEqual(['push /list/1'])
    expect(backs).toEqual([])
  })
})

describe('navigation gate and a back for a page already reached', () => {
  function gate(current: { url: string; busy: boolean }) {
    const ran: MobileNavigationRequest[] = []
    const g = createNavigationGate({ busy: () => current.busy, currentUrl: () => current.url, run: r => ran.push(r) })
    return { g, ran }
  }

  it('drops a back for the page on screen', () => {
    const { g, ran } = gate({ url: '/list', busy: false })
    expect(g.request({ kind: 'back', to: '/list' })).toBe('ignored')
    expect(ran).toEqual([])
  })

  it('drops a queued back once the view got there by itself', () => {
    const state = { url: '/list/1', busy: true }
    const { g, ran } = gate(state)
    expect(g.request({ kind: 'back', to: '/list' })).toBe('queued')
    state.url = '/list'
    state.busy = false
    g.settle()
    expect(ran).toEqual([])
  })

  it('backs for two different pages are two requests', () => {
    const state = { url: '/c', busy: true }
    const { g } = gate(state)
    expect(g.request({ kind: 'back', to: '/b' })).toBe('queued')
    expect(g.request({ kind: 'back', to: '/a' })).toBe('queued')
    expect(g.request({ kind: 'back', to: '/a' })).toBe('ignored')
  })
})

describe('edge swipe guard', () => {
  function touchAt(target: EventTarget, x: number) {
    const event = new Event('touchstart', { bubbles: true, cancelable: true })
    Object.defineProperty(event, 'touches', { value: [{ clientX: x, clientY: 100 }] })
    target.dispatchEvent(event)
    return event.defaultPrevented
  }

  it('cancels a touch starting at either edge, not in the middle or on something to press', () => {
    const stop = installEdgeSwipeGuard(document, { applies: () => true, edge: 20 })
    const width = window.innerWidth
    const plain = document.createElement('div')
    const button = document.createElement('button')
    document.body.append(plain, button)
    expect(touchAt(plain, 5)).toBe(true)
    expect(touchAt(plain, width - 5)).toBe(true)
    expect(touchAt(plain, width / 2)).toBe(false)
    expect(touchAt(button, 5)).toBe(false)
    stop()
    expect(touchAt(plain, 5)).toBe(false)
    plain.remove()
    button.remove()
  })

  it('does nothing where the platform has no edge swipe', () => {
    const stop = installEdgeSwipeGuard(document, { applies: () => false })
    const plain = document.createElement('div')
    document.body.append(plain)
    expect(touchAt(plain, 5)).toBe(false)
    stop()
    plain.remove()
  })

  it('knows iPhone and iPad (also as a Mac with touch)', () => {
    expect(hasBrowserEdgeSwipe({ userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)', maxTouchPoints: 5 })).toBe(true)
    expect(hasBrowserEdgeSwipe({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', maxTouchPoints: 5 })).toBe(true)
    expect(hasBrowserEdgeSwipe({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', maxTouchPoints: 0 })).toBe(false)
    expect(hasBrowserEdgeSwipe({ userAgent: 'Mozilla/5.0 (Linux; Android 14)', maxTouchPoints: 5 })).toBe(false)
  })
})

describe('traversalOf', () => {
  it('takes vue-router\'s direction, or reads it from the neighbours of the entry landed on', async () => {
    const { traversalOf } = await import('../src/headless/router-sync')
    expect(traversalOf('back', '/a', null)).toBe('back')
    expect(traversalOf('forward', '/a', null)).toBe('forward')
    // No position in the states (vue-router reports no direction).
    expect(traversalOf('', '/news/1', { current: '/news', forward: '/news/1' })).toBe('back')
    expect(traversalOf('', '/news', { back: '/news', current: '/news/1' })).toBe('forward')
    expect(traversalOf('', '/x', { back: '/a', forward: '/b' })).toBeUndefined()
    expect(traversalOf('', '/x', null)).toBeUndefined()
  })
})
