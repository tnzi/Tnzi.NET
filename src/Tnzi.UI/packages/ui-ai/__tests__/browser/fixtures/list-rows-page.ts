/**
 * The page of `listRows.browser.test.ts`: `TList` of the built
 * `@tnzi/ui-ai/components` with small rows, two lines (a title and a
 * description) and one line, and default-size rows to compare with. `?dark`
 * puts the page in the dark palette.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TList, TListItem } from '../../../dist/components.js'

disableRemoteIcons()
if (location.search.includes('dark')) document.documentElement.classList.add('dark')

const rows = (size: 'sm' | 'md', described: boolean, prefix: string) =>
  ['Language', 'Theme', 'Notifications'].map((title, i) =>
    h(TListItem, {
      title: `${prefix}${title}`,
      description: described ? `What ${title.toLowerCase()} the app uses` : undefined,
      clickable: true,
      selected: i === 1,
      'data-row': `${prefix}${i}`,
    }),
  )

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; display: grid; gap: 24px; max-width: 480px; background: var(--tnzi-ai-bg)' }, [
        h(TList, { size: 'sm', class: 'two-line' }, () => rows('sm', true, 'a')),
        h(TList, { size: 'sm', class: 'one-line' }, () => rows('sm', false, 'b')),
        h(TList, { class: 'default-two-line' }, () => rows('md', true, 'c')),
      ]),
  }),
).mount('#app')
