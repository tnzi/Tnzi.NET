/**
 * Model settings in the settings center: one picker per model field with its
 * paired effort inside, both keys written; text boxes when the picker or the
 * candidates cannot be had.
 */
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { defineComponent, h, nextTick } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import type { SettingsCenterFieldDto, SettingsCenterGroupDto } from '@tnzi/core/services/system'
import type { ModelChoicesDto } from '@tnzi/core/services/ai'

/** Stands in for TModelPicker: records its props, emits what a test asks. */
const PickerStub = defineComponent({
  name: 'TModelPickerStub',
  props: ['models', 'modelValue', 'effort', 'defaultModelLabel', 'defaultModelId', 'effortDefault', 'variant', 'disabled', 'label', 'size'],
  emits: ['update:modelValue', 'update:effort'],
  setup(props) {
    return () => h('div', { 'data-test': 'picker', 'data-model': props.modelValue ?? '', 'data-effort': props.effort ?? '' })
  },
})

const loader = vi.hoisted(() => ({ picker: null as unknown }))
vi.mock('../../../src/headless/settings-model-choice', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../src/headless/settings-model-choice')>()
  return { ...actual, loadSettingsModelPicker: vi.fn(async () => loader.picker) }
})

import TSettingsGroupPanel from '../../../src/components/settings/TSettingsGroupPanel.vue'

const CHOICES: ModelChoicesDto = {
  models: [
    { id: 'claude-sonnet-5-5', efforts: ['none', 'low', 'medium', 'high', 'max'] },
    { id: 'claude-3-5-haiku-latest', efforts: [] },
  ],
  defaultModelId: 'claude-sonnet-5-5',
}

function field(f: Partial<SettingsCenterFieldDto>): SettingsCenterFieldDto {
  return {
    key: 'X', label: 'X', type: 'String', isEncrypted: false, isReadOnly: false, isRequired: false, isOverridden: false, isSet: false,
    ...f,
  } as SettingsCenterFieldDto
}

function group(fields: SettingsCenterFieldDto[]): SettingsCenterGroupDto {
  return { key: 'ai-general', moduleName: 'AI', displayName: 'General', order: 0, canEdit: true, fields }
}

const utilityGroup = (model: string | null = null, effort: string | null = null) => group([
  field({ key: 'AI:Utility:Model', label: 'Utility Model', editor: 'ModelChoice', modelCatalog: 'Utility', value: model }),
  field({ key: 'AI:Utility:Effort', label: 'Utility Reasoning Effort', effortFor: 'AI:Utility:Model', value: effort }),
  field({ key: 'AI:Utility:MaxTokens', label: 'Max Tokens', type: 'Int', value: '4096' }),
])

async function mountPanel(g: SettingsCenterGroupDto, loadModelChoices?: (key: string) => Promise<ModelChoicesDto>) {
  const saveGroup = vi.fn(async () => g)
  const wrapper = mount(TSettingsGroupPanel, {
    props: { group: g, saveGroup, resetGroup: vi.fn(async () => g), loadModelChoices },
  })
  await flushPromises()
  await nextTick()
  return { wrapper, saveGroup }
}

const save = (wrapper: Awaited<ReturnType<typeof mountPanel>>['wrapper']) =>
  (wrapper.vm as unknown as { onSave: () => Promise<void> }).onSave()

describe('settings center model settings', () => {
  beforeEach(() => {
    loader.picker = PickerStub
  })

  it('renders the model field as a picker with its effort inside, and no separate effort row', async () => {
    const load = vi.fn(async () => CHOICES)
    const { wrapper } = await mountPanel(utilityGroup('claude-sonnet-5-5', 'low'), load)

    expect(load).toHaveBeenCalledWith('AI:Utility:Model')
    const picker = wrapper.findComponent(PickerStub)
    expect(picker.exists()).toBe(true)
    expect(picker.props('variant')).toBe('bordered')
    expect(picker.props('modelValue')).toBe('claude-sonnet-5-5')
    expect(picker.props('effort')).toBe('low')
    expect(picker.props('defaultModelLabel')).toBeTruthy()
    expect(picker.props('defaultModelId')).toBe('claude-sonnet-5-5')
    expect(picker.props('effortDefault')).toBeTruthy()
    // the effort field is merged into the model row; other fields still render
    expect(wrapper.text()).not.toContain('Utility Reasoning Effort')
    expect(wrapper.text()).toContain('Max Tokens')
  })

  it('writes both keys: the model from the picker, the effort from its effort menu', async () => {
    const { wrapper, saveGroup } = await mountPanel(utilityGroup(), async () => CHOICES)

    const picker = wrapper.findComponent(PickerStub)
    picker.vm.$emit('update:modelValue', 'claude-sonnet-5-5')
    picker.vm.$emit('update:effort', 'high')
    await nextTick()
    await save(wrapper)

    expect(saveGroup).toHaveBeenCalledWith('ai-general', { 'AI:Utility:Model': 'claude-sonnet-5-5', 'AI:Utility:Effort': 'high' })
  })

  it('choosing the default entries removes both overrides', async () => {
    const { wrapper, saveGroup } = await mountPanel(utilityGroup('claude-sonnet-5-5', 'max'), async () => CHOICES)

    const picker = wrapper.findComponent(PickerStub)
    picker.vm.$emit('update:modelValue', null)
    picker.vm.$emit('update:effort', null)
    await nextTick()
    await save(wrapper)

    expect(saveGroup).toHaveBeenCalledWith('ai-general', { 'AI:Utility:Model': null, 'AI:Utility:Effort': null })
  })

  it('keeps a stored model and effort that the catalog does not have visible and selectable as they are', async () => {
    const { wrapper } = await mountPanel(utilityGroup('my-fine-tune', 'xhigh'), async () => CHOICES)

    const picker = wrapper.findComponent(PickerStub)
    expect(picker.props('modelValue')).toBe('my-fine-tune')
    expect(picker.props('effort')).toBe('xhigh')
    const models = picker.props('models') as { id: string; efforts?: string[] }[]
    expect(models.map((m) => m.id)).toEqual(['claude-sonnet-5-5', 'claude-3-5-haiku-latest', 'my-fine-tune'])
    expect(models.find((m) => m.id === 'my-fine-tune')!.efforts).toEqual(['xhigh'])
  })

  it('offers no effort for a model setting without a paired effort field', async () => {
    const g = group([field({ key: 'AI:Suggestions:ModelName', label: 'Suggestion Model', editor: 'ModelChoice', modelCatalog: 'Utility' })])
    const { wrapper } = await mountPanel(g, async () => CHOICES)

    const picker = wrapper.findComponent(PickerStub)
    expect(picker.props('effortDefault')).toBe(false)
    expect((picker.props('models') as { efforts?: string[] }[]).every((m) => !m.efforts?.length)).toBe(true)
  })

  it('falls back to text boxes, effort in its own row, when @tnzi/ui-ai is not installed', async () => {
    loader.picker = null
    const load = vi.fn(async () => CHOICES)
    const { wrapper, saveGroup } = await mountPanel(utilityGroup('gpt-4o', 'low'), load)

    expect(wrapper.findComponent(PickerStub).exists()).toBe(false)
    expect(load).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Utility Reasoning Effort')
    const inputs = wrapper.findAll('input[type="text"], input:not([type])')
    expect(inputs.map((i) => (i.element as HTMLInputElement).value)).toEqual(expect.arrayContaining(['gpt-4o', 'low']))

    await inputs.find((i) => (i.element as HTMLInputElement).value === 'gpt-4o')!.setValue('gpt-5')
    await save(wrapper)
    expect(saveGroup).toHaveBeenCalledWith('ai-general', { 'AI:Utility:Model': 'gpt-5' })
  })

  it('falls back to text boxes when the candidates cannot be had', async () => {
    const { wrapper } = await mountPanel(utilityGroup('gpt-4o'), async () => {
      throw new Error('404')
    })

    expect(wrapper.findComponent(PickerStub).exists()).toBe(false)
    expect(wrapper.text()).toContain('Utility Reasoning Effort')
  })

  it('falls back to text boxes when the page gives no loader', async () => {
    const { wrapper } = await mountPanel(utilityGroup('gpt-4o'))

    expect(wrapper.findComponent(PickerStub).exists()).toBe(false)
  })
})
