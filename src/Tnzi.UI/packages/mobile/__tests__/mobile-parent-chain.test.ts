import { describe, expect, it } from 'vitest'
import { matchMobileRoute, mobileParentChain, parentOf, rootMatcherFromRoutes, sheetGroupOf, type MobileRoute } from '../src/headless/mobile-routes'

const Page = { render: () => null }
const routes: MobileRoute[] = [
  { path: '/', component: Page, root: true },
  { path: '/books', component: Page, root: true },
  { path: '/books/overview', component: Page, parent: '/books' },
  { path: '/books/:book/entries/:entry', component: Page, parent: r => `/books/${r.params.book}` },
  { path: '/books/:book', component: Page, parent: '/books' },
  { path: '/connectors', component: Page },
  { path: '/connectors/:id', component: Page, parent: '/connectors' },
  { path: '/library/drive/:name', component: Page, parent: () => undefined },
  { path: '/loop/a', component: Page, parent: '/loop/b' },
  { path: '/loop/b', component: Page, parent: '/loop/a' },
  { path: '/settings', component: Page, sheet: 'settings' },
  { path: '/settings/profile', component: Page, sheet: 'settings', parent: '/settings' },
  { path: '/settings/profile/avatar', component: Page, sheet: 'settings', parent: '/settings/profile' },
]
const isRoot = rootMatcherFromRoutes(routes)

describe('matchMobileRoute', () => {
  it('reads params and query, decoded', () => {
    const m = matchMobileRoute(routes, '/library/drive/%E6%96%87%E4%BB%B6?x=a%40b')
    expect(m?.route.path).toBe('/library/drive/:name')
    expect(m?.info.params).toEqual({ name: '文件' })
    expect(m?.info.query).toEqual({ x: 'a@b' })
  })

  it('first matching route wins, static before params when listed first', () => {
    expect(matchMobileRoute(routes, '/books/overview')?.route.path).toBe('/books/overview')
    expect(matchMobileRoute(routes, '/books/7')?.route.path).toBe('/books/:book')
    expect(matchMobileRoute(routes, '/nowhere')).toBeNull()
  })
})

describe('mobileParentChain', () => {
  it('a fixed parent that is a root page', () => {
    expect(mobileParentChain(routes, '/books/overview', { isRoot, home: '/' })).toEqual(['/books'])
  })

  it('a parent computed from the params, followed upwards', () => {
    expect(parentOf(routes, '/books/7/entries/3')).toBe('/books/7')
    expect(mobileParentChain(routes, '/books/7/entries/3', { isRoot, home: '/' })).toEqual(['/books', '/books/7'])
  })

  it('a chain that ends on a page that is not a root gets home under it', () => {
    expect(mobileParentChain(routes, '/connectors/github', { isRoot, home: '/' })).toEqual(['/', '/connectors'])
  })

  it('no parent: home only', () => {
    expect(mobileParentChain(routes, '/library/drive/x', { isRoot, home: '/' })).toEqual(['/'])
    expect(mobileParentChain(routes, '/library/drive/x', { isRoot })).toEqual([])
  })

  it('a root page has nothing under it', () => {
    expect(mobileParentChain(routes, '/books', { isRoot, home: '/' })).toEqual([])
  })

  it('stops on a cycle', () => {
    const chain = mobileParentChain(routes, '/loop/a', { isRoot, home: '/' })
    expect(chain).toEqual(['/', '/loop/b'])
  })

  it('stays inside a sheet group', () => {
    const within = (u: string) => sheetGroupOf(routes, u) === 'settings'
    expect(mobileParentChain(routes, '/settings/profile/avatar', { isRoot, within })).toEqual(['/settings', '/settings/profile'])
    expect(sheetGroupOf(routes, '/books')).toBeUndefined()
  })
})
