import { describe, it, expect, beforeEach, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter, type RouteLocationNormalized } from 'vue-router'
import { createAuthGuard, createModuleGuard, createPermissionGuard } from '../../src/router/guards'
import { useAdminAuthStore } from '../../src/stores/useAdminAuthStore'
import { useAdminTabStore } from '../../src/stores/useAdminTabStore'
import { useAdminRouteStore } from '../../src/stores/useAdminRouteStore'
import { defaultAdminRoutes } from '../../src/router/routes'

function fakeRoute(
  path: string,
  meta: Record<string, unknown> = {},
  name?: string,
): RouteLocationNormalized {
  return {
    path,
    fullPath: path,
    name: name ?? (path.replace(/\//g, '') || 'home'),
    hash: '',
    query: {},
    params: {},
    meta,
    matched: [],
    redirectedFrom: undefined,
  } as unknown as RouteLocationNormalized
}

function loginAs(permissions: string[] = []) {
  const auth = useAdminAuthStore()
  auth.setToken('test-token')
  auth.setUserInfo({ id: '1', username: 'tester', roles: [], permissions })
}

describe('createAuthGuard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('redirects to an explicit loginPath when not logged in and requiresAuth !== false', async () => {
    const guard = createAuthGuard({ loginPath: '/login' }) as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(result).toBe('/login')
  })

  it('redirects by route NAME when no loginPath is configured (prefix-agnostic default)', async () => {
    const guard = createAuthGuard() as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(result).toEqual({ name: 'login' })
  })

  it('allows navigation when logged in', async () => {
    loginAs()
    const guard = createAuthGuard() as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('allows navigation when requiresAuth is false even without login', async () => {
    const guard = createAuthGuard() as any
    const result = await guard(fakeRoute('/login', { requiresAuth: false }), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('calls resolveSession when signed out and allows navigation if it resolves true', async () => {
    const resolveSession = vi.fn(async () => true)
    const guard = createAuthGuard({ resolveSession }) as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(resolveSession).toHaveBeenCalledTimes(1)
    expect(result).toBe(true)
  })

  it('redirects to login when resolveSession resolves false (restore failed / no session)', async () => {
    const resolveSession = vi.fn(async () => false)
    const guard = createAuthGuard({ resolveSession }) as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(resolveSession).toHaveBeenCalledTimes(1)
    expect(result).toEqual({ name: 'login' })
  })

  it('always consults resolveSession when provided (token-authoritative, not short-circuited by persisted isLogin)', async () => {
    loginAs() // admin store shows isLogin, but the resolver is authoritative
    const resolveSession = vi.fn(async () => true)
    const guard = createAuthGuard({ resolveSession }) as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(resolveSession).toHaveBeenCalledTimes(1) // NOT skipped despite store isLogin
    expect(result).toBe(true)
  })

  it('without a resolver falls back to the plain store isLogin check (legacy)', async () => {
    loginAs()
    const guard = createAuthGuard() as any
    const result = await guard(fakeRoute('/admin/users', { requiresAuth: true }), fakeRoute('/'))
    expect(result).toBe(true)
  })
})

describe('createPermissionGuard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('passes when route meta.permission is empty', async () => {
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/users'), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('redirects to an explicit forbiddenPath when permission missing', async () => {
    loginAs([])
    const guard = createPermissionGuard({ forbiddenPath: '/403' }) as any
    const result = await guard(
      fakeRoute('/admin/users', { permission: 'user.view' }),
      fakeRoute('/'),
    )
    expect(result).toBe('/403')
  })

  it('redirects by route NAME when no forbiddenPath is configured', async () => {
    loginAs([])
    const guard = createPermissionGuard() as any
    const result = await guard(
      fakeRoute('/admin/users', { permission: 'user.view' }),
      fakeRoute('/'),
    )
    expect(result).toEqual({ name: 'forbidden' })
  })

  it('passes when user has required permission', async () => {
    loginAs(['user.view'])
    const guard = createPermissionGuard() as any
    const result = await guard(
      fakeRoute('/admin/users', { permission: 'user.view' }),
      fakeRoute('/'),
    )
    expect(result).toBe(true)
  })

  // The shell records tabs once a navigation has landed inside it. A guard runs
  // before that: a tab added here outlived a navigation a later guard
  // cancelled, and a public page rendered outside the shell got one too.
  it('records no tab for the route it lets through', async () => {
    const auth = useAdminAuthStore()
    auth.isSuperUser = true
    const tabStore = useAdminTabStore()
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/users', { title: 'Users' }, 'admin.users'), fakeRoute('/'))
    expect(result).toBe(true)
    expect(tabStore.tabs).toEqual([])
  })

  it('a navigation a later guard cancels leaves the tab bar as it was', async () => {
    useAdminAuthStore().isSuperUser = true
    const tabStore = useAdminTabStore()
    const page = { render: () => null }
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/', name: 'home', component: page },
        { path: '/admin/users', name: 'identity.users', component: page, meta: { title: 'Users' } },
      ],
    })
    router.beforeEach(createPermissionGuard())
    router.beforeEach((to) => to.name !== 'identity.users')
    await router.push('/')
    await router.push('/admin/users')
    expect(router.currentRoute.value.name).toBe('home')
    expect(tabStore.tabs).toEqual([])
    expect(tabStore.activeTabId).toBe('')
  })

  it('redirects to forbidden when a role-gated route requires a role the user lacks', async () => {
    const auth = useAdminAuthStore()
    auth.setToken('t')
    auth.setUserInfo({ id: '1', username: 'u', roles: ['Lawyer'], permissions: [] })
    const guard = createPermissionGuard({ forbiddenPath: '/403' }) as any
    const result = await guard(fakeRoute('/admin/staff', { roles: ['Owner', 'Management'] }), fakeRoute('/'))
    expect(result).toBe('/403')
  })

  it('passes a role-gated route when the user holds one of the roles', async () => {
    const auth = useAdminAuthStore()
    auth.setToken('t')
    auth.setUserInfo({ id: '1', username: 'u', roles: ['Management'], permissions: [] })
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/staff', { roles: ['Owner', 'Management'] }), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('role gate is case-insensitive (backend role casing may differ from meta.roles)', async () => {
    const auth = useAdminAuthStore()
    auth.setToken('t')
    auth.setUserInfo({ id: '1', username: 'u', roles: ['owner'], permissions: [] }) // lowercase from backend
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/staff', { roles: ['Owner'] }), fakeRoute('/')) // PascalCase meta
    expect(result).toBe(true) // passes - mirrors the case-insensitive sidebar filter, no phantom 403
  })

  it('super-user bypasses the role gate', async () => {
    const auth = useAdminAuthStore()
    auth.setToken('t')
    auth.setUserInfo({ id: '1', username: 'u', roles: [], permissions: [] })
    auth.setSuperUser(true)
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/staff', { roles: ['Owner'] }), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('fails open on a role-gated route while permissions are still loading (userInfo null)', async () => {
    const auth = useAdminAuthStore()
    auth.setToken('t') // token set, userInfo not yet loaded → fail-open
    const guard = createPermissionGuard() as any
    const result = await guard(fakeRoute('/admin/staff', { roles: ['Owner'] }), fakeRoute('/'))
    expect(result).toBe(true)
  })
})

describe('createModuleGuard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  function seed(available: Set<string> | null) {
    const store = useAdminRouteStore()
    store.setAuthRoutes([
      {
        name: 'finance',
        path: '/finance',
        meta: { title: 'Finance', moduleGate: true },
        children: [{ name: 'finance.accounts', path: 'accounts', meta: { title: 'Accounts' } }],
      },
      { name: 'identity', path: '/identity', meta: { title: 'Identity', moduleGate: true } },
    ])
    store.setAvailableModules(available)
  }

  it('passes when the module signal is unavailable (fail-open)', async () => {
    seed(null)
    const guard = createModuleGuard() as any
    const result = await guard(fakeRoute('/finance', {}, 'finance'), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('bounces navigation into an unloaded module to the forbidden route', async () => {
    seed(new Set(['identity'])) // finance not loaded
    const guard = createModuleGuard() as any
    const result = await guard(fakeRoute('/finance', {}, 'finance'), fakeRoute('/'))
    expect(result).toEqual({ name: 'forbidden' })
  })

  it('bounces a descendant of an unloaded module too', async () => {
    seed(new Set(['identity']))
    const guard = createModuleGuard() as any
    const result = await guard(fakeRoute('/finance/accounts', {}, 'finance.accounts'), fakeRoute('/'))
    expect(result).toEqual({ name: 'forbidden' })
  })

  it('redirects to an explicit forbiddenPath when configured', async () => {
    seed(new Set(['identity']))
    const guard = createModuleGuard({ forbiddenPath: '/403' }) as any
    const result = await guard(fakeRoute('/finance', {}, 'finance'), fakeRoute('/'))
    expect(result).toBe('/403')
  })

  it('passes navigation into a loaded module', async () => {
    seed(new Set(['identity', 'finance']))
    const guard = createModuleGuard() as any
    const result = await guard(fakeRoute('/finance', {}, 'finance'), fakeRoute('/'))
    expect(result).toBe(true)
  })

  it('holds for super users (module gate is orthogonal to permissions)', async () => {
    const auth = useAdminAuthStore()
    auth.isSuperUser = true
    seed(new Set(['identity']))
    const guard = createModuleGuard() as any
    const result = await guard(fakeRoute('/finance', {}, 'finance'), fakeRoute('/'))
    expect(result).toEqual({ name: 'forbidden' })
  })
})

// A page inside a module needs the module node's gate as well as its own.
// vue-router merges `meta` down the matched chain and a child's `permission`
// overwrites its parent's, so reading only `to.meta` let an account holding
// `user.view` but not `identity.view` open `/identity/users` by typing it,
// although the sidebar hides the whole Identity subtree from it.
describe('createPermissionGuard - ancestor gates', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  function frameworkRouter() {
    return createRouter({ history: createMemoryHistory(), routes: defaultAdminRoutes })
  }

  function gateCodes(meta: Record<string, unknown> | undefined): string[] {
    if (!meta) return []
    if (typeof meta.permission === 'string' && meta.permission) return [meta.permission]
    return Array.isArray(meta.permissions) ? (meta.permissions as string[]).slice(0, 1) : []
  }

  /** Every framework page below a gated ancestor, resolved with dummy params. */
  function pagesUnderGatedAncestors() {
    const router = frameworkRouter()
    return router
      .getRoutes()
      .map((record) => router.resolve(record.path.replace(/:(\w+)[^/]*/g, 'x')))
      .filter((to) => to.matched.length > 1 && to.matched.slice(0, -1).some((r) => gateCodes(r.meta).length > 0))
  }

  it('bounces a page whose module gate is not held, even with the page gate', async () => {
    loginAs(['user.view'])
    const to = frameworkRouter().resolve({ name: 'identity.users' })
    expect(to.meta.permission).toBe('user.view') // the merged meta only asks for the page code
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toEqual({ name: 'forbidden' })
  })

  it('bounces a detail page reached by id under the same rule', async () => {
    loginAs(['user.view'])
    const to = frameworkRouter().resolve({ name: 'identity.users.detail', params: { id: '42' } })
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toEqual({ name: 'forbidden' })
  })

  it('passes when both the module gate and the page gate are held', async () => {
    loginAs(['identity.view', 'user.view'])
    const to = frameworkRouter().resolve({ name: 'identity.users' })
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toBe(true)
  })

  it('holding the module gate alone does not open a page with its own gate', async () => {
    loginAs(['identity.view'])
    const to = frameworkRouter().resolve({ name: 'identity.users' })
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toEqual({ name: 'forbidden' })
  })

  it('super users pass regardless of ancestor gates', async () => {
    loginAs([])
    useAdminAuthStore().setSuperUser(true)
    const to = frameworkRouter().resolve({ name: 'identity.users' })
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toBe(true)
  })

  it('fails open before the permission list loads', async () => {
    useAdminAuthStore().setToken('t')
    const to = frameworkRouter().resolve({ name: 'identity.users' })
    expect(await (createPermissionGuard() as any)(to, fakeRoute('/'))).toBe(true)
  })

  it('applies to every framework module tree', async () => {
    const pages = pagesUnderGatedAncestors()
    expect(pages.length).toBeGreaterThan(50)
    const guard = createPermissionGuard() as any
    for (const to of pages) {
      const chain = to.matched.flatMap((r) => gateCodes(r.meta as Record<string, unknown>))
      const ancestorCodes = to.matched.slice(0, -1).flatMap((r) => gateCodes(r.meta as Record<string, unknown>))
      const pageCodes = gateCodes(to.matched[to.matched.length - 1].meta as Record<string, unknown>)

      setActivePinia(createPinia())
      loginAs(chain)
      expect(await guard(to, fakeRoute('/')), `${String(to.name)} with its whole chain`).toBe(true)

      setActivePinia(createPinia())
      loginAs(pageCodes.filter((c) => !ancestorCodes.includes(c)))
      expect(await guard(to, fakeRoute('/')), `${String(to.name)} without ${ancestorCodes.join(', ')}`).toEqual({ name: 'forbidden' })
    }
  })

})
