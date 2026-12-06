/**
 * The page of `model-picker.browser.test.ts`: the built shell with one page holding an inset
 * `TMobileList` whose rows are a plain row with an icon and, last, a `TMobileModelPicker` row with
 * an icon in its `#media` slot. The chosen model and effort are in `window.picker.value()`.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import {
  createTnziMobile,
  TMobileApp,
  TMobileList,
  TMobileListItem,
  TMobileModelPicker,
  TMobilePage,
  TMobileView,
  type MobileRoute,
} from '../../../dist/index.js'

const model = ref<string | null>('opus')
const effort = ref<string | null>(null)
const models = [
  { id: 'opus', displayName: 'Opus 5.5', efforts: ['low', 'medium', 'high'], defaultEffort: 'medium' },
  { id: 'haiku', displayName: 'Haiku 5.5' },
]

const icon = (name: string) => h('span', { class: `icon icon-${name}`, style: 'display:block;width:29px;height:29px;border-radius:7px;background:#888' })

const HomePage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Settings' }, () => [
      h(TMobileList, { inset: true, class: 'settings' }, () => [
        h(TMobileListItem, { title: 'Theme', after: 'Auto', link: true, class: 'theme-row' }, { media: () => icon('theme') }),
        h(
          TMobileModelPicker,
          {
            models,
            modelValue: model.value,
            effort: effort.value,
            effortDefault: true,
            'onUpdate:modelValue': (v: string | null) => (model.value = v),
            'onUpdate:effort': (v: string | null) => (effort.value = v),
          },
          { media: () => icon('model') },
        ),
      ]),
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

;(window as unknown as { picker: unknown }).picker = { value: () => ({ model: model.value, effort: effort.value }) }
