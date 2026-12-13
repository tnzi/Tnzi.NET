<template>
  <div class="t-settings-field__row">
    <div class="t-settings-field__label">
      <span>{{ fieldLabel }}<span v-if="field.isRequired" class="t-settings-field__required">*</span></span>
      <NTag v-if="field.isOverridden" size="tiny" type="info" :bordered="false">
        {{ t('admin.modules.system.settings.state.modified') }}
      </NTag>
    </div>
    <div class="t-settings-field__control">
      <!-- A model setting: one picker for the model and, when the group pairs
           one with it, its reasoning effort; each writes its own key. -->
      <div v-if="modelPicker && modelChoices" class="t-settings-field__input" data-test="settings-model-picker">
        <component
          :is="modelPicker"
          variant="bordered"
          size="sm"
          :models="pickerModels"
          :model-value="modelId"
          :effort="effortId"
          :default-model-label="t('admin.modules.system.settings.modelChoice.default')"
          :default-model-id="defaultModelId"
          :effort-default="effortField ? t('admin.modules.system.settings.modelChoice.default') : false"
          :label="fieldLabel"
          :disabled="pickerDisabled"
          @update:model-value="(v: string | null) => emit('update:value', v)"
          @update:effort="(v: string | null) => emit('update:effort', v)"
        />
      </div>
      <NSwitch
        v-else-if="field.type === 'Boolean'"
        :value="value === true"
        :disabled="field.isReadOnly || readonly"
        size="small"
        @update:value="(v: boolean) => emit('update:value', v)"
      />
      <NInputNumber
        v-else-if="field.type === 'Int' || field.type === 'Decimal'"
        :value="(value as number | null)"
        :min="field.min ?? undefined"
        :max="field.max ?? undefined"
        :precision="field.type === 'Int' ? 0 : undefined"
        :disabled="field.isReadOnly || readonly"
        size="small"
        class="t-settings-field__input"
        @update:value="(v: number | null) => emit('update:value', v)"
      />
      <div v-else-if="field.type === 'Select'" class="t-settings-field__select">
        <NSelect
          :value="(value as string | null)"
          :options="(field.options ?? []).map((o) => ({ label: o, value: o }))"
          :disabled="field.isReadOnly || readonly"
          size="small"
          class="t-settings-field__input"
          @update:value="(v: string | null) => emit('update:value', v)"
        />
        <!-- Chat sound fields get a preview so the admin can hear a preset
             before saving (the sounds are WebAudio-synthesised client-side). -->
        <NButton
          v-if="isChatSoundSettingKey(field.key)"
          quaternary
          circle
          size="small"
          :title="t('admin.modules.system.settings.actions.preview')"
          @click="emit('preview')"
        >
          <template #icon><Icon icon="mdi:play" :width="16" /></template>
        </NButton>
      </div>
      <NInput
        v-else-if="field.type === 'Password'"
        :value="(value as string | null) ?? ''"
        type="password"
        show-password-on="click"
        :placeholder="field.isSet ? t('admin.modules.system.settings.state.encryptedSet') : t('admin.modules.system.settings.state.notSet')"
        :disabled="field.isReadOnly || readonly"
        size="small"
        class="t-settings-field__input"
        @update:value="(v: string) => emit('update:value', v)"
      />
      <NInput
        v-else-if="field.type === 'Duration'"
        :value="(value as string | null) ?? ''"
        :placeholder="t('admin.modules.system.settings.durationFormat')"
        :disabled="field.isReadOnly || readonly"
        size="small"
        class="t-settings-field__input"
        @update:value="(v: string) => emit('update:value', v)"
      />
      <NInput
        v-else
        :value="(value as string | null) ?? ''"
        :type="field.type === 'Text' ? 'textarea' : 'text'"
        :autosize="field.type === 'Text' ? { minRows: 2, maxRows: 6 } : undefined"
        :placeholder="field.defaultValue ?? ''"
        :disabled="field.isReadOnly || readonly"
        size="small"
        class="t-settings-field__input"
        @update:value="(v: string) => emit('update:value', v)"
      />
      <div v-if="error" class="t-settings-field__error">{{ error }}</div>
      <div v-if="effortError" class="t-settings-field__error">{{ effortError }}</div>
      <div v-if="field.type === 'Duration' && !error" class="t-settings-field__hint">
        {{ t('admin.modules.system.settings.durationHint') }}
      </div>
      <div v-if="fieldDescription" class="t-settings-field__hint">{{ fieldDescription }}</div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, type Component } from 'vue'
import { NButton, NInput, NInputNumber, NSelect, NSwitch, NTag } from 'naive-ui'
import { Icon } from '@iconify/vue'
import type { SettingsCenterFieldDto } from '@tnzi/core/services/system'
import type { ModelChoicesDto } from '@tnzi/core/services/ai'
import { withStoredChoice } from '../../headless/settings-model-choice'
import { resolveBackendLabel, translatePageKey } from '../../i18n/translate'
import { isChatSoundSettingKey } from '../../headless/chat-sounds'

// Mirror of TSettingsGroupPanel's FieldValue - the parent owns the form state
// and passes the current value down; this component only renders the control.
type FieldValue = string | number | boolean | null

const props = defineProps<{
  field: SettingsCenterFieldDto
  value: FieldValue
  error?: string
  readonly: boolean
  /**
   * A model setting (`editor: 'ModelChoice'`) is drawn with this picker
   * (`TModelPicker` of `@tnzi/ui-ai`) once `modelChoices` are in too; until
   * then, or without them, it is a text box like any string setting.
   */
  modelPicker?: Component | null
  /** The candidates of this model setting. */
  modelChoices?: ModelChoicesDto | null
  /** The effort field paired with this model field (its `effortFor` is this key): chosen in the same picker. */
  effortField?: SettingsCenterFieldDto | null
  effortValue?: FieldValue
  effortError?: string
}>()

const emit = defineEmits<{ 'update:value': [value: FieldValue]; 'update:effort': [value: string | null]; preview: [] }>()

const modelId = computed(() => (typeof props.value === 'string' && props.value ? props.value : null))
const effortId = computed(() => (typeof props.effortValue === 'string' && props.effortValue ? props.effortValue : null))
/** What the "Default" entry stands for: the setting's own default, else the catalog's (the provider's default model). */
const defaultModelId = computed(() => props.field.defaultValue || props.modelChoices?.defaultModelId || null)
const pickerDisabled = computed(() => props.readonly || props.field.isReadOnly)

/**
 * The catalog with what is stored kept visible as it is. Without a paired
 * effort field there is nowhere to write an effort, so no model offers one.
 */
const pickerModels = computed(() => {
  const models = withStoredChoice(props.modelChoices?.models ?? [], modelId.value, effortId.value, defaultModelId.value)
  return props.effortField ? models : models.map((m) => ({ ...m, efforts: [] }))
})

const t = (key: string) => translatePageKey('', key)

const fieldLabel = computed(() => resolveBackendLabel(props.field.i18nKey, props.field.label))

/**
 * The field's help text, translated when a locale entry exists.
 *
 * ★ The key is **derived** from the label's key by appending `Desc`, rather than
 * carried as a second attribute on the backend. Two reasons:
 *
 * 1. Adding a translation then costs exactly one locale line - no C# change, no
 *    redeploy of the backend. There are ~200 of these descriptions across the
 *    framework; making each one need an attribute edit as well would guarantee
 *    they stay untranslated.
 * 2. The fallback is the backend's own text, which is what every deployment
 *    renders today. So a missing entry is not a regression, it is the status quo -
 *    and translations can land module by module.
 */
const fieldDescription = computed(() => {
  const fallback = props.field.description ?? ''
  const key = props.field.i18nKey
  return key ? resolveBackendLabel(`${key}Desc`, fallback) : fallback
})
</script>

<style scoped>
.t-settings-field__row {
  display: grid;
  grid-template-columns: 220px 1fr;
  gap: 12px;
  align-items: start;
}
.t-settings-field__label {
  display: flex;
  align-items: center;
  gap: 6px;
  padding-top: 4px;
  font-size: 13px;
  color: var(--tnzi-base-text);
}
.t-settings-field__input {
  width: 100%;
  max-width: 420px;
}
.t-settings-field__select {
  display: flex;
  align-items: center;
  gap: 8px;
  max-width: 420px;
}
.t-settings-field__select .t-settings-field__input {
  flex: 1;
  min-width: 0;
}
.t-settings-field__hint {
  margin-top: 4px;
  font-size: 12px;
  color: var(--tnzi-base-text-muted, #999);
}
.t-settings-field__error {
  margin-top: 4px;
  font-size: 12px;
  color: var(--tnzi-error-text, var(--tnzi-error, #d03050));
}
.t-settings-field__required {
  margin-left: 2px;
  color: var(--tnzi-error-text, var(--tnzi-error, #d03050));
}
@media (max-width: 767px) {
  .t-settings-field__row {
    grid-template-columns: 1fr;
    gap: 4px;
  }
}
</style>
