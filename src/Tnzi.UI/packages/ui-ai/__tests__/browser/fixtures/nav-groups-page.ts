/**
 * The page of `navGroups.browser.test.ts`: a `TSidebarNav` of the built
 * `@tnzi/ui-ai/components` laid out as TChatApp lays out its pinned nav: a top
 * run under a fixed "New chat", two groups of the person's own (open, sortable,
 * editable), a third one with no entries (not drawn), a folded "More" and the
 * hidden entries (never drawn: the menus' "Hidden" submenu lists them). The page applies each move (`applyNavMove`,
 * `applyNavGroupMove`) and records what the nav emits on `window.events`.
 * `?dark` puts the page in the dark palette.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TSidebarNav } from '../../../dist/components.js'
import { applyNavGroupMove, applyNavMove } from '../../../dist/headless.js'

disableRemoteIcons()
if (location.search.includes('dark')) document.documentElement.classList.add('dark')

type Groups = Parameters<typeof applyNavMove>[0]
const w = window as unknown as { events: unknown[] }
w.events = []

const entry = (label: string, icon = 'lucide:folder') => ({ id: label.toLowerCase(), label, icon })
const custom = { inline: true, collapsible: true, reorderable: true, sortable: true, editable: true }
const groups = ref([
  { id: 'top', reorderable: true, menuLabel: 'Top', items: [{ id: 'new', label: 'New chat', icon: 'lucide:plus', fixed: true }, entry('Projects'), entry('Files'), entry('Agents')] },
  { id: 'work', label: 'Work', icon: 'lucide:briefcase', ...custom, items: [entry('Skills'), entry('Schedules')] },
  { id: 'home', label: 'Home', icon: 'lucide:house', ...custom, items: [entry('Knowledge')] },
  { id: 'later', label: 'Later', icon: 'lucide:clock', ...custom, hideWhenEmpty: true, items: [] },
  { id: 'more', label: 'More', icon: 'lucide:ellipsis', inline: true, collapsible: true, defaultCollapsed: true, reorderable: true, items: [entry('Usage')] },
  { id: 'hidden', label: 'Hidden', reorderable: true, hiddenEntries: true, showTo: 'more', items: [entry('Billing'), entry('Archive')] },
] as Groups)

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; background: var(--tnzi-ai-bg); min-height: 100vh; box-sizing: border-box' }, [
        h(
          'aside',
          {
            class: 'sidebar',
            style: 'width: 260px; height: 560px; overflow-y: auto; background: var(--tnzi-ai-sidebar-bg); color: var(--tnzi-ai-text); padding: 8px 0; box-sizing: border-box',
          },
          [
            h(TSidebarNav, {
              groups: groups.value,
              canCreateGroup: true,
              onReorder: (move: unknown) => {
                w.events.push(['reorder', move])
                groups.value = applyNavMove(groups.value, move as never) as Groups
              },
              onGroupReorder: (move: unknown) => {
                w.events.push(['group-reorder', move])
                groups.value = applyNavGroupMove(groups.value, move as never) as Groups
              },
              onGroupCreate: () => w.events.push(['group-create']),
              onGroupEdit: (id: string) => w.events.push(['group-edit', id]),
              onGroupDelete: (id: string) => w.events.push(['group-delete', id]),
            }),
          ],
        ),
      ]),
  }),
).mount('#app')
