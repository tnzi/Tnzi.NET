import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import 'pinia-plugin-persistedstate'

export interface AdminTab {
  id: string
  /**
   * Name of the route the tab was opened from. The `id` is that name only for
   * single-instance pages; a detail tab's id is its path. Absent on tabs
   * persisted before the field existed.
   */
  routeName?: string
  /** The route's `meta.title` (an i18n key), or display text when `titleIsText`. */
  title: string
  /**
   * `title` is display text (a record name set through `useTabTitle`), shown
   * as it is instead of being resolved as an i18n key.
   */
  titleIsText?: boolean
  fullPath: string
  query?: Record<string, unknown>
  params?: Record<string, unknown>
  meta?: {
    keepAlive?: boolean
    fixedIndexInTab?: number
    multiTab?: boolean
    icon?: string
  }
}

interface RouteLike {
  name: string
  fullPath: string
  path: string
  query?: Record<string, unknown>
  params?: Record<string, unknown>
  meta?: {
    title?: string
    keepAlive?: boolean
    fixedIndexInTab?: number
    multiTab?: boolean
    icon?: string
    /** When true the route never becomes a tab (auth / exception / consumer-flagged). */
    hideInTab?: boolean
  }
}

/**
 * Puts a tab's page on screen: the shell binds one that navigates the router to
 * `tab.fullPath`, or to the admin landing page for `null` (no tab is left to
 * show). See `bindNavigation`.
 */
export type TabNavigator = (tab: AdminTab | null) => void

function hasOwnKeys(o?: object | null): boolean {
  return !!o && Object.keys(o).length > 0
}

/**
 * Route names that must NEVER become a tab. `login` (+ its module sub-routes),
 * the exception pages (403/404/500) and the bare `/admin` redirect are chrome-
 * less full-page layouts rendered OUTSIDE the admin shell - a persisted "Login"
 * tab (e.g. carried over from an older build / a session-expiry bounce) would
 * otherwise linger in the bar. `addTab` refuses them and `afterHydrate` strips
 * any that were persisted before this guard existed. Consumers can flag their
 * own non-tab routes with `meta.hideInTab: true`. The public recipient pages
 * (share link, unsubscribe, invitation) belong here for the same reason: they
 * render outside the shell, so a tab for one would lead out of the admin.
 */
const NON_TAB_ROUTE_NAMES = new Set([
  'login',
  'share-link',
  'unsubscribe',
  'accept-invitation',
  'forbidden',
  'not-found',
  'server-error',
  'admin-root',
])

function isNonTabRoute(name: string, meta?: { hideInTab?: boolean } | null): boolean {
  return NON_TAB_ROUTE_NAMES.has(name) || meta?.hideInTab === true
}

/**
 * Decide whether a route should get its OWN tab per instance (detail / deep-link
 * pages) instead of reusing the route-name tab. A route is multi-instance when it
 * carries dynamic params (e.g. `/agents/:id` - customer A and customer B are
 * different records and must each own a tab) OR it explicitly opts in via
 * `meta.multiTab` together with a query string (e.g. a report page split by
 * `?type=`).
 */
export function isMultiInstanceRoute(route: {
  params?: object | null
  query?: object | null
  meta?: Record<string, unknown> | null
}): boolean {
  return hasOwnKeys(route.params) || (route.meta?.multiTab === true && hasOwnKeys(route.query))
}

/**
 * Stable per-instance id/key for a multi-instance route.
 *  - **Param routes** (`/agents/:id`): key by `path` (the resolved pathname,
 *    WITHOUT query) so a detail page that syncs volatile query state - e.g.
 *    `?section=` deep-links - keeps ONE tab / ONE component instance instead of
 *    spawning a new tab and remounting on every section switch.
 *  - **multiTab + query routes** (reports `?type=`): key by `fullPath` since the
 *    query string IS the differentiator between instances.
 */
export function multiInstanceKey(route: { path: string; fullPath: string; params?: object | null }): string {
  return hasOwnKeys(route.params) ? route.path : route.fullPath
}

function routeToTab(route: RouteLike): AdminTab {
  // Multi-instance routes get a per-record/per-query id; single-instance routes
  // reuse the stable route name as the id.
  const id = isMultiInstanceRoute(route) ? multiInstanceKey(route) : route.name
  return {
    id,
    routeName: route.name,
    title: route.meta?.title ?? route.name,
    fullPath: route.fullPath,
    query: route.query,
    params: route.params,
    meta: {
      keepAlive: route.meta?.keepAlive,
      fixedIndexInTab: route.meta?.fixedIndexInTab,
      multiTab: route.meta?.multiTab,
      icon: route.meta?.icon,
    },
  }
}

export const useAdminTabStore = defineStore('admin-tab', () => {
  const tabs = ref<AdminTab[]>([])
  const activeTabId = ref<string>('')
  const homeTab = ref<AdminTab | null>(null)
  // Phase G - pinned (fixed) tab IDs. soybean's `tabStore.fixTab/unfixTab/
  // isTabRetain` powers the right-click context menu's "Pin / Unpin" item
  // and prevents pinned tabs from being closed (close button is hidden,
  // close-others / close-left / close-right skip them).
  const fixedTabIds = ref<string[]>([])
  // Id of the signed-in user the persisted tabs belong to. Empty = not claimed
  // yet (fresh store, or tabs persisted before this field existed).
  const ownerId = ref<string>('')
  // Not state: a function bound by the shell for as long as it is mounted.
  let navigator: TabNavigator | null = null

  const allTabs = computed<AdminTab[]>(() => {
    return homeTab.value ? [homeTab.value, ...tabs.value] : [...tabs.value]
  })

  function findTab(id: string): AdminTab | undefined {
    return tabs.value.find((t) => t.id === id)
  }

  // Phase G - pin/unpin/isTabRetain. `isTabRetain` is true for both the
  // home tab and any pinned tab; close-related ops should skip these.
  function isTabPinned(id: string): boolean {
    return fixedTabIds.value.includes(id)
  }
  function isTabRetain(id: string): boolean {
    if (homeTab.value && homeTab.value.id === id) return true
    return isTabPinned(id)
  }
  function fixTab(id: string): void {
    if (!findTab(id)) return
    if (fixedTabIds.value.includes(id)) return
    fixedTabIds.value = [...fixedTabIds.value, id]
  }
  function unfixTab(id: string): void {
    fixedTabIds.value = fixedTabIds.value.filter((x) => x !== id)
  }

  /**
   * Bind the navigator that puts a tab's page on screen; returns the unbind.
   * The admin shell binds one to the router while it is mounted. With none
   * bound (a bare store, a consumer's own shell that navigates on the tab bar's
   * `tabClick`), showing a tab only moves the highlight.
   */
  function bindNavigation(fn: TabNavigator): () => void {
    navigator = fn
    return () => {
      if (navigator === fn) navigator = null
    }
  }

  /**
   * Make `tab` the one on screen, or the landing page for `null`. Every close
   * that takes away the tab on screen ends here, so the page leaves with its
   * tab instead of staying rendered under a URL no tab points at.
   */
  function showTab(tab: AdminTab | null): void {
    activeTabId.value = tab?.id ?? ''
    navigator?.(tab)
  }

  function addTab(route: RouteLike): void {
    // Auth / exception / redirect routes are chrome-less full pages - never tab them.
    if (isNonTabRoute(route.name, route.meta)) return
    const tab = routeToTab(route)
    const existing = findTab(tab.id)
    if (existing) {
      // Refresh the stored location so the tab points at the LATEST url for this
      // record (e.g. a detail page that moved its `?section=`), keeping clicks +
      // reload-restore accurate. Title is left untouched so a dynamic title set
      // via `useTabTitle` (the record name) isn't clobbered by the static one.
      existing.fullPath = tab.fullPath
      existing.query = tab.query
      existing.params = tab.params
      existing.routeName = tab.routeName
      activeTabId.value = tab.id
      return
    }
    tabs.value.push(tab)
    activeTabId.value = tab.id
  }

  function setHomeTab(tab: AdminTab): void {
    homeTab.value = tab
  }

  /**
   * Drop tabs whose route the current user is no longer allowed to open. Called
   * by the framework right after `loadPermissions` with the route store's
   * `deniedRouteNames`, so a persisted tab from a prior (higher-privilege)
   * session doesn't survive into a lower-privilege sign-in and 403 on click.
   *
   * Matches a tab by the route it was opened from (`routeName`), which is what
   * `deniedRouteNames` holds; a detail tab's `id` is its path, so matching ids
   * alone left every detail tab in place. A tab persisted before `routeName`
   * existed falls back to its `id`, the route name for single-instance pages.
   * Pinned tabs are pruned too (an unauthorized pin is still unauthorized).
   * Re-points `activeTabId` to a surviving tab when the active one was removed.
   */
  function pruneTabs(deniedNames: Set<string>): void {
    if (!deniedNames || deniedNames.size === 0) return
    const removed = new Set(
      tabs.value.filter((t) => deniedNames.has(t.routeName ?? t.id)).map((t) => t.id),
    )
    if (removed.size === 0) return
    tabs.value = tabs.value.filter((t) => !removed.has(t.id))
    fixedTabIds.value = fixedTabIds.value.filter((id) => !removed.has(id))
    if (!tabs.value.find((t) => t.id === activeTabId.value)) {
      activeTabId.value =
        tabs.value[tabs.value.length - 1]?.id ?? (homeTab.value?.id ?? '')
    }
  }

  /**
   * Bind the tabs to the signed-in user. Called by the framework once the
   * user's identity is resolved. When the tabs were saved under a DIFFERENT
   * user they are dropped, pinned ones included: a user switch without a
   * sign-out (accepting an invitation in a browser another account is still
   * signed into) must not show the next person the previous person's tabs.
   * `pruneTabs` does not cover this - it only removes what the new user may
   * not open, and what they may open still came from someone else's session.
   *
   * Unclaimed tabs (empty owner) are adopted rather than dropped: that is the
   * normal state right after the first sign-in on this browser, where the tab
   * for the landing page is added before the identity load finishes.
   */
  function claimForUser(userId: string): void {
    if (!userId) return
    if (ownerId.value && ownerId.value !== userId) {
      tabs.value = []
      fixedTabIds.value = []
      activeTabId.value = homeTab.value?.id ?? ''
    }
    ownerId.value = userId
  }

  function removeTab(id: string): string | null {
    // Phase G: refuse to remove pinned tabs (or the home tab).
    if (isTabRetain(id)) return null
    const idx = tabs.value.findIndex((t) => t.id === id)
    if (idx < 0) return null
    tabs.value.splice(idx, 1)
    // The tab on screen was closed: its neighbour (else home, else the landing
    // page) takes its place.
    if (activeTabId.value === id) {
      showTab(tabs.value[idx] ?? tabs.value[idx - 1] ?? homeTab.value)
      return activeTabId.value
    }
    return null
  }

  function removeLeftTabs(id: string): void {
    const idx = tabs.value.findIndex((t) => t.id === id)
    if (idx <= 0) return
    const target = tabs.value[idx]!
    // Phase G: keep pinned tabs that fall in the to-remove range.
    const removed = tabs.value.slice(0, idx)
    const survivors = removed.filter((t) => isTabPinned(t.id))
    tabs.value = [...survivors, ...tabs.value.slice(idx)]
    // The tab on screen was among them: the tab the menu was opened on takes its place.
    if (removed.some((t) => t.id === activeTabId.value && !isTabPinned(t.id))) showTab(target)
  }

  function removeRightTabs(id: string): void {
    const idx = tabs.value.findIndex((t) => t.id === id)
    if (idx < 0 || idx >= tabs.value.length - 1) return
    const target = tabs.value[idx]!
    const removed = tabs.value.slice(idx + 1)
    const survivors = removed.filter((t) => isTabPinned(t.id))
    tabs.value = [...tabs.value.slice(0, idx + 1), ...survivors]
    if (removed.some((t) => t.id === activeTabId.value && !isTabPinned(t.id))) showTab(target)
  }

  function removeOtherTabs(id: string): void {
    const tab = findTab(id)
    if (!tab) return
    // Phase G: keep pinned tabs alongside the chosen one.
    const pinnedOthers = tabs.value.filter((t) => t.id !== id && isTabPinned(t.id))
    tabs.value = [...pinnedOthers, tab]
    // The chosen tab is the one left on screen.
    if (activeTabId.value !== id) showTab(tab)
  }

  function clearAllTabs(): void {
    // Phase G: pinned tabs are preserved across "close all".
    tabs.value = tabs.value.filter((t) => isTabPinned(t.id))
    const onScreen = activeTabId.value
    const stillOpen = tabs.value.some((t) => t.id === onScreen) || (!!onScreen && homeTab.value?.id === onScreen)
    if (!stillOpen) showTab(homeTab.value ?? tabs.value[0] ?? null)
  }

  function moveTab(fromIndex: number, toIndex: number): void {
    if (fromIndex === toIndex) return
    if (fromIndex < 0 || fromIndex >= tabs.value.length) return
    if (toIndex < 0 || toIndex >= tabs.value.length) return
    const [moved] = tabs.value.splice(fromIndex, 1)
    if (!moved) return
    tabs.value.splice(toIndex, 0, moved)
  }

  function updateTabTitle(id: string, title: string): void {
    const tab = findTab(id)
    if (!tab) return
    tab.title = title
    tab.titleIsText = true
  }

  function setActiveTab(id: string): void {
    activeTabId.value = id
  }

  // A tab click. Navigation goes through the bound navigator, which keeps
  // TAdminTabs router-agnostic and unit-testable.
  function switchRouteByTab(tab: AdminTab): void {
    showTab(tab)
  }

  return {
    tabs,
    activeTabId,
    homeTab,
    fixedTabIds,
    ownerId,
    allTabs,
    addTab,
    setHomeTab,
    claimForUser,
    pruneTabs,
    removeTab,
    removeLeftTabs,
    removeRightTabs,
    removeOtherTabs,
    clearAllTabs,
    moveTab,
    updateTabTitle,
    setActiveTab,
    switchRouteByTab,
    bindNavigation,
    findTab,
    isTabPinned,
    isTabRetain,
    fixTab,
    unfixTab,
  }
}, {
  persist: {
    key: 'tnzi-admin-tabs',
    pick: ['tabs', 'activeTabId', 'fixedTabIds', 'ownerId'],
    // Strip any auth / exception tabs that were persisted before the addTab
    // guard existed (a stale "Login" tab from an older build / a session-expiry
    // bounce). Hydration bypasses `addTab`, so this is the only place to catch
    // them; `id` is the route name for these single-instance routes.
    afterHydrate: (ctx) => {
      const store = ctx.store as unknown as {
        tabs: AdminTab[]
        fixedTabIds: string[]
        activeTabId: string
      }
      const survives = (t: AdminTab) => !NON_TAB_ROUTE_NAMES.has(t.id)
      if (store.tabs.some((t) => !survives(t))) {
        store.tabs = store.tabs.filter(survives)
        store.fixedTabIds = store.fixedTabIds.filter((id) => !NON_TAB_ROUTE_NAMES.has(id))
        if (!store.tabs.find((t) => t.id === store.activeTabId)) {
          store.activeTabId = store.tabs[store.tabs.length - 1]?.id ?? ''
        }
      }
    },
  },
})
