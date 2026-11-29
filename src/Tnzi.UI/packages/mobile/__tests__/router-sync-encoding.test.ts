import { describe, expect, it, vi } from 'vitest'
import {
  canonicalMobileUrl,
  createRouterSync,
  matchRootPaths,
  sameMobileUrl,
} from '../src/headless/router-sync'

const viewUrl = '/email/message?in=tan%40x.com&id=AAMkAD%2Fx%2B1%3D%3D'
const routerUrl = '/email/message?in=tan@x.com&id=AAMkAD/x%2B1=='

describe('sameMobileUrl', () => {
  it('treats the view spelling and vue-router spelling of one address as one', () => {
    expect(sameMobileUrl(viewUrl, routerUrl)).toBe(true)
    expect(canonicalMobileUrl(viewUrl)).toBe(canonicalMobileUrl(routerUrl))
  })

  it('decodes non-ASCII path segments', () => {
    expect(sameMobileUrl('/library/drive/%E6%96%87%E4%BB%B6', '/library/drive/文件')).toBe(true)
    expect(sameMobileUrl('/library/drive/文件/', '/library/drive/文件')).toBe(true)
  })

  it('ignores the order of query parameters, not their values', () => {
    expect(sameMobileUrl('/a?x=1&y=2', '/a?y=2&x=1')).toBe(true)
    expect(sameMobileUrl('/a?x=1', '/a?x=2')).toBe(false)
    expect(sameMobileUrl('/a?x=1&x=2', '/a?x=2&x=1')).toBe(false)
    expect(sameMobileUrl('/a', '/a?x=1')).toBe(false)
  })

  it('keeps a literal plus apart from a space', () => {
    expect(sameMobileUrl('/s?q=a%2Bb', '/s?q=a+b')).toBe(false)
    expect(sameMobileUrl('/s?q=a%20b', '/s?q=a+b')).toBe(true)
  })

  it('a path segment holding an encoded slash is not two segments', () => {
    expect(sameMobileUrl('/f/a%2Fb', '/f/a/b')).toBe(false)
  })

  it('survives malformed escapes', () => {
    expect(sameMobileUrl('/a/%E0%A4%A', '/a/%E0%A4%A')).toBe(true)
    expect(() => canonicalMobileUrl('/a?x=%zz')).not.toThrow()
  })

  it('undefined is never the same as anything', () => {
    expect(sameMobileUrl(undefined, '/')).toBe(false)
    expect(sameMobileUrl('/', null)).toBe(false)
  })

  it('root patterns match decoded paths', () => {
    expect(matchRootPaths(['/library/文件'])('/library/%E6%96%87%E4%BB%B6')).toBe(true)
  })
})

describe('createRouterSync with re-encoded addresses', () => {
  it('the router settling on its own spelling of the view address is an echo, not a second push', () => {
    const history = ['/', viewUrl]
    let routerPath = '/'
    const view = {
      currentUrl: () => history[history.length - 1],
      previousUrl: () => history[history.length - 2],
      navigate: vi.fn(),
      back: vi.fn(),
    }
    const sync = createRouterSync(view, { currentPath: () => routerPath, replace: (p) => { routerPath = p } }, () => false)
    expect(sync.viewChanged(viewUrl)).toBe('router-replaced')
    routerPath = routerUrl
    expect(sync.routerChanged(routerUrl)).toBe('echo')
    // Again (a second afterEach for the same address): the view already shows it.
    expect(sync.routerChanged(routerUrl)).toBe('in-step')
    expect(view.navigate).not.toHaveBeenCalled()
    expect(view.back).not.toHaveBeenCalled()
  })

  it('the view showing the router spelling is in step', () => {
    const view = { currentUrl: () => viewUrl, previousUrl: () => undefined, navigate: vi.fn(), back: vi.fn() }
    const replace = vi.fn()
    const sync = createRouterSync(view, { currentPath: () => routerUrl, replace }, () => false)
    expect(sync.viewChanged(viewUrl)).toBe('in-step')
    expect(replace).not.toHaveBeenCalled()
  })

  it('two quick view navigations: the first settling late is still an echo', () => {
    const history = ['/']
    let routerPath = '/'
    const view = {
      currentUrl: () => history[history.length - 1],
      previousUrl: () => history[history.length - 2],
      navigate: vi.fn(),
      back: vi.fn(),
    }
    const sync = createRouterSync(view, { currentPath: () => routerPath, replace: () => {} }, () => false)
    history.push('/a')
    sync.viewChanged('/a')
    history.push('/b')
    sync.viewChanged('/b')
    routerPath = '/a'
    expect(sync.routerChanged('/a')).toBe('echo')
    routerPath = '/b'
    expect(sync.routerChanged('/b')).toBe('echo')
    expect(view.back).not.toHaveBeenCalled()
    expect(view.navigate).not.toHaveBeenCalled()
  })

  it('a navigation the router abandoned for a later one of the view is not undone', () => {
    const history = ['/', '/a', '/b']
    const view = { currentUrl: () => history[history.length - 1], previousUrl: () => history[history.length - 2], navigate: vi.fn(), back: vi.fn() }
    let routerPath = '/'
    const sync = createRouterSync(view, { currentPath: () => routerPath, replace: () => {} }, () => false)
    sync.viewChanged('/a')
    sync.viewChanged('/b')
    expect(sync.routerRefused('/a')).toBe('ignored')
    routerPath = '/b'
    expect(sync.routerChanged('/b')).toBe('echo')
    expect(view.back).not.toHaveBeenCalled()
  })
})
