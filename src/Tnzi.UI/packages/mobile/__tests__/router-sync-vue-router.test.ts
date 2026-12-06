/**
 * The address sync against a real vue-router (memory history), for what a
 * fake router cannot show: how vue-router reports a guard redirect (one
 * `afterEach` for the final address, with `redirectedFrom`) and a navigation
 * cancelled by a newer one (`afterEach` with a cancellation failure, in
 * whatever order the guards finish).
 */
import { describe, expect, it } from 'vitest'
import { createMemoryHistory, createRouter, type Router } from 'vue-router'
import { connectRouterSync, matchRootPaths, type ConnectableRouter, type RouterSyncView } from '../src/headless/router-sync'

const Page = { render: () => null }

/** A promise a test resolves by hand: a guard that waits on it is "slow". */
function deferred() {
  let resolve!: () => void
  const promise = new Promise<void>(r => { resolve = r })
  return { promise, resolve }
}

const settle = () => new Promise(r => setTimeout(r, 0))

async function setup(guard: Parameters<Router['beforeEach']>[0]) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: ['/', '/settings', '/login', '/secret', '/slow', '/blocked', '/chat/:id'].map(path => ({ path, component: Page })),
  })
  await router.push('/')
  await router.isReady()
  router.beforeEach(guard)

  const history: string[] = ['/']
  const listeners: Array<(url: string) => void> = []
  const calls = { navigate: [] as Array<[string, string]>, back: 0 }
  const notify = () => listeners.forEach(l => l(history[history.length - 1]!))
  const view: RouterSyncView = {
    currentUrl: () => history[history.length - 1],
    previousUrl: () => (history.length > 1 ? history[history.length - 2] : undefined),
    navigate(url, mode) {
      calls.navigate.push([url, mode])
      if (mode === 'root') history.splice(0, history.length, url)
      else if (mode === 'replace') history.splice(history.length - 1, 1, url)
      else history.push(url)
      notify()
    },
    back() {
      calls.back += 1
      history.pop()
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
  )
  /** The person taps a link in the view. */
  const tap = (url: string) => view.navigate(url, 'push')
  return { router, history, calls, tap }
}

describe('router sync with vue-router: guard redirects', () => {
  it('replaces the page the view pushed with the address the guard sent it to', async () => {
    const { router, history, calls, tap } = await setup(to => (to.path === '/secret' ? '/login' : true))
    tap('/chat/1')
    await settle()
    tap('/secret')
    await settle()

    expect(router.currentRoute.value.fullPath).toBe('/login')
    // `/secret` is not left under `/login`: Back from the sign-in page goes to
    // the chat, not to the guarded page (which would redirect again).
    expect(history).toEqual(['/', '/chat/1', '/login'])
    expect(calls.back).toBe(0)
  })

  it('goes back when the guard sends the view to the page under it', async () => {
    const { router, history, tap } = await setup(to => (to.path === '/secret' ? '/chat/1' : true))
    tap('/chat/1')
    await settle()
    tap('/secret')
    await settle()

    expect(router.currentRoute.value.fullPath).toBe('/chat/1')
    expect(history).toEqual(['/', '/chat/1'])
  })

  it('pushes as before when the redirected navigation was the router\'s own', async () => {
    const { router, history } = await setup(to => (to.path === '/secret' ? '/login' : true))
    await router.push('/secret')
    await settle()
    expect(history).toEqual(['/', '/login'])
  })

  it('brings the view back when a guard refuses its navigation', async () => {
    const { router, history, calls, tap } = await setup(to => to.path !== '/blocked')
    tap('/blocked')
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/')
    expect(history).toEqual(['/'])
    expect(calls.back).toBe(1)
  })
})

describe('router sync with vue-router: cancelled navigations', () => {
  it('does not step the view back when its navigation is cancelled by the app\'s', async () => {
    const slow = deferred()
    const other = deferred()
    const { router, history, calls, tap } = await setup(async (to) => {
      if (to.path === '/slow') await slow.promise
      if (to.path === '/chat/2') await other.promise
      return true
    })
    tap('/slow')
    const push = router.push('/chat/2')
    // The view's navigation finishes its guard first and finds itself cancelled.
    slow.resolve()
    await settle()
    expect(calls.back).toBe(0)
    expect(history).toEqual(['/', '/slow'])

    other.resolve()
    await push
    await settle()
    expect(router.currentRoute.value.fullPath).toBe('/chat/2')
    // The page vue-router never reached gives way to the one it did.
    expect(history).toEqual(['/', '/chat/2'])
    expect(calls.back).toBe(0)
  })

  it('takes the view back when the navigation that cancelled its own is refused', async () => {
    const slow = deferred()
    const other = deferred()
    const { router, history, tap } = await setup(async (to) => {
      if (to.path === '/slow') await slow.promise
      if (to.path === '/blocked') {
        await other.promise
        return false
      }
      return true
    })
    tap('/slow')
    const push = router.push('/blocked')
    slow.resolve()
    await settle()
    other.resolve()
    await push
    await settle()

    expect(router.currentRoute.value.fullPath).toBe('/')
    expect(history).toEqual(['/'])
  })

  it('keeps the view where it is when its navigation is cancelled by a later one of its own', async () => {
    const slow = deferred()
    const { router, history, calls, tap } = await setup(async (to) => {
      if (to.path === '/slow') await slow.promise
      return true
    })
    tap('/slow')
    tap('/chat/3')
    await settle()
    slow.resolve()
    await settle()

    expect(router.currentRoute.value.fullPath).toBe('/chat/3')
    expect(history).toEqual(['/', '/slow', '/chat/3'])
    expect(calls.back).toBe(0)
    expect(calls.navigate).toEqual([['/slow', 'push'], ['/chat/3', 'push']])
  })
})
