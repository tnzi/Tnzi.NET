/**
 * The address sync and the browser history: a page the view pushes adds a history entry, a back
 * of one page goes back one entry (when the entry under is that page), anything else replaces.
 * Against a real vue-router (memory history), whose `back()` comes back as a navigation of its
 * own, the way the browser's back button does.
 */
import { describe, expect, it } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { connectRouterSync, createRouterSync, matchRootPaths, viewMoveOf, type ConnectableRouter, type RouterSyncView } from '../src/headless/router-sync'

const Page = { render: () => null }
const settle = () => new Promise(r => setTimeout(r, 0))

async function setup(options: { historyEntries?: boolean; start?: string; under?: string[] } = {}) {
  const start = options.start ?? '/'
  const memory = createMemoryHistory()
  const router = createRouter({
    history: memory,
    routes: ['/', '/settings', '/chat/:id', '/chat/:id/info'].map(path => ({ path, component: Page })),
  })
  await router.push(start)
  await router.isReady()
  const entries = () => (memory as unknown as { position?: number }).position

  const stack: string[] = [...(options.under ?? []), start]
  const listeners: Array<(url: string) => void> = []
  const notify = () => listeners.forEach(l => l(stack[stack.length - 1]!))
  const view: RouterSyncView = {
    currentUrl: () => stack[stack.length - 1],
    previousUrl: () => (stack.length > 1 ? stack[stack.length - 2] : undefined),
    history: () => [...stack],
    navigate(url, mode) {
      if (mode === 'root') stack.splice(0, stack.length, url)
      else if (mode === 'replace') stack.splice(stack.length - 1, 1, url)
      else stack.push(url)
      notify()
    },
    back() {
      stack.pop()
      notify()
    },
  }
  connectRouterSync(
    view,
    (l) => {
      listeners.push(l)
      return () => listeners.splice(listeners.indexOf(l), 1)
    },
    router as unknown as ConnectableRouter,
    matchRootPaths(['/', '/settings']),
    { historyEntries: options.historyEntries },
  )
  return { router, stack, view, entries, memory }
}

describe('viewMoveOf', () => {
  it('tells a push, a back and anything else', () => {
    expect(viewMoveOf(['/'], ['/', '/a'])).toBe('push')
    expect(viewMoveOf(['/', '/a'], ['/'])).toBe('back')
    expect(viewMoveOf(['/', '/a'], ['/', '/b'])).toBe('replace')
    expect(viewMoveOf(['/', '/a', '/b'], ['/c'])).toBe('replace')
    expect(viewMoveOf(['/x'], ['/', '/a'])).toBe('replace')
    expect(viewMoveOf(['/a'], [])).toBe('replace')
    // The same page twice in a row is one page.
    expect(viewMoveOf(['/', '/'], ['/', '/', '/a'])).toBe('push')
    expect(viewMoveOf(['/'], ['/', '/', '/a'])).toBe('push')
    // One address, two spellings.
    expect(viewMoveOf(['/?b=1&a=2'], ['/?a=2&b=1', '/x'])).toBe('push')
  })
})

describe('router sync and the browser history', () => {
  it('a pushed page adds an entry; the view going back goes back one', async () => {
    const { router, stack, view, memory } = await setup()
    const base = memory.location
    view.navigate('/chat/1', 'push')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
    view.navigate('/chat/1/info', 'push')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/1/info')

    view.back()
    await settle()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
    expect(stack).toEqual(['/', '/chat/1'])
    // The router went back an entry rather than replacing: going back once more reaches the start.
    router.back()
    await settle()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe(base)
    expect(stack).toEqual(['/'])
  })

  it('the browser back (the router going back on its own) takes the view back one page', async () => {
    const { router, stack, view } = await setup()
    view.navigate('/chat/1', 'push')
    await settle()
    view.navigate('/chat/1/info', 'push')
    await settle()
    router.back()
    await settle()
    await settle()
    expect(stack).toEqual(['/', '/chat/1'])
    // And the view's own back after that still goes back an entry.
    view.back()
    await settle()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/')
    router.forward()
    await settle()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
  })

  it('a back onto a page the history has no entry for replaces (a deep link built its parents)', async () => {
    const { router, stack, view } = await setup({ start: '/chat/1/info', under: ['/', '/chat/1'] })
    view.back()
    await settle()
    await settle()
    expect(stack).toEqual(['/', '/chat/1'])
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
    // Replaced, not gone back: there is no entry before it to leave the app to.
    view.back()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/')
  })

  it('a root page and a page replaced in place replace the entry', async () => {
    const { router, view } = await setup()
    view.navigate('/chat/1', 'push')
    await settle()
    view.navigate('/chat/2', 'replace')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/2')
    view.navigate('/settings', 'root')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/settings')
    // Two entries: the start and the pushed one, replaced twice.
    router.back()
    await settle()
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/')
  })

  it('historyEntries: false replaces every time', async () => {
    const { router, view } = await setup({ historyEntries: false })
    view.navigate('/chat/1', 'push')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
    router.back()
    await settle()
    await settle()
    // Nothing under: the memory history stays where it is.
    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
  })

  it('goes back only when the history says the entry under is that page', () => {
    const calls: string[] = []
    const stack = ['/', '/a']
    const view: RouterSyncView = {
      currentUrl: () => stack[stack.length - 1],
      previousUrl: () => stack[stack.length - 2],
      history: () => [...stack],
      navigate: () => undefined,
      back: () => undefined,
    }
    let previous: string | null = '/elsewhere'
    let path = '/'
    const sync = createRouterSync(view, {
      currentPath: () => path,
      replace: (p) => { calls.push(`replace ${p}`); path = p },
      push: (p) => { calls.push(`push ${p}`); path = p },
      back: () => calls.push('back'),
      previousPath: () => previous,
    }, () => false)
    stack.splice(0, 2, '/')
    sync.viewChanged('/')
    stack.push('/b')
    expect(sync.viewChanged('/b')).toBe('router-pushed')
    stack.pop()
    // The history names another page under this entry: replace, never leave the app.
    expect(sync.viewChanged('/')).toBe('router-replaced')
    stack.push('/c')
    sync.viewChanged('/c')
    previous = '/'
    stack.pop()
    expect(sync.viewChanged('/')).toBe('router-back')
    expect(calls).toEqual(['push /b', 'replace /', 'push /c', 'back'])
  })

  it('an address rewritten in place replaces even when the history reads like a push', () => {
    const calls: string[] = []
    // The engine lists its first page twice; rewriting the top one reads as a push.
    const stack = ['/news', '/news']
    const view: RouterSyncView = {
      currentUrl: () => stack[stack.length - 1],
      previousUrl: () => stack[stack.length - 2],
      history: () => [...stack],
      navigate: () => undefined,
      back: () => undefined,
    }
    let path = '/news'
    const sync = createRouterSync(view, {
      currentPath: () => path,
      replace: (p) => { calls.push(`replace ${p}`); path = p },
      push: (p) => { calls.push(`push ${p}`); path = p },
      back: () => calls.push('back'),
      previousPath: () => null,
    }, () => true)
    stack.splice(1, 1, '/news?view=x')
    expect(sync.viewChanged('/news?view=x', 'replace')).toBe('router-replaced')
    expect(calls).toEqual(['replace /news?view=x'])
  })
})
