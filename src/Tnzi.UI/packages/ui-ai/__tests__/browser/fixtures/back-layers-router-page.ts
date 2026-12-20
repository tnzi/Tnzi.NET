/**
 * The page of `backLayersRouter.browser.test.ts`: the back layers started before a real vue-router
 * on the browser's own history (`createWebHistory`), in the order `defineChatApp` uses (the
 * `popstate` gate claimed first). Three pages, `/a` `/b` `/c`; `window.api` pushes, opens and
 * closes a layer, makes a guard refuse one address, and reads what vue-router's history listener
 * was told on each `popstate`.
 */
import { createApp, defineComponent, h } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import { claimPopState } from '../../../src/headless/popstate-gate'
import { createBackLayer, installBackLayers } from '../../../src/headless/back-layers'

claimPopState()
installBackLayers()
const layer = createBackLayer(() => layer.close())

const Page = defineComponent({ setup: () => () => h('div', { class: 'page' }, location.pathname) })
const router = createRouter({
  history: createWebHistory(),
  routes: ['/a', '/b', '/c'].map((path) => ({ path, component: Page })),
})

let refused: string | null = null
router.beforeEach((to) => (refused !== null && to.path === refused ? false : true))

const pops: Array<{ to: string; from: string; direction: string; delta: number | null }> = []
router.options.history.listen((to, from, info) => {
  pops.push({ to, from, direction: String(info.direction), delta: typeof info.delta === 'number' ? info.delta : null })
})

createApp(defineComponent({ setup: () => () => null })).use(router).mount('#app')

;(window as unknown as { api: unknown }).api = {
  push: (path: string) => router.push(path),
  refuse: (path: string | null) => { refused = path },
  openLayer: () => layer.open(),
  closeLayer: () => layer.close(),
  pops: () => [...pops],
  path: () => router.currentRoute.value.fullPath,
  ready: () => router.isReady().then(() => true),
}
