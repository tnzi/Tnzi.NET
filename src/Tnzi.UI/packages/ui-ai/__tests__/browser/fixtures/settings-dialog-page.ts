/**
 * The page of `settingsDialog.browser.test.ts`: the built `TSettingsDialog`,
 * open, with three sections in two groups. `rows` is a pane of setting groups
 * and rows; `members` is a dialog content page with a toolbar over a list long
 * enough to scroll; `panel` is a flush panel that lays out its own height.
 * `nested` holds a field, then a dialog content page of its own with a long
 * list, then more settings: a content page further down the pane.
 * `window.settings` switches the section, the phone sheet, `flush` and dark.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TButton, TContentPage, TSettingGroup, TSettingRow, TSettingsDialog, TSwitch } from '../../../dist/components.js'

disableRemoteIcons()

const SECTIONS = [
  { id: 'rows', label: 'General', icon: 'lucide:settings', group: 'app' },
  { id: 'members', label: 'Members', icon: 'lucide:users', group: 'app' },
  { id: 'nested', label: 'Memory', icon: 'lucide:brain', group: 'app' },
  { id: 'panel', label: 'Panel', icon: 'lucide:panel-top', group: 'more' },
]

const section = ref(new URLSearchParams(location.search).get('section') ?? 'rows')
const narrow = ref(false)
const flush = ref(false)

const rowsPane = () => [
  h(TSettingGroup, { title: 'Appearance' }, () => [
    h(TSettingRow, { label: 'Compact mode', description: 'Tighter lists' }, () => h(TSwitch, { modelValue: true })),
    h(TSettingRow, { label: 'Show avatars' }, () => h(TSwitch, { modelValue: false })),
  ]),
  h(TSettingGroup, { title: 'Notifications' }, () => [
    h(TSettingRow, { label: 'Email' }, () => h(TSwitch, { modelValue: true })),
  ]),
]

const membersPane = () =>
  h(
    TContentPage,
    { variant: 'dialog' },
    {
      start: () => h('span', { class: 'fixture-start' }, '24 members'),
      end: () => h(TButton, { class: 'fixture-invite' }, () => 'Invite'),
      default: () =>
        Array.from({ length: 30 }, (_, i) =>
          h('div', { class: 'fixture-member', style: 'height: 40px; border-bottom: 1px solid var(--tnzi-ai-divider)' }, `Member ${i + 1}`),
        ),
    },
  )

const nestedPane = () => [
  h(TSettingGroup, { title: 'Instructions' }, () =>
    h('textarea', { class: 'fixture-instructions', rows: 4, style: 'display: block; width: 100%; box-sizing: border-box' }),
  ),
  h(
    TContentPage,
    { variant: 'dialog', class: 'fixture-nested' },
    {
      start: () => h('span', { class: 'fixture-start' }, 'Memories'),
      end: () => h(TButton, { class: 'fixture-add' }, () => 'Add'),
      default: () =>
        Array.from({ length: 30 }, (_, i) =>
          h('div', { class: 'fixture-memory', style: 'height: 40px; border-bottom: 1px solid var(--tnzi-ai-divider)' }, `Memory ${i + 1}`),
        ),
    },
  ),
  h(TSettingGroup, { title: 'More' }, () => h(TSettingRow, { label: 'Learn from chats' }, () => h(TSwitch, { modelValue: true }))),
]

const panelPane = () =>
  h('div', { class: 'fixture-panel', style: 'flex: 1; min-height: 0; background: var(--tnzi-ai-hover)' }, 'A panel of its own')

createApp(
  defineComponent({
    setup: () => () =>
      h(
        TSettingsDialog,
        {
          modelValue: true,
          sections: SECTIONS,
          activeSection: section.value,
          narrow: narrow.value,
          flush: flush.value,
          title: 'Settings',
          'onUpdate:activeSection': (id: string) => (section.value = id),
        },
        { rows: rowsPane, members: membersPane, nested: nestedPane, panel: panelPane },
      ),
  }),
).mount('#app')

;(window as unknown as { settings: unknown }).settings = {
  section: (id: string) => (section.value = id),
  narrow: (on: boolean) => (narrow.value = on),
  flush: (on: boolean) => (flush.value = on),
  dark: (on: boolean) => document.documentElement.classList.toggle('dark', on),
}
