/**
 * The page of `keyboard.browser.test.ts`: the built shell (iOS theme) with one root page
 * holding a textarea, so the test can focus it and resize the window around it.
 */
import { createApp, defineComponent, h } from 'vue'
import { createTnziMobile, TMobileApp, TMobilePage, TMobileView, type MobileRoute } from '../../../dist/index.js'

const HomePage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Keyboard' }, () => h('div', { style: 'padding: 16px' }, [h('textarea', { class: 'field', rows: 2 })])),
})

const routes: MobileRoute[] = [{ path: '/', component: HomePage, root: true }]

createApp(
  defineComponent({
    setup: () => () => h(TMobileApp, { active: true, theme: 'ios' }, () => [h(TMobileView, { routes, router: false, url: '/' })]),
  }),
)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
  .mount('#app')
