import { describe, expect, it } from 'vitest'
import { createMobileStacks, type MobileStack } from '../src/headless/mobile-stacks'
import { rootMatcherFromRoutes, type MobileRoute } from '../src/headless/mobile-routes'
import { connectRouterSync, type ConnectableRouter } from '../src/headless/router-sync'

const Page = { render: () => null }
const routes: MobileRoute[] = [
  { path: '/', component: Page, root: true },
  { path: '/chats/:id', component: Page },
  { path: '/settings', component: Page, sheet: 'settings' },
  { path: '/settings/profile', component: Page, sheet: 'settings', parent: '/settings' },
  { path: '/settings/profile/avatar', component: Page, sheet: 'settings', parent: '/settings/profile' },
  { path: '/compose', component: Page, sheet: 'compose' },
]

/** A stack that navigates synchronously and reports each change. */
function fakeStack(start: string[], onChange: (url: string) => void): MobileStack & { h: string[] } {
  const h = [...start]
  return {
    h,
    currentUrl: () => h[h.length - 1],
    history: () => [...h],
    navigate(url, options) {
      if (options?.reloadAll) h.splice(0, h.length, url)
      else if (options?.reloadCurrent) h.splice(h.length - 1, 1, url)
      else h.push(url)
      onChange(url)
    },
    back() {
      h.pop()
      onChange(h[h.length - 1]!)
    },
  }
}

function setup(start = '/') {
  const log: string[] = []
  let sheetStack: (MobileStack & { h: string[] }) | null = null
  const events: string[] = []
  // eslint-disable-next-line prefer-const
  let stacks: ReturnType<typeof createMobileStacks>
  const main = fakeStack([start], url => stacks.mainChanged(url))
  stacks = createMobileStacks({
    routes,
    main,
    presenter: {
      open(group, url, under) {
        events.push(`open ${group} ${url} under ${under.join(',')}`)
        sheetStack = fakeStack([...under, url], u => stacks.sheetChanged(u))
        stacks.sheetReady(sheetStack)
      },
      close() {
        events.push('close')
        sheetStack = null
      },
    },
  })
  stacks.subscribe(url => log.push(url))
  return { stacks, main, log, events, sheet: () => sheetStack }
}

describe('createMobileStacks', () => {
  it('an address of a sheet group opens the sheet with that page as its root', () => {
    const t = setup()
    t.stacks.route('/settings')
    expect(t.events).toEqual(['open settings /settings under '])
    expect(t.stacks.sheetGroup).toBe('settings')
    expect(t.stacks.view.currentUrl()).toBe('/settings')
    expect(t.stacks.view.previousUrl()).toBe('/')
    expect(t.log).toEqual(['/settings'])
    expect(t.main.h).toEqual(['/'])
  })

  it('deeper addresses of the group push inside the sheet, and back pops them', () => {
    const t = setup()
    t.stacks.route('/settings')
    t.stacks.route('/settings/profile')
    expect(t.sheet()!.h).toEqual(['/settings', '/settings/profile'])
    expect(t.stacks.view.previousUrl()).toBe('/settings')
    // Going to the page under is a back, not a second push.
    t.stacks.route('/settings')
    expect(t.sheet()!.h).toEqual(['/settings'])
    expect(t.log).toEqual(['/settings', '/settings/profile', '/settings'])
  })

  it('back on the sheet root closes the sheet and the place is the page underneath', () => {
    const t = setup()
    t.stacks.route('/chats/1')
    t.stacks.route('/settings')
    expect(t.stacks.backFromSheet()).toBe(true)
    expect(t.events).toContain('close')
    expect(t.stacks.sheetGroup).toBeNull()
    expect(t.log.at(-1)).toBe('/chats/1')
    t.stacks.sheetClosed()
    expect(t.log.at(-1)).toBe('/chats/1')
  })

  it('back inside the sheet above its root is the sheet own', () => {
    const t = setup()
    t.stacks.route('/settings')
    t.stacks.route('/settings/profile')
    expect(t.stacks.backFromSheet()).toBe(false)
  })

  it('an address outside the group closes the sheet and navigates the main view', () => {
    const t = setup()
    t.stacks.route('/settings')
    expect(t.stacks.redirectFromSheet('/chats/2', {})).toBe(true)
    expect(t.events).toEqual(['open settings /settings under ', 'close'])
    expect(t.main.h).toEqual(['/', '/chats/2'])
    expect(t.log).toEqual(['/settings', '/chats/2'])
  })

  it('an address of the group from the sheet stays in the sheet', () => {
    const t = setup()
    t.stacks.route('/settings')
    expect(t.stacks.redirectFromSheet('/settings/profile', {})).toBe(false)
  })

  it('a main-view link to a sheet address is taken by the sheet', () => {
    const t = setup()
    expect(t.stacks.redirectFromMain('/settings', {})).toBe(true)
    expect(t.stacks.redirectFromMain('/chats/1', {})).toBe(true) // a sheet is open: it closes first
    expect(t.stacks.sheetGroup).toBeNull()
    expect(t.stacks.redirectFromMain('/chats/2', {})).toBe(false)
  })

  it('closing by a swipe announces the main page', () => {
    const t = setup()
    t.stacks.route('/settings')
    t.stacks.sheetClosed()
    expect(t.log).toEqual(['/settings', '/'])
  })

  it('another group replaces the open sheet', () => {
    const t = setup()
    t.stacks.route('/settings')
    t.stacks.route('/compose')
    expect(t.events).toEqual(['open settings /settings under ', 'close', 'open compose /compose under '])
    expect(t.stacks.sheetGroup).toBe('compose')
  })

  it('a replace swaps the page on top of the stack it lands in', () => {
    const t = setup()
    t.stacks.view.navigate('/chats/1', 'push')
    t.stacks.view.navigate('/chats/2', 'replace')
    expect(t.main.h).toEqual(['/', '/chats/2'])

    t.stacks.route('/settings')
    t.stacks.route('/settings/profile')
    t.stacks.view.navigate('/settings/profile/avatar', 'replace')
    expect(t.sheet()!.h).toEqual(['/settings', '/settings/profile/avatar'])
  })

  it('a replace by an address outside the open sheet closes it and leaves the main stack whole', () => {
    const t = setup()
    t.stacks.view.navigate('/chats/1', 'push')
    t.stacks.route('/settings')
    t.stacks.view.navigate('/chats/2', 'replace')
    expect(t.events).toContain('close')
    expect(t.main.h).toEqual(['/', '/chats/1', '/chats/2'])
  })

  it('a deep link builds the stack inside the sheet', () => {
    const t = setup()
    t.stacks.openDeep('/settings/profile/avatar')
    expect(t.events).toEqual(['open settings /settings/profile/avatar under /settings,/settings/profile'])
    expect(t.stacks.view.previousUrl()).toBe('/settings/profile')
  })

  it('keeps vue-router in step with the sheet', () => {
    const t = setup()
    let routerPath = '/'
    const guards: Array<(to: { fullPath: string }, from: unknown, failure?: unknown) => unknown> = []
    const router: ConnectableRouter = {
      currentRoute: { value: { get fullPath() { return routerPath } } },
      replace(path) {
        routerPath = path
        guards.forEach(g => g({ fullPath: path }, null))
        return Promise.resolve()
      },
      afterEach(g) {
        guards.push(g)
        return () => {}
      },
    }
    const push = (path: string) => {
      routerPath = path
      guards.forEach(g => g({ fullPath: path }, null))
    }
    connectRouterSync(t.stacks.view, l => t.stacks.subscribe(l), router, rootMatcherFromRoutes(routes))

    // vue-router opens the sheet and pushes inside it.
    push('/settings')
    expect(t.stacks.sheetGroup).toBe('settings')
    push('/settings/profile')
    expect(t.sheet()!.h).toEqual(['/settings', '/settings/profile'])
    // The person goes back inside the sheet: the router follows.
    t.sheet()!.back()
    expect(routerPath).toBe('/settings')
    // The sheet is swiped away: the router follows to the page underneath.
    t.stacks.sheetClosed()
    expect(routerPath).toBe('/')
    // vue-router leaves a sheet for a main address: the sheet closes, the main view pushes, no extra replace.
    push('/settings')
    push('/chats/3')
    expect(t.stacks.sheetGroup).toBeNull()
    expect(t.main.h).toEqual(['/', '/chats/3'])
    expect(routerPath).toBe('/chats/3')
    // ... and back to the page the sheet was opened from: closes, no main navigation.
    push('/settings')
    push('/chats/3')
    expect(t.main.h).toEqual(['/', '/chats/3'])
    expect(routerPath).toBe('/chats/3')
  })
})
