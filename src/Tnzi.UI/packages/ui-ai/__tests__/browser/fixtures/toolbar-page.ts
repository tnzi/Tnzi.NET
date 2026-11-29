/**
 * The page of `contentToolbar.browser.test.ts`: a detail page of the built
 * `TContentPage` with a back button, a left side, and a right side of text
 * buttons too wide for a phone. `window.toolbar.set(n)` keeps the first `n`
 * right-side buttons, so the test sees the row with and without room.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TButton, TContentPage } from '../../../dist/components.js'

disableRemoteIcons()

const LABELS = ['Download original', 'Open in new tab', 'Share with team']
const count = ref(LABELS.length)

createApp(
  defineComponent({
    setup: () => () =>
      h(
        TContentPage,
        { backLabel: 'Library', narrowBreakpoint: 768 },
        {
          start: () => h('span', { class: 'fixture-start' }, 'Quarterly report.pdf'),
          end: () =>
            LABELS.slice(0, count.value).map((label) => h(TButton, { variant: 'ghost', class: 'fixture-end' }, () => label)),
          default: () => h('div', { class: 'fixture-body', style: 'height: 1200px' }, 'Body'),
        },
      ),
  }),
).mount('#app')

;(window as unknown as { toolbar: unknown }).toolbar = {
  set: (n: number) => (count.value = n),
}
