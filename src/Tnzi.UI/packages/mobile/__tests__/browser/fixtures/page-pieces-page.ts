/**
 * The page of `page-pieces.browser.test.ts`: the built shell with
 *
 * - a root page (`/`) as a drawer app's root: large title, menu button, pull
 *   to refresh, a searchbar under the title, a list with an ⓘ beside its
 *   title, a row that pushes `/settings`, and buttons that open three sheets
 *   (editor, picker, viewer) drawn by `TMobileSheet`'s bar, a form list with
 *   a labelled input and switch rows, one of them with an ⓘ;
 * - `/settings` and `/settings/privacy`, pushed, whose back links should
 *   name the page underneath.
 *
 * `window.pieces` reports the refreshes, the sheets' state and the bar's
 * events.
 */
import { createApp, defineComponent, h, reactive, ref } from 'vue'
import {
  createTnziMobile,
  TMobileApp,
  TMobileButton,
  TMobileList,
  TMobileListItem,
  TMobilePage,
  TMobilePanel,
  TMobileSearchbar,
  TMobileInput,
  TMobileSheet,
  TMobileToggle,
  TMobileView,
  type MobileRoute,
} from '../../../dist/index.js'

type SheetName = 'editor' | 'picker' | 'viewer'
const state = reactive({
  refreshes: 0,
  opened: { editor: false, picker: false, viewer: false } as Record<SheetName, boolean>,
  events: [] as string[],
})

function sheet(name: SheetName, props: Record<string, unknown>, slots: Record<string, () => unknown> = {}) {
  return h(
    TMobileSheet,
    {
      class: `sheet-${name}`,
      height: '50%',
      ...props,
      opened: state.opened[name],
      'onUpdate:opened': (value: boolean) => (state.opened[name] = value),
      onCancel: () => state.events.push(`${name}:cancel`),
      onConfirm: () => state.events.push(`${name}:confirm`),
      onClose: () => state.events.push(`${name}:close`),
    },
    { default: () => h('div', { style: 'padding:16px' }, `${name} body`), ...slots },
  )
}

const RootPage = defineComponent({
  setup() {
    const query = ref('')
    return () =>
      h(
        TMobilePage,
        {
          title: 'Inbox',
          largeTitle: true,
          menuButton: true,
          pullToRefresh: true,
          onRefresh: (done: () => void) => {
            state.refreshes += 1
            setTimeout(done, 50)
          },
        },
        () => [
          h(TMobileSearchbar, { class: 'root-search', modelValue: query.value, 'onUpdate:modelValue': (v: string) => (query.value = v) }),
          h(TMobileList, { inset: true, title: 'Mailboxes', tip: 'Mail older than 30 days is archived.' }, () => [
            h(TMobileListItem, { class: 'to-settings', title: 'Settings', link: '/settings' }),
          ]),
          h(TMobileList, { inset: true, class: 'form-list' }, () => [
            h(TMobileInput, { class: 'name-input', label: 'Name', placeholder: 'Mailbox name' }),
            h(TMobileListItem, { class: 'switch-plain', title: 'Notify' }, { after: () => h(TMobileToggle, { modelValue: true }) }),
            h(TMobileListItem, { class: 'switch-tip', title: 'Archive', tip: 'Older mail moves to the archive.' }, {
              after: () => h(TMobileToggle, { modelValue: false }),
            }),
            h(TMobileListItem, { class: 'switch-long', title: 'Archive every message older than thirty days automatically', tip: 'Runs nightly.' }, {
              after: () => h(TMobileToggle, { modelValue: false }),
            }),
          ]),
          h('div', { style: 'padding:16px;display:flex;gap:8px;flex-wrap:wrap' }, [
            h(TMobileButton, { class: 'open-editor', variant: 'primary', text: 'Editor', onClick: () => (state.opened.editor = true) }),
            h(TMobileButton, { class: 'open-picker', variant: 'secondary', text: 'Picker', onClick: () => (state.opened.picker = true) }),
            h(TMobileButton, { class: 'open-viewer', variant: 'danger', size: 'small', text: 'Viewer', onClick: () => (state.opened.viewer = true) }),
          ]),
          ...Array.from({ length: 40 }, (_, i) => h('p', { style: 'padding:0 16px' }, `Line ${i + 1}`)),
          sheet('editor', { title: 'New mailbox', cancelText: true, confirmText: 'Save' }, {
            default: () => h(TMobileList, { inset: true }, () => [h(TMobileInput, { class: 'sheet-input', label: 'Notes', placeholder: 'Optional' })]),
          }),
          sheet('picker', { title: 'Labels', closeText: true }),
          sheet('viewer', { closeText: true, closeSide: 'left' }, { 'bar-right': () => h('button', { class: 'viewer-share' }, 'Share') }),
        ],
      )
  },
})

const SettingsPage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Settings' }, () => [
      h(TMobileList, { inset: true }, () => [h(TMobileListItem, { class: 'to-privacy', title: 'Privacy', link: '/settings/privacy' })]),
    ]),
})

const PrivacyPage = defineComponent({
  setup: () => () => h(TMobilePage, { title: 'Privacy and security' }, () => [h('p', { style: 'padding:16px' }, 'Privacy page')]),
})

const routes: MobileRoute[] = [
  { path: '/', component: RootPage, root: true },
  { path: '/settings', component: SettingsPage },
  { path: '/settings/privacy', component: PrivacyPage },
]

createApp(
  defineComponent({
    setup: () => () =>
      h(TMobileApp, { active: true, theme: new URLSearchParams(location.search).get('theme') === 'md' ? 'md' : 'ios' }, () => [
        h(TMobilePanel, { side: 'left' }, () => h('div', { style: 'padding:16px' }, 'Drawer')),
        h(TMobileView, { routes, router: false, url: '/' }),
      ]),
  }),
)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
  .mount('#app')

;(window as unknown as { pieces: unknown }).pieces = {
  state: () => JSON.parse(JSON.stringify(state)),
}
