/**
 * The page of `formPieces.browser.test.ts`, on the built `@tnzi/ui-ai/controls`: a
 * `TCarousel` of three slides (a link in each, a `TImage` in the first) above tall
 * content, so the page scrolls; a `TTagInput`, a `TInputNumber` and a
 * `TSwatchPicker` in `TField`s, a `TSlider` in one; and a row of `TImage`s far down the page, loaded
 * through an image cache whose loader sends an Authorization header (the server
 * refuses a request without it). What the controls hold is mirrored into
 * `window.__state` for the test to read. A `TSegmented` with counts and a
 * `TButton` with `iconEnd` sit at the top, for a look at them.
 */
import { createApp, h, reactive } from 'vue'
import {
  createImageCache,
  disableRemoteIcons,
  provideImageCache,
  TCarousel,
  TField,
  TImage,
  TInputNumber,
  TSlider,
  TButton,
  TSegmented,
  TSwatchPicker,
  TTagInput,
} from '../../../dist/controls.js'

disableRemoteIcons()

const state = reactive({ topic: 'tools', index: 0, tags: ['rust'] as string[], count: 5 as number | null, level: 40, levelChanges: [] as number[], colour: 'teal' as string | null, loads: [] as string[] })
;(window as unknown as { __state: typeof state }).__state = state

const cache = createImageCache({
  concurrency: 2,
  load: async (src, signal) => {
    state.loads.push(src)
    const response = await fetch(src, { headers: { Authorization: 'Bearer test-token' }, signal })
    return response.ok ? response.blob() : null
  },
})
;(window as unknown as { __cache: typeof cache }).__cache = cache

const slides = [
  { id: 'a', title: 'First story', image: '/img/1.svg' },
  { id: 'b', title: 'Second story', image: null },
  { id: 'c', title: 'Third story', image: null },
]

const swatches = [
  { value: 'red', label: 'Red', color: '#e5484d' },
  { value: 'teal', label: 'Teal', color: '#12a594' },
  { value: 'gold', label: 'Gold', color: '#ffc53d', checkColor: '#000' },
]

createApp({
  setup() {
    provideImageCache(cache)
  },
  render: () =>
    h('main', { style: 'max-width: 640px; margin: 0 auto; padding: 24px; font-family: sans-serif; display: flex; flex-direction: column; gap: 24px' }, [
      h('div', { style: 'display: flex; gap: 12px; align-items: center' }, [
        h(TSegmented, {
          label: 'Topics',
          modelValue: state.topic,
          'onUpdate:modelValue': (v: string) => (state.topic = v),
          options: [
            { value: 'tools', label: 'AI coding tools', count: 5, countLabel: '5 articles' },
            { value: 'chips', label: 'Chips', count: 12 },
            { value: 'policy', label: 'Policy', count: 0, badge: 2, badgeLabel: '2 new' },
          ],
        }),
        h(TButton, { icon: 'lucide:clock', iconEnd: 'lucide:chevron-down', class: 'when' }, () => 'Today 13:45'),
      ]),
      h(
        TCarousel,
        {
          items: slides,
          label: 'Top stories',
          itemKey: (s: (typeof slides)[number]) => s.id,
          index: state.index,
          'onUpdate:index': (v: number) => (state.index = v),
        },
        {
          slide: ({ item }: { item: (typeof slides)[number] }) =>
            h('div', { class: 'slide', style: 'position: relative; height: 220px; display: flex; flex-direction: column; justify-content: end; background: #ddd; padding: 16px' }, [
              item.image ? h(TImage, { src: item.image, alt: item.title, fit: 'cover', position: '50% 20%', lazy: false, style: 'position:absolute; inset:0' }) : null,
              h('a', { href: `#${item.id}`, class: 'slide-link', style: 'position: relative' }, item.title),
            ]),
        },
      ),
      h(TField, { label: 'Keywords', tip: 'Words the news must mention.' }, {
        default: ({ id }: { id: string }) =>
          h(TTagInput, { id, class: 'tags', modelValue: state.tags, max: 4, maxLength: 20, 'onUpdate:modelValue': (v: string[]) => (state.tags = v) }),
      }),
      h(TField, { label: 'Articles per topic' }, {
        default: ({ id }: { id: string }) =>
          h(TInputNumber, { id, class: 'count', modelValue: state.count, min: 1, max: 10, unit: 'articles', 'onUpdate:modelValue': (v: number | null) => (state.count = v) }),
      }),
      h(TSwatchPicker, { label: 'Topic colour', options: swatches, modelValue: state.colour, 'onUpdate:modelValue': (v: string | null) => (state.colour = v) }),
      h(TField, { label: 'Level' }, {
        default: () =>
          h(TSlider, {
            class: 'level',
            modelValue: state.level,
            min: 0,
            max: 100,
            step: 5,
            showValue: true,
            formatValue: (v: number) => `${v}%`,
            'onUpdate:modelValue': (v: number) => (state.level = v),
            onChange: (v: number) => state.levelChanges.push(v),
          }),
      }),
      h('div', { style: 'height: 2400px; background: linear-gradient(#fff, #eee)' }, 'Tall content'),
      h('div', { class: 'far', style: 'display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px' },
        [2, 3, 4, 5].map((n) => h(TImage, { src: `/img/${n}.svg`, alt: `Logo ${n}`, ratio: 1 }))),
      h(TImage, { src: '/img/denied.svg', alt: 'Denied', ratio: 1, lazy: false, class: 'denied' }),
    ]),
}).mount('#app')
