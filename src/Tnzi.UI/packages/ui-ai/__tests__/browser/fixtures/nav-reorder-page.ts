/**
 * The page of `navReorder.browser.test.ts`: a `TSidebarNav` of the built
 * `@tnzi/ui-ai/components` in a 300px-high scrolling sidebar, with a run of
 * ten entries under a fixed "New chat" and a folded "More" group, both
 * reorderable. The page applies each move with `applyNavMove` and keeps them
 * in `window.moves`; `window.selected` collects the visits. `?dark` puts the
 * page in the dark palette.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TSidebarNav } from '../../../dist/components.js'
import { applyNavMove } from '../../../dist/headless.js'

disableRemoteIcons()
if (location.search.includes('dark')) document.documentElement.classList.add('dark')

type Groups = Parameters<typeof applyNavMove>[0]
const w = window as unknown as { moves: unknown[]; selected: string[] }
w.moves = []
w.selected = []

const names = ['Projects', 'Files', 'Agents', 'Skills', 'Schedules', 'Knowledge', 'Artifacts', 'Usage', 'Team', 'Billing']
const groups = ref([
  {
    id: 'top',
    reorderable: true,
    items: [
      { id: 'new', label: 'New chat', icon: 'lucide:plus', fixed: true },
      ...names.map((label) => ({ id: label.toLowerCase(), label, icon: 'lucide:folder' })),
    ],
  },
  {
    id: 'more',
    label: 'More',
    collapsible: true,
    defaultCollapsed: true,
    reorderable: true,
    items: [{ id: 'help', label: 'Help', icon: 'lucide:life-buoy' }, { id: 'docs', label: 'Docs', icon: 'lucide:book' }],
  },
] as Groups)

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; background: var(--tnzi-ai-bg); min-height: 100vh; box-sizing: border-box' }, [
        h(
          'aside',
          {
            class: 'sidebar',
            style: 'width: 260px; height: 300px; overflow-y: auto; background: var(--tnzi-ai-sidebar-bg); color: var(--tnzi-ai-text); padding: 8px 0; box-sizing: border-box',
          },
          [
            h(TSidebarNav, {
              groups: groups.value,
              onReorder: (move: unknown) => {
                w.moves.push(move)
                groups.value = applyNavMove(groups.value, move as never) as Groups
              },
              onSelect: (item: { id: string }) => w.selected.push(item.id),
            }),
          ],
        ),
      ]),
  }),
).mount('#app')
