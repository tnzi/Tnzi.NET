/**
 * The page of `history.browser.test.ts`: the built shell kept in step with a real vue-router on
 * the browser's own history (`createWebHistory`). `/news` is a root page that writes its view
 * into its query (`useMobilePageQuery`); `/news/:id` is pushed over it; `/library/drive/:path(.*)`
 * names its parent folder, so opening the app deep in it builds the folders under it.
 *
 * `/news/:id/comments` is pushed over a story, so a story is a page with a page over it and one
 * under it. Each page counts its mounts (`mounts()`): a page the view reloads counts twice.
 *
 * `window.shell` drives it the way a person does: a tap on a row (the view navigates), the back
 * link, the page's query.
 */
import { createApp, defineComponent, h, onMounted } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import {
  createTnziMobile,
  TMobileApp,
  TMobileList,
  TMobileListItem,
  TMobilePage,
  TMobileView,
  useMobilePageQuery,
  useMobileRoute,
  useMobileShell,
  type MobileRoute,
} from '../../../dist/index.js'

const api: Record<string, unknown> = {}
const mounts: Record<string, number> = {}
const counted = (name: string) => onMounted(() => { mounts[name] = (mounts[name] ?? 0) + 1 })
/** Enough rows to scroll. */
const rows = (prefix: string) => Array.from({ length: 40 }, (_, i) => h('p', { class: 'filler' }, `${prefix} row ${i}`))

const NewsPage = defineComponent({
  setup() {
    const { query, setQuery } = useMobilePageQuery()
    api.setQuery = (value: string) => setQuery({ view: value })
    counted('news')
    return () =>
      h(TMobilePage, { title: 'News' }, () => [
        h('div', { class: 'news-view' }, `view=${query.value.view ?? ''}`),
        h(TMobileList, null, () => [h(TMobileListItem, { class: 'open-story', title: 'Story 1', link: '/news/1' })]),
      ])
  },
})

const StoryPage = defineComponent({
  setup() {
    const route = useMobileRoute()
    counted('story')
    return () => h(TMobilePage, { title: `Story ${route?.params.id ?? ''}` }, () => [
      h('div', { class: 'story' }, `story ${route?.params.id ?? ''}`),
      h(TMobileList, null, () => [h(TMobileListItem, { class: 'open-comments', title: 'Comments', link: `/news/${route?.params.id ?? ''}/comments` })]),
      ...rows('story'),
    ])
  },
})

const CommentsPage = defineComponent({
  setup() {
    const route = useMobileRoute()
    counted('comments')
    return () => h(TMobilePage, { title: 'Comments' }, () => [h('div', { class: 'comments' }, `comments ${route?.params.id ?? ''}`), ...rows('comments')])
  },
})

const FolderPage = defineComponent({
  setup() {
    const route = useMobileRoute()
    return () => h(TMobilePage, { title: 'Folder' }, () => h('div', { class: 'folder' }, `folder ${route?.params.path ?? ''}`))
  },
})

const LibraryPage = defineComponent({ setup: () => () => h(TMobilePage, { title: 'Library' }, () => h('div', { class: 'library' }, 'library')) })

/** `/library/drive/a/b` -> `/library/drive/a` -> `/library`. */
function folderParent(info: { params: Record<string, string> }): string {
  const parts = (info.params.path ?? '').split('/').filter(Boolean)
  return parts.length > 1 ? `/library/drive/${parts.slice(0, -1).join('/')}` : '/library'
}

const routes: MobileRoute[] = [
  { path: '/news', component: NewsPage, root: true },
  { path: '/news/:id', component: StoryPage, parent: '/news' },
  { path: '/news/:id/comments', component: CommentsPage, parent: (info: { params: Record<string, string> }) => `/news/${info.params.id ?? ''}` },
  { path: '/library', component: LibraryPage, root: true },
  { path: '/library/drive/:path(.*)', component: FolderPage, parent: folderParent },
]

const Blank = { render: () => null }
const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', redirect: '/news' },
    { path: '/news', component: Blank },
    { path: '/news/:id', component: Blank },
    { path: '/news/:id/comments', component: Blank },
    { path: '/library', component: Blank },
    { path: '/library/drive/:path(.*)', component: Blank },
  ],
})

/** What the shell asked of vue-router, in order (to read when a test fails). */
const calls: string[] = []
for (const method of ['push', 'replace', 'back'] as const) {
  const own = router[method].bind(router) as (...args: unknown[]) => unknown
  ;(router as unknown as Record<string, unknown>)[method] = (...args: unknown[]) => {
    calls.push(`${method} ${args.map(String).join(' ')}`.trim())
    return own(...args)
  }
}

const Probe = defineComponent({
  setup() {
    const shell = useMobileShell()
    api.back = () => shell?.back()
    return () => null
  },
})

createApp(
  defineComponent({
    setup: () => () => h(TMobileApp, { active: true, theme: 'ios' }, () => [h(TMobileView, { routes, home: '/news' }), h(Probe)]),
  }),
)
  .use(router)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false, router }))
  .mount('#app')

Object.assign(api, {
  routerPath: () => router.currentRoute.value.fullPath,
  location: () => `${location.pathname}${location.search}`,
  length: () => history.length,
  calls: () => [...calls],
  mounts: () => ({ ...mounts }),
})
;(window as unknown as { shell: unknown }).shell = api
