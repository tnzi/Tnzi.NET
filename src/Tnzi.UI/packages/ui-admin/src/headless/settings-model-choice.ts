/**
 * Model settings in the settings center: a field declared
 * `[RuntimeSetting(Editor = SettingEditor.ModelChoice)]` renders as one
 * bordered `TModelPicker` of `@tnzi/ui-ai`, with the effort field that names it
 * (`effortFor`) inside the same row.
 *
 * `@tnzi/ui-ai` is an optional peer of this package: the picker is loaded on
 * demand, with the package stylesheet, the first time a group holding a model
 * setting opens. An app without the package (or a backend without the
 * candidates endpoint) keeps the text boxes, so a model setting can always be
 * typed in.
 */
import { markRaw, type Component } from 'vue'
import type { ModelChoiceOption } from '@tnzi/core/services/ai'
import type { SettingsCenterFieldDto } from '@tnzi/core/services/system'

let pickerLoad: Promise<Component | null> | null = null

/**
 * The model picker of `@tnzi/ui-ai`, or null when the package is not installed.
 * Loaded once per page; the stylesheet comes with it, since an admin app does
 * not load `@tnzi/ui-ai`'s styles otherwise.
 */
export function loadSettingsModelPicker(): Promise<Component | null> {
  pickerLoad ??= Promise.all([import('@tnzi/ui-ai/components'), import('@tnzi/ui-ai/style.css')])
    .then(([module]) => markRaw(module.TModelPicker as Component))
    .catch(() => null)
  return pickerLoad
}

/** Whether a field is a model setting the picker can render. */
export function isModelChoiceField(field: SettingsCenterFieldDto): boolean {
  return field.editor === 'ModelChoice' && !!field.modelCatalog && !field.isEncrypted
}

/** The effort field paired with a model field (`effortFor` names its key), if the group holds one. */
export function findEffortField(
  fields: ReadonlyArray<SettingsCenterFieldDto>,
  modelField: SettingsCenterFieldDto,
): SettingsCenterFieldDto | null {
  const key = modelField.key.toLowerCase()
  return fields.find((f) => f.effortFor?.toLowerCase() === key) ?? null
}

/**
 * The candidates the picker shows, with what is stored kept visible and
 * selectable as it is: a stored model that is not in the catalog is added at
 * the end, and a stored effort the model in effect does not offer is added to
 * that model's efforts. Without this the picker would show such a value as the
 * default entry, and saving the row unchanged would look like it had dropped it.
 *
 * @param models The catalog.
 * @param modelId The stored model; empty: the default entry.
 * @param effort The stored effort.
 * @param defaultModelId The model the default entry stands for.
 */
export function withStoredChoice(
  models: ReadonlyArray<ModelChoiceOption>,
  modelId: string | null | undefined,
  effort: string | null | undefined,
  defaultModelId: string | null | undefined,
): ModelChoiceOption[] {
  const withModel: ModelChoiceOption[] =
    modelId && !models.some((m) => m.id === modelId)
      ? [...models, { id: modelId, efforts: effort ? [effort] : [] }]
      : [...models]

  const inEffect = modelId || defaultModelId
  if (!effort || !inEffect) return withModel
  return withModel.map((m) =>
    m.id === inEffect && !(m.efforts ?? []).includes(effort) ? { ...m, efforts: [...(m.efforts ?? []), effort] } : m,
  )
}
