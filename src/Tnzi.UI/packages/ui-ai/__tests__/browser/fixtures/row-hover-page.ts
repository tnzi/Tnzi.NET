/**
 * The page of `rowHover.browser.test.ts`: rows of the built
 * `@tnzi/ui-ai/components` whose actions show on hover and whose title slides
 * to its end under the pointer, in a 260px sidebar so the titles are cut off:
 * a `TThreadList` (with a "last active" tooltip and a menu per row), a
 * `TSidebarNav` with an action on an entry, a `TListItem` with actions, and a
 * host row of the page's own whose title has `v-title-reveal` and an ellipsis
 * from the host's scoped style (written as Vue compiles it, `[data-v-...]`,
 * and loaded after the package stylesheet, as an app's own styles are).
 */
import { createApp, defineComponent, h, withDirectives } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TListItem, TSidebarNav, TThreadList } from '../../../dist/components.js'
import { vTitleReveal } from '../../../dist/headless.js'

disableRemoteIcons()

const hostStyle = document.createElement('style')
hostStyle.textContent = `.host-row__title[data-v-host] { display: block; overflow: hidden; white-space: nowrap; text-overflow: ellipsis; font: 14px/20px sans-serif; color: #000 }`
document.head.appendChild(hostStyle)

const hourAgo = new Date(Date.now() - 60 * 60 * 1000).toISOString()
const threads = [
  { id: 'long', title: 'A conversation whose title is far too long to fit in the sidebar row', updatedAt: hourAgo },
  { id: 'short', title: 'Short', updatedAt: hourAgo },
]
const groups = [
  {
    id: 'top',
    items: [
      {
        id: 'projects',
        label: 'Projects with a name far too long for this narrow sidebar',
        icon: 'lucide:folder',
        action: { id: 'add', icon: 'lucide:plus', label: 'New project' },
      },
    ],
  },
]

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; background: var(--tnzi-ai-bg); min-height: 100vh; box-sizing: border-box; display: flex; gap: 48px' }, [
        h('aside', { class: 'sidebar', style: 'width: 260px; background: var(--tnzi-ai-sidebar-bg); color: var(--tnzi-ai-text); padding: 8px 0' }, [
          h(TThreadList, { threads, label: 'Recents', enableRename: true, collapsible: false }),
          h(TSidebarNav, { groups }),
        ]),
        h('div', { class: 'list', role: 'list', style: 'width: 320px' }, [
          h(TListItem, { title: 'A row', clickable: true }, {
            actions: () => h('button', { type: 'button', class: 'list-action' }, 'Edit'),
          }),
        ]),
        h('div', { class: 'host-row', 'data-title-reveal-host': '', 'data-v-host': '', style: 'width: 200px; padding: 6px; background: #fff' }, [
          withDirectives(
            h('span', { class: 'host-row__title', 'data-v-host': '' }, 'Deploy the staging build and check the payment webhooks again'),
            [[vTitleReveal, false]],
          ),
        ]),
        h('button', { type: 'button', class: 'elsewhere' }, 'Elsewhere'),
      ]),
  }),
).mount('#app')
