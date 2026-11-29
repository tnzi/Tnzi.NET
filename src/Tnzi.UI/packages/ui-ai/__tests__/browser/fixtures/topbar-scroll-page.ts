/**
 * The page of `topbarScroll.browser.test.ts`: the built `TChatApp` with a long conversation and
 * four pages of its own, switched through `window.shell.show(view)`:
 * - `projects`: a main `TContentPage` with a toolbar row, a long list and a selection bar;
 * - `canvas`: a long page that is not a content page (a custom app drawing edge to edge);
 * - `pane`: a dialog content page (`variant="dialog"`) shown in the view area;
 * - `chat`: the conversation.
 * The top bar carries one action of the page's own (`#topbar-actions`).
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'
import { TButton, TContentPage, TIconButton, TSelectionBar } from '../../../dist/components.js'

disableRemoteIcons()

const params = new URLSearchParams(location.search)
if (params.get('theme') === 'dark') document.documentElement.classList.add('dark')

const rows = (count: number, cls: string) =>
  Array.from({ length: count }, (_, i) =>
    h('div', { class: cls, style: 'height:56px;display:flex;align-items:center;border-bottom:1px solid var(--tnzi-ai-neutral-border)' }, `Project ${i + 1}`),
  )

const selected = ref(0)
const ProjectsPage = defineComponent({
  setup: () => () =>
    h(
      TContentPage,
      { width: 'default' },
      {
        start: () => h('span', { class: 'fixture-start' }, 'All projects'),
        end: () => [
          h(TIconButton, { icon: 'lucide:search', label: 'Search' }),
          h(TButton, { variant: 'primary', class: 'fixture-primary', onClick: () => (selected.value = selected.value ? 0 : 2) }, () => 'New project'),
        ],
        default: () => rows(40, 'fixture-row'),
        selection: () => h(TSelectionBar, { count: selected.value, onClear: () => (selected.value = 0) }, () => h(TButton, { variant: 'secondary' }, () => 'Delete')),
      },
    ),
})
const CanvasPage = defineComponent({
  setup: () => () => h('div', { class: 'fixture-canvas', style: 'height:3000px;background:linear-gradient(var(--tnzi-ai-bg), var(--tnzi-ai-hover))' }, 'An app drawing edge to edge'),
})
const PanePage = defineComponent({
  setup: () => () =>
    h(
      TContentPage,
      { variant: 'dialog' },
      { end: () => h(TButton, { variant: 'secondary' }, () => 'Reset'), default: () => rows(40, 'fixture-pane-row') },
    ),
})

const now = new Date().toISOString()
const messages = Array.from({ length: 24 }, (_, i) => ({
  id: `m${i}`,
  role: i % 2 ? 'assistant' : 'user',
  content: i % 2 ? 'An answer that runs long enough to need a few lines. '.repeat(6) : `Question ${i / 2 + 1}`,
  createdAt: now,
}))

const view = ref(params.get('view') ?? 'projects')
createApp(
  defineComponent({
    setup: () => () =>
      h(
        TChatApp,
        {
          sidebarStorageKey: null,
          autoApplyTheme: false,
          view: view.value,
          'onUpdate:view': (next: string) => (view.value = next),
          mainNav: [
            { id: 'projects', label: 'Projects', icon: 'lucide:folder' },
            { id: 'canvas', label: 'Canvas', icon: 'lucide:layout' },
            { id: 'pane', label: 'Pane', icon: 'lucide:settings' },
          ],
          messages: view.value === 'chat' ? messages : [],
          threads: [{ id: 't1', title: 'A conversation', updatedAt: now }],
          activeThreadId: view.value === 'chat' ? 't1' : null,
        },
        {
          'topbar-actions': () => h('button', { type: 'button', class: 'fixture-topbar-action' }, 'Share'),
          view: ({ view: current }: { view: string }) =>
            current === 'canvas' ? h(CanvasPage) : current === 'pane' ? h(PanePage) : h(ProjectsPage),
        },
      ),
  }),
).mount('#app')

;(window as unknown as { shell: unknown }).shell = {
  show: (next: string) => (view.value = next),
  select: (count: number) => (selected.value = count),
}
