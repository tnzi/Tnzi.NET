/**
 * The page of `segmented.browser.test.ts`: the built shell (iOS theme) with three
 * `TMobileSegmented` rows: options with icons, the same options without, and options
 * with icons and long labels in a narrow box. The icons are registered here
 * (`addIcon`), so nothing is fetched. `?dark` puts the shell in the dark palette.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { addIcon } from '@iconify/vue'
import { createTnziMobile, TMobileApp, TMobilePage, TMobileSegmented, TMobileView, type MobileRoute } from '../../../dist/index.js'

const square = '<rect x="4" y="4" width="16" height="16" rx="3" fill="none" stroke="currentColor" stroke-width="2"/>'
const circle = '<circle cx="12" cy="12" r="8" fill="none" stroke="currentColor" stroke-width="2"/>'
addIcon('test:list', { body: square, width: 24, height: 24 })
addIcon('test:board', { body: circle, width: 24, height: 24 })
addIcon('test:time', { body: circle, width: 24, height: 24 })

if (location.search.includes('dark')) document.documentElement.classList.add('dark')

const view = ref<string | number | null>('list')
const plain = ref<string | number | null>('list')
const long = ref<string | number | null>('a')

const HomePage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Segmented' }, () =>
      h('div', { style: 'padding: 16px; display: grid; gap: 20px' }, [
        h(TMobileSegmented, {
          class: 'with-icons',
          label: 'View',
          options: [
            { label: 'List', value: 'list', icon: 'test:list' },
            { label: 'Board', value: 'board', icon: 'test:board', dot: true },
            { label: 'Timeline', value: 'time', icon: 'test:time' },
          ],
          modelValue: view.value,
          'onUpdate:modelValue': (v: typeof view.value) => (view.value = v),
        }),
        h(TMobileSegmented, {
          class: 'without-icons',
          label: 'View',
          options: [
            { label: 'List', value: 'list' },
            { label: 'Board', value: 'board', dot: true },
            { label: 'Timeline', value: 'time' },
          ],
          modelValue: plain.value,
          'onUpdate:modelValue': (v: typeof plain.value) => (plain.value = v),
        }),
        h('div', { style: 'width: 220px' }, [
          h(TMobileSegmented, {
            class: 'long-labels',
            label: 'Range',
            options: [
              { label: 'Everything this week', value: 'a', icon: 'test:list' },
              { label: 'Only what is overdue', value: 'b', icon: 'test:time' },
            ],
            modelValue: long.value,
            'onUpdate:modelValue': (v: typeof long.value) => (long.value = v),
          }),
        ]),
      ]),
    ),
})

const routes: MobileRoute[] = [{ path: '/', component: HomePage, root: true }]

createApp(
  defineComponent({
    setup: () => () => h(TMobileApp, { active: true, theme: 'ios' }, () => [h(TMobileView, { routes, router: false, url: '/' })]),
  }),
)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
  .mount('#app')
