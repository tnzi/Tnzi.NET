/**
 * The page of `chips.browser.test.ts`: the built shell with one page whose top holds a
 * `TMobileChips` row wider than the phone, above 60 rows, so both the row (sideways) and the
 * page (down) can scroll. The chosen topic is in `window.chips.value()`.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { createTnziMobile, TMobileApp, TMobileChips, TMobilePage, TMobileView, type MobileRoute } from '../../../dist/index.js'

const chosen = ref<string | number | null | ReadonlyArray<string | number>>('all')
const topics = ['All', 'AI coding tools', 'Chips', 'Robotics', 'Policy', 'Space', 'Energy', 'Biotech', 'Security', 'Markets']

const HomePage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'News' }, () => [
      h(TMobileChips, {
        class: 'topics',
        label: 'Topics',
        options: topics.map((label, i) => ({ label, value: i === 0 ? 'all' : label.toLowerCase(), count: i === 0 ? undefined : i * 3 })),
        modelValue: chosen.value,
        'onUpdate:modelValue': (v: typeof chosen.value) => (chosen.value = v),
      }),
      ...Array.from({ length: 60 }, (_, i) =>
        h('div', { class: 'row', style: 'height:44px;line-height:44px;padding:0 16px;border-bottom:1px solid #ddd' }, `Story ${i + 1}`),
      ),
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

;(window as unknown as { chips: unknown }).chips = { value: () => chosen.value }
