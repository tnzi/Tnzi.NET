/**
 * The page of `asideCloseScroll.browser.test.ts`: the built `TChatApp` with a long conversation and its side panel
 * open on a tab of plain content.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'

disableRemoteIcons()

const now = new Date().toISOString()
const messages = Array.from({ length: 40 }, (_, i) => ({
  id: `m${i}`,
  role: i % 2 ? 'assistant' : 'user',
  content: i % 2 ? 'An answer that runs long enough to wrap over a few lines at most widths. '.repeat(8) : `Question ${i / 2 + 1}`,
  createdAt: now,
}))

createApp(
  defineComponent({
    setup: () => () =>
      h(
        TChatApp,
        {
          sidebarStorageKey: null,
          asideStorageKey: null,
          autoApplyTheme: false,
          asideDefaultOpen: true,
          asideDefaultTab: 'notes',
          messages,
          threads: [{ id: 't1', title: 'A conversation', updatedAt: now }],
          activeThreadId: 't1',
        },
        {
          aside: () => h('div', { class: 'fixture-aside', style: 'padding:16px' }, 'Notes'),
        },
      ),
  }),
).mount('#app')
