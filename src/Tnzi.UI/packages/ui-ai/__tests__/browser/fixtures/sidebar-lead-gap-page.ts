/**
 * The page of `sidebarLeadGap.browser.test.ts`: the built `TChatApp` with a
 * pinned nav and a dozen recent conversations, its content area drawn one of
 * three ways, chosen by `?case=`:
 * - `own`: the shell's own conversation list (`TThreadList`);
 * - `slot`: a page's `#sidebar-content`, a `<section>` holding two
 *   `TSidebarSection`s ("Sessions", searchable, then "Tasks");
 * - `groups`: a titled nav group (`navGroups`) above the shell's own list.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp, TSidebarSection } from '../../../dist/chat.js'

disableRemoteIcons()

const which = new URLSearchParams(location.search).get('case') ?? 'own'
const mainNav = ['Projects', 'Files', 'Agents'].map((label) => ({ id: label.toLowerCase(), label, icon: 'lucide:folder' }))
const now = new Date().toISOString()
const threads = Array.from({ length: 12 }, (_, i) => ({ id: `t${i}`, title: `Conversation ${i + 1}`, updatedAt: now }))
const navGroups =
  which === 'groups'
    ? [{ id: 'workspaces', label: 'Workspaces', items: [{ id: 'w1', label: 'Workspace one', icon: 'lucide:box' }] }]
    : []

const row = (text: string) => h('div', { style: 'height: 32px; padding: 0 9px; line-height: 32px' }, text)
const slots =
  which === 'slot'
    ? {
        'sidebar-content': () =>
          h('section', { 'data-case-wrapper': '' }, [
            h(TSidebarSection, { label: 'Sessions', searchable: true, 'data-section': 'sessions' }, () => [row('Session 1'), row('Session 2')]),
            h(TSidebarSection, { label: 'Tasks', 'data-section': 'tasks' }, () => [row('Task 1')]),
          ]),
      }
    : {}

createApp(
  defineComponent({
    setup: () => () =>
      h(
        TChatApp,
        {
          sidebarStorageKey: null,
          asideStorageKey: null,
          autoApplyTheme: false,
          mainNav,
          navGroups,
          threads,
          activeThreadId: 't0',
        },
        slots,
      ),
  }),
).mount('#app')
