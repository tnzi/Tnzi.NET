/**
 * The page of `sheetTouch.browser.test.ts`: the built shell with one root page and three sheets
 * whose bodies are much taller than the sheet, each with swipe-to-close:
 *
 * - `header`: 92% high, push, handle and a `#header` (a list of mailboxes);
 * - `plain`: 70% high, handle, no header;
 * - `stops`: breakpoints at half and at 92% of the screen, handle and a `#header`.
 *
 * The test opens one through `window.sheets.open(name)` and reads which are open from
 * `window.sheets.opened()`.
 */
import { createApp, defineComponent, h, reactive } from 'vue'
import { createTnziMobile, TMobileApp, TMobilePage, TMobileSheet, TMobileView, type MobileRoute } from '../../../dist/index.js'

type SheetName = 'header' | 'plain' | 'stops'
const opened = reactive<Record<SheetName, boolean>>({ header: false, plain: false, stops: false })

function rows(prefix: string) {
  return Array.from({ length: 60 }, (_, i) =>
    h('div', { class: 'row', style: 'height:44px;line-height:44px;padding:0 16px;border-bottom:1px solid #ddd' }, `${prefix} ${i + 1}`),
  )
}

function sheet(name: SheetName, props: Record<string, unknown>, withHeader: boolean) {
  return h(
    TMobileSheet,
    {
      class: `sheet-${name}`,
      ...props,
      opened: opened[name],
      'onUpdate:opened': (value: boolean) => (opened[name] = value),
    },
    {
      default: () => rows(`${name} row`),
      ...(withHeader ? { header: () => h('div', { class: 'sheet-title', style: 'height:48px;line-height:48px;padding:0 16px;font-weight:600' }, `${name} sheet`) } : {}),
    },
  )
}

const HomePage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Home' }, () => [
      h('div', { style: 'padding:16px' }, 'Home page'),
      sheet('header', { height: '92%', push: true }, true),
      sheet('plain', { height: '70%' }, false),
      sheet('stops', { breakpoints: [0.5, 0.92] }, true),
    ]),
})

const routes: MobileRoute[] = [{ path: '/', component: HomePage, root: true }]

createApp(
  defineComponent({
    setup: () => () => h(TMobileApp, { active: true, theme: 'ios' }, () => [h(TMobileView, { routes, router: false, url: '/' })]),
  }),
)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
  .mount('#app')

;(window as unknown as { sheets: unknown }).sheets = {
  open: (name: SheetName) => (opened[name] = true),
  opened: () => ({ ...opened }),
}
