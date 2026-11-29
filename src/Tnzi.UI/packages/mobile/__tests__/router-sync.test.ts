import { describe, expect, it, vi } from 'vitest'
import {
  connectRouterSync,
  createRouterSync,
  matchRootPaths,
  normalizeMobilePath,
  type ConnectableRouter,
  type RouterSyncView,
} from '../src/headless/router-sync'

/**
 * A view and a router that behave like the real pair: each navigation
 * synchronously notifies its listener, which is where a loop would show up
 * as unbounded recursion or extra calls.
 */
function fakePair(isRoot: (p: string) => boolean, start = '/') {
  const history: string[] = [start]
  let routerPath = start
  const viewListeners: Array<(url: string) => void> = []
  const routerListeners: Array<(to: { fullPath: string }, from: unknown, failure?: unknown) => unknown> = []
  const calls = { navigate: [] as Array<[string, string]>, back: 0, replace: [] as string[] }
  const view: RouterSyncView = {
    currentUrl: () => history[history.length - 1],
    previousUrl: () => (history.length > 1 ? history[history.length - 2] : undefined),
    navigate(url, mode) {
      calls.navigate.push([url, mode])
      if (mode === 'root') history.splice(0, history.length, url)
      else history.push(url)
      viewListeners.forEach(l => l(url))
    },
    back() {
      calls.back += 1
      history.pop()
      viewListeners.forEach(l => l(history[history.length - 1]!))
    },
  }
  let refuse: string | null = null
  const router: ConnectableRouter = {
    currentRoute: { value: { get fullPath() { return routerPath } } },
    replace(path) {
      calls.replace.push(path)
      if (refuse === path) {
        routerListeners.forEach(l => l({ fullPath: path }, null, new Error('refused')))
        return Promise.resolve()
      }
      routerPath = path
      routerListeners.forEach(l => l({ fullPath: path }, null))
      return Promise.resolve()
    },
    afterEach(guard) {
      routerListeners.push(guard)
      return () => routerListeners.splice(routerListeners.indexOf(guard), 1)
    },
  }
  /** Something other than the view navigates vue-router (a page's router.push). */
  const routerPush = (path: string) => {
    routerPath = path
    routerListeners.forEach(l => l({ fullPath: path }, null))
  }
  /** The user taps a link in the view. */
  const viewPush = (url: string) => view.navigate(url, 'push')
  const connection = connectRouterSync(
    view,
    (l) => {
      viewListeners.push(l)
      return () => viewListeners.splice(viewListeners.indexOf(l), 1)
    },
    router,
    isRoot,
  )
  return { history, calls, router, routerPush, viewPush, view, connection, refuseNext: (p: string) => { refuse = p }, path: () => routerPath }
}

const roots = matchRootPaths(['/', '/settings'])

describe('createRouterSync: view -> router', () => {
  it('replaces the router address once and skips its echo', () => {
    const pair = fakePair(roots)
    pair.viewPush('/chat/1')
    expect(pair.path()).toBe('/chat/1')
    expect(pair.calls.replace).toEqual(['/chat/1'])
    // The echo of that replace did not drive the view again.
    expect(pair.calls.navigate).toEqual([['/chat/1', 'push']])
    expect(pair.history).toEqual(['/', '/chat/1'])
  })

  it('a back in the view replaces the router address back', () => {
    const pair = fakePair(roots)
    pair.viewPush('/chat/1')
    pair.view.back()
    expect(pair.path()).toBe('/')
    expect(pair.calls.replace).toEqual(['/chat/1', '/'])
    expect(pair.calls.back).toBe(1)
  })
})

describe('createRouterSync: router -> view', () => {
  it('pushes a non-root address', () => {
    const pair = fakePair(roots)
    pair.routerPush('/chat/5')
    expect(pair.calls.navigate).toEqual([['/chat/5', 'push']])
    expect(pair.history).toEqual(['/', '/chat/5'])
    // The view's change was the router's own: not replaced back.
    expect(pair.calls.replace).toEqual([])
  })

  it('replaces the whole stack for a root address', () => {
    const pair = fakePair(roots)
    pair.routerPush('/chat/5')
    pair.routerPush('/settings')
    expect(pair.calls.navigate).toEqual([['/chat/5', 'push'], ['/settings', 'root']])
    expect(pair.history).toEqual(['/settings'])
    expect(pair.calls.replace).toEqual([])
  })

  it('goes back when the address is one step back in the view', () => {
    const pair = fakePair(roots)
    pair.viewPush('/chat/1')
    pair.routerPush('/')
    expect(pair.calls.back).toBe(1)
    expect(pair.history).toEqual(['/'])
  })

  it('does nothing when the view already shows the address', () => {
    const pair = fakePair(roots)
    pair.viewPush('/chat/1')
    pair.routerPush('/chat/1/')
    expect(pair.calls.navigate).toHaveLength(1)
  })

  it('stops after disconnect', () => {
    const pair = fakePair(roots)
    pair.connection.disconnect()
    pair.routerPush('/chat/5')
    pair.viewPush('/chat/6')
    expect(pair.calls.navigate).toEqual([['/chat/6', 'push']])
    expect(pair.calls.replace).toEqual([])
  })
})

describe('createRouterSync: refused navigations', () => {
  it('brings the view back to where the router stayed when it refuses the view', () => {
    const pair = fakePair(roots)
    pair.refuseNext('/chat/9')
    pair.viewPush('/chat/9')
    expect(pair.path()).toBe('/')
    expect(pair.calls.back).toBe(1)
    expect(pair.history).toEqual(['/'])
  })

  it('ignores a refusal of something the view did not ask for', () => {
    const view = { currentUrl: () => '/', previousUrl: () => undefined, navigate: vi.fn(), back: vi.fn() }
    const sync = createRouterSync(view, { currentPath: () => '/', replace: vi.fn() }, roots)
    expect(sync.routerRefused('/elsewhere')).toBe('ignored')
    expect(view.navigate).not.toHaveBeenCalled()
  })
})

describe('createRouterSync outcomes', () => {
  it('reports echo, in-step and the action taken', () => {
    let current = '/'
    const view = { currentUrl: () => current, previousUrl: () => undefined, navigate: vi.fn((u: string) => { current = u }), back: vi.fn() }
    let routerPath = '/'
    const sync = createRouterSync(view, { currentPath: () => routerPath, replace: (p) => { routerPath = p } }, roots)
    expect(sync.routerChanged('/chat/1')).toBe('push')
    expect(sync.viewChanged('/chat/1')).toBe('echo')
    current = '/chat/2' // the user tapped a link in the view
    expect(sync.viewChanged('/chat/2')).toBe('router-replaced')
    expect(sync.routerChanged('/chat/2')).toBe('echo')
    expect(sync.routerChanged('/chat/2')).toBe('in-step')
    expect(sync.routerChanged('/settings')).toBe('root')
  })
})

describe('matchRootPaths / normalizeMobilePath', () => {
  it('matches exact paths, prefixes and regexps, ignoring query and trailing slash', () => {
    const m = matchRootPaths(['/', '/tabs/*', /^\/inbox\/\w+$/])
    expect(m('/')).toBe(true)
    expect(m('/?x=1')).toBe(true)
    expect(m('/tabs')).toBe(true)
    expect(m('/tabs/a/b')).toBe(true)
    expect(m('/inbox/x')).toBe(true)
    expect(m('/chat/1')).toBe(false)
    expect(m('/tabsx')).toBe(false)
  })

  it('normalises a trailing slash', () => {
    expect(normalizeMobilePath('/a/')).toBe('/a')
    expect(normalizeMobilePath('/')).toBe('/')
    expect(normalizeMobilePath(undefined)).toBeUndefined()
  })
})
