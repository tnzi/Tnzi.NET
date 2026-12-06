import { describe, it, expect } from 'vitest'
import type { SettingsCenterFieldDto } from '@tnzi/core/services/system'
import { findEffortField, isModelChoiceField, withStoredChoice } from '../../src/headless/settings-model-choice'

const field = (f: Partial<SettingsCenterFieldDto>) =>
  ({ key: 'K', label: 'K', type: 'String', isEncrypted: false, isReadOnly: false, isRequired: false, isOverridden: false, isSet: false, ...f }) as SettingsCenterFieldDto

const MODELS = [
  { id: 'a', efforts: ['low', 'high'] },
  { id: 'b', efforts: [] },
]

describe('withStoredChoice', () => {
  it('returns the catalog as it is when what is stored is in it', () => {
    expect(withStoredChoice(MODELS, 'a', 'high', null)).toEqual(MODELS)
  })

  it('adds a stored model the catalog lacks, with its stored effort', () => {
    const merged = withStoredChoice(MODELS, 'custom', 'max', null)
    expect(merged.at(-1)).toEqual({ id: 'custom', efforts: ['max'] })
    expect(MODELS).toHaveLength(2) // the catalog itself is not changed
  })

  it('adds a stored effort to the model in effect when that model does not offer it', () => {
    expect(withStoredChoice(MODELS, 'b', 'low', null).find((m) => m.id === 'b')!.efforts).toEqual(['low'])
    // the default entry: the model it stands for takes the effort
    expect(withStoredChoice(MODELS, null, 'xhigh', 'a').find((m) => m.id === 'a')!.efforts).toEqual(['low', 'high', 'xhigh'])
  })

  it('changes nothing without a stored effort or a model in effect', () => {
    expect(withStoredChoice(MODELS, null, 'low', null)).toEqual(MODELS)
    expect(withStoredChoice(MODELS, null, null, 'a')).toEqual(MODELS)
  })
})

describe('model setting fields', () => {
  it('recognises a model setting by its editor and catalog', () => {
    expect(isModelChoiceField(field({ editor: 'ModelChoice', modelCatalog: 'Chat' }))).toBe(true)
    expect(isModelChoiceField(field({ editor: 'ModelChoice' }))).toBe(false)
    expect(isModelChoiceField(field({}))).toBe(false)
  })

  it('finds the effort field that names a model field, case-insensitively', () => {
    const model = field({ key: 'AI:Utility:Model' })
    const effort = field({ key: 'AI:Utility:Effort', effortFor: 'ai:utility:model' })
    expect(findEffortField([model, effort], model)).toBe(effort)
    expect(findEffortField([model], model)).toBeNull()
  })
})

describe('loadSettingsModelPicker', () => {
  it('loads TModelPicker from @tnzi/ui-ai once', async () => {
    const { loadSettingsModelPicker } = await import('../../src/headless/settings-model-choice')
    const first = loadSettingsModelPicker()
    expect(loadSettingsModelPicker()).toBe(first)
    expect(((await first) as { name?: string }).name).toBe('ModelPickerStub')
  })
})
