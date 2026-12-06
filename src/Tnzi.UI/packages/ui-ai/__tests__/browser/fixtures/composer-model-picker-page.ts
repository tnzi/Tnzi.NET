/**
 * The page of `composerModelPicker.browser.test.ts`: the built `TComposerModelPicker`
 * at the bottom right of a composer-like bar, as `TChatApp` places it, with four models
 * and the current one offering five thinking efforts. With `?settings` it is instead a
 * settings row near the top holding the bordered `TModelPicker` in a 300px column, with
 * the default model and "Model default" entries.
 */
import { createApp, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TComposerModelPicker, TModelPicker } from '../../../dist/components.js'

disableRemoteIcons()

const MODELS = [
  { id: 'opus', displayName: 'Opus 5.5', description: 'Most capable', efforts: ['low', 'medium', 'high', 'xhigh', 'max'], defaultEffort: 'high' },
  { id: 'sonnet', displayName: 'Sonnet 5.5', efforts: ['low', 'medium', 'high'], defaultEffort: 'medium' },
  { id: 'haiku', displayName: 'Haiku 5.5' },
  { id: 'kimi', displayName: 'Kimi', efforts: ['off', 'on'], defaultEffort: 'on' },
]

const model = ref('opus')
const effort = ref('medium')

const settingsModel = ref<string | null>(null)
const settingsEffort = ref<string | null>(null)

const settingsPage = () =>
  h('div', { style: 'display: flex; align-items: center; gap: 16px; padding: 40px 24px' }, [
    h('span', { style: 'flex: 1' }, 'Model for titles'),
    h('div', { class: 'settings-control', style: 'width: 300px' }, [
      h(TModelPicker, {
        variant: 'bordered',
        models: MODELS,
        modelValue: settingsModel.value,
        effort: settingsEffort.value,
        defaultModelLabel: 'Default model',
        defaultModelId: 'opus',
        effortDefault: true,
        'onUpdate:modelValue': (id: string | null) => (settingsModel.value = id),
        'onUpdate:effort': (value: string | null) => (settingsEffort.value = value),
      }),
    ]),
  ])

createApp({
  render: () =>
    location.search.includes('settings') ? settingsPage() :
    h('div', { style: 'position: fixed; left: 16px; right: 16px; bottom: 16px; display: flex; justify-content: flex-end; padding: 8px; border: 1px solid #ddd; border-radius: 16px' }, [
      h(TComposerModelPicker, {
        models: MODELS,
        modelValue: model.value,
        effort: effort.value,
        'onUpdate:modelValue': (id: string) => (model.value = id),
        'onUpdate:effort': (value: string) => (effort.value = value),
      }),
    ]),
}).mount('#app')
