/**
 * The page of `settingRowLabel.browser.test.ts`: `TSettingRow`s of the built
 * `@tnzi/ui-ai/components` whose labels end with an info tip or a tag, beside a
 * wide cluster of four switches, in a settings pane and in a dialog content page
 * (the compact rows); a label that starts with a link button followed by tags;
 * and a stacked row. `?width=<px>` sets the panes' width.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TButton, TContentPage, TInfoTip, TSettingRow, TSwitch, TTag } from '../../../dist/components.js'

disableRemoteIcons()

const width = Number(new URLSearchParams(location.search).get('width') ?? '560')
const switches = () => [1, 2, 3, 4].map((i) => h(TSwitch, { modelValue: i % 2 === 0, label: `Switch ${i}` }))
const LONG = 'Hosted apps changed by an administrator'

const rows = (prefix: string) => [
  h(TSettingRow, { 'data-row': `${prefix}-tip` }, { label: () => [LONG, h(TInfoTip, { text: 'Changes made on the admin page.' })], default: switches }),
  h(TSettingRow, { 'data-row': `${prefix}-prop`, label: LONG, tip: 'Changes made on the admin page.' }, switches),
  h(TSettingRow, { 'data-row': `${prefix}-tag` }, { label: () => [LONG, h(TTag, { tone: 'info' }, () => 'Beta')], default: switches }),
  h(TSettingRow, { 'data-row': `${prefix}-zh` }, { label: () => ['由管理员更改的托管应用与其发布记录', h(TInfoTip, { text: '说明' })], default: switches }),
  h(TSettingRow, { 'data-row': `${prefix}-short` }, { label: () => ['Language', h(TInfoTip, { text: 'Why' })], default: () => h(TSwitch, { modelValue: true, label: 'x' }) }),
  h(
    TSettingRow,
    { 'data-row': `${prefix}-lead` },
    {
      label: () => [
        h(TButton, { variant: 'link' }, () => 'document-conversion-and-signing-toolkit'),
        h(TTag, null, () => 'Team'),
        h(TTag, { tone: 'success' }, () => 'On'),
      ],
      default: () => h(TSwitch, { modelValue: true, label: 'x' }),
    },
  ),
  h(TSettingRow, { 'data-row': `${prefix}-stacked`, stacked: true }, { label: () => [LONG, h(TInfoTip, { text: 'Why' })], default: switches }),
]

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; display: grid; gap: 32px; background: var(--tnzi-ai-bg); font-family: sans-serif' }, [
        h('section', { class: 'pane', style: `width: ${width}px` }, rows('pane')),
        h('section', { class: 'dialog', style: `width: ${width}px` }, [h(TContentPage, { variant: 'dialog' }, () => rows('dialog'))]),
      ]),
  }),
).mount('#app')
