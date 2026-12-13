<template>
  <TDetailSection :title="groupTitle" :icon="group.icon ?? undefined" :hint="group.description ?? undefined">
    <template #actions>
      <NTag v-if="readonly" size="small" type="warning" :bordered="false">
        {{ t('admin.modules.system.settings.state.viewOnly') }}
      </NTag>
      <NPopconfirm v-else @positive-click="onReset">
        <template #trigger>
          <NButton size="small" quaternary :loading="resetting" :disabled="saving">
            {{ t('admin.modules.system.settings.actions.resetDefaults') }}
          </NButton>
        </template>
        {{ t('admin.modules.system.settings.actions.resetConfirm') }}
      </NPopconfirm>
    </template>

    <NAlert
      v-if="stale"
      class="t-settings-group__stale"
      type="warning"
      size="small"
      :bordered="false"
    >
      {{ t('admin.modules.system.settings.state.stale') }}
      <NButton size="tiny" quaternary type="warning" @click="onStaleReload">
        {{ t('admin.modules.system.settings.actions.reload') }}
      </NButton>
    </NAlert>

    <div class="t-settings-group">
      <!-- Default area: fields without a subsection render at the top. -->
      <TSettingsField
        v-for="field in defaultFields"
        :key="field.key"
        :field="field"
        :value="form[field.key] ?? null"
        :error="errors[field.key]"
        :readonly="readonly"
        v-bind="modelChoiceProps(field)"
        @update:value="(v) => setValue(field, v)"
        @update:effort="(v) => setEffort(field, v)"
        @preview="previewSound(field)"
      />

      <!-- Subsections: fields sharing a subsection collapse into one section
           (default-expanded). Purely presentational - still one Save/Discard bar
           and one whole-group save. -->
      <NCollapse
        v-if="subsectionGroups.length"
        :default-expanded-names="subsectionNames"
        class="t-settings-group__subsections"
      >
        <NCollapseItem
          v-for="sub in subsectionGroups"
          :key="sub.name"
          :title="sub.name"
          :name="sub.name"
        >
          <div class="t-settings-group__sub-fields">
            <TSettingsField
              v-for="field in sub.fields"
              :key="field.key"
              :field="field"
              :value="form[field.key] ?? null"
              :error="errors[field.key]"
              :readonly="readonly"
              v-bind="modelChoiceProps(field)"
              @update:value="(v) => setValue(field, v)"
              @update:effort="(v) => setEffort(field, v)"
              @preview="previewSound(field)"
            />
          </div>
        </NCollapseItem>
      </NCollapse>
    </div>

    <template v-if="!readonly" #savebar>
      <NButton size="small" :disabled="!dirty || saving || resetting" @click="onDiscard">
        {{ t('admin.modules.system.settings.actions.discard') }}
      </NButton>
      <NButton size="small" type="primary" :loading="saving" :disabled="!dirty || resetting" @click="onSave">
        {{ t('admin.modules.system.settings.actions.save') }}
      </NButton>
    </template>
  </TDetailSection>
</template>

<script setup lang="ts">
import { computed, reactive, ref, shallowRef, watch, type Component } from 'vue'
import { NAlert, NButton, NCollapse, NCollapseItem, NPopconfirm, NTag } from 'naive-ui'
import type { SettingsCenterFieldDto, SettingsCenterGroupDto } from '@tnzi/core/services/system'
import type { ModelChoicesDto } from '@tnzi/core/services/ai'
import TDetailSection from '../detail/TDetailSection.vue'
import TSettingsField from './TSettingsField.vue'
import { useSafeMessage } from '../../headless/useSafeMessage'
import { interpolate, resolveBackendLabel, translatePageKey } from '../../i18n/translate'
import { settingsModuleLabel } from './settings-module-label'
import { playSoundEffect } from '../../headless/chat-sounds'
import { lastSettingsChange } from '../../headless/useSettingsRealtime'
import { findEffortField, isModelChoiceField, loadSettingsModelPicker } from '../../headless/settings-model-choice'

type FieldValue = string | number | boolean | null

const props = defineProps<{
  group: SettingsCenterGroupDto
  saveGroup: (groupKey: string, changed: Record<string, string | null>) => Promise<SettingsCenterGroupDto>
  resetGroup: (groupKey: string) => Promise<SettingsCenterGroupDto>
  /**
   * The candidates of a model setting (`editor: 'ModelChoice'`). Without it, or
   * when it fails, or without `@tnzi/ui-ai` installed, model settings stay text boxes.
   */
  loadModelChoices?: (settingKey: string) => Promise<ModelChoicesDto>
}>()

const emit = defineEmits<{ updated: [group: SettingsCenterGroupDto]; refresh: [] }>()

// ui-admin shells don't always wrap with NMessageProvider - useSafeMessage
// degrades to a no-op MessageApi instead of throwing.
const message = useSafeMessage()

const t = (key: string) => translatePageKey('', key)

const form = reactive<Record<string, FieldValue>>({})
const snapshot = reactive<Record<string, FieldValue>>({})
const errors = reactive<Record<string, string>>({})
const saving = ref(false)
const resetting = ref(false)

// Concurrent-edit awareness: another session changed a key belonging to this
// group. Clean panel → ask the page for a silent re-fetch; dirty panel → show
// a banner instead of clobbering the user's in-progress edits. The panel's own
// save triggers a broadcast loopback - suppressed via a short post-save window.
const stale = ref(false)
let lastLocalWriteAt = 0
watch(lastSettingsChange, (change) => {
  if (!change) return
  if (Date.now() - lastLocalWriteAt < 3000) return
  if (!props.group.fields.some((f) => f.key.toLowerCase() === change.key.toLowerCase())) return
  if (dirty.value) stale.value = true
  else emit('refresh')
})

function onStaleReload(): void {
  stale.value = false
  emit('refresh')
}

// The user holds view but not update permission for this group → render inputs
// disabled and hide write affordances. `canEdit` defaults true (fail-open when
// the backend predates the field or Authorization isn't loaded).
const readonly = computed(() => props.group.canEdit === false)

// 右侧面板标题带模块上下文（左侧菜单只显示去前缀的组名）：`{模块} {组名}`，如 "AI General"。
// 组名已以模块名开头时（i18n 缺失、回退到未去前缀的 DisplayName）不重复拼接。
const groupTitle = computed(() => {
  const name = resolveBackendLabel(props.group.i18nKey, props.group.displayName)
  const raw = props.group.moduleName
  if (!raw) return name
  const mod = settingsModuleLabel(raw)
  const lower = name.toLowerCase()
  return lower.startsWith(raw.toLowerCase()) || lower.startsWith(mod.toLowerCase()) ? name : `${mod} ${name}`
})

// Model settings: one picker per model field, its paired effort field inside
// the same row. Until the picker and a field's candidates are both in (and for
// good when either cannot be had) the fields render as text boxes, the effort
// field in its own row as before.
const modelPicker = shallowRef<Component | null>(null)
const modelChoices = reactive<Record<string, ModelChoicesDto>>({})

async function fetchModelChoices(group: SettingsCenterGroupDto): Promise<void> {
  const loader = props.loadModelChoices
  // Once per field: a save hands back a new group object, the candidates stay the same.
  const modelFields = group.fields.filter((f) => isModelChoiceField(f) && !modelChoices[f.key])
  if (!loader || !modelFields.length) return
  const picker = await loadSettingsModelPicker()
  if (!picker) return
  modelPicker.value = picker
  await Promise.all(
    modelFields.map(async (field) => {
      try {
        modelChoices[field.key] = await loader(field.key)
      } catch {
        // No candidates (backend without Tnzi.AI, no permission): the text box stays.
      }
    }),
  )
}

watch(() => props.group, (group) => void fetchModelChoices(group), { immediate: true })

/** Model fields rendered as a picker: the component is loaded and their candidates are in. */
const pickerFieldKeys = computed(
  () => new Set(props.group.fields.filter((f) => isModelChoiceField(f) && !!modelPicker.value && !!modelChoices[f.key]).map((f) => f.key)),
)

/** Effort fields drawn inside their model field's picker rather than in rows of their own. */
const mergedEffortKeys = computed(() => {
  const keys = new Set<string>()
  for (const field of props.group.fields) {
    if (!pickerFieldKeys.value.has(field.key)) continue
    const effort = findEffortField(props.group.fields, field)
    if (effort) keys.add(effort.key)
  }
  return keys
})

/** What a model field's row needs; nothing for any other field (it renders as before). */
function modelChoiceProps(field: SettingsCenterFieldDto): Record<string, unknown> {
  if (!pickerFieldKeys.value.has(field.key)) return {}
  const effort = findEffortField(props.group.fields, field)
  return {
    modelPicker: modelPicker.value,
    modelChoices: modelChoices[field.key],
    effortField: effort,
    effortValue: effort ? (form[effort.key] ?? null) : null,
    effortError: effort ? errors[effort.key] : undefined,
  }
}

function setEffort(modelField: SettingsCenterFieldDto, value: string | null): void {
  const effort = findEffortField(props.group.fields, modelField)
  if (effort) setValue(effort, value)
}

// Split fields into a default area (no subsection) and ordered subsection
// groups (first appearance wins the ordering). Presentation only - the form /
// dirty / save state below still spans the whole group.
const defaultFields = computed(() => props.group.fields.filter((f) => !f.subsection && !mergedEffortKeys.value.has(f.key)))

const subsectionGroups = computed<{ name: string; fields: SettingsCenterFieldDto[] }[]>(() => {
  const order: string[] = []
  const map = new Map<string, SettingsCenterFieldDto[]>()
  for (const f of props.group.fields) {
    const sub = f.subsection
    if (!sub || mergedEffortKeys.value.has(f.key)) continue
    if (!map.has(sub)) {
      map.set(sub, [])
      order.push(sub)
    }
    map.get(sub)!.push(f)
  }
  return order.map((name) => ({ name, fields: map.get(name)! }))
})

const subsectionNames = computed(() => subsectionGroups.value.map((s) => s.name))

function parseValue(field: SettingsCenterFieldDto): FieldValue {
  const raw = field.value ?? null
  if (field.type === 'Boolean') return raw != null ? raw.toLowerCase() === 'true' : false
  if (field.type === 'Int' || field.type === 'Decimal') {
    if (raw == null || raw === '') return null
    const n = Number(raw)
    return Number.isNaN(n) ? null : n
  }
  if (field.type === 'Password') return null
  return raw
}

function serializeValue(field: SettingsCenterFieldDto, value: FieldValue): string | null {
  if (value == null || value === '') return null
  if (field.type === 'Boolean') return value === true ? 'true' : 'false'
  if (typeof value === 'number') {
    // 后端 decimal.TryParse 不接受科学计数法（1e-7）- 强制十进制展开。
    // ⚠️ `'en-US'` 是承重的,不是漏掉的国际化:这里产出的是**发给后端的线缆字符串**,
    // 必须是不变文化格式(`.` 作小数点、不分组)。跟随界面语言会让 `fr` 发出 `1,5`
    // 而后端按不变文化解析 - 静默存错值。界面语言在这一行是 bug 不是特性。
    return value.toLocaleString('en-US', { useGrouping: false, maximumFractionDigits: 20 })
  }
  return String(value)
}

function hydrate(group: SettingsCenterGroupDto): void {
  for (const field of group.fields) {
    const parsed = parseValue(field)
    form[field.key] = parsed
    snapshot[field.key] = parsed
    delete errors[field.key]
  }
  stale.value = false
}

watch(() => props.group, hydrate, { immediate: true })

// dirty 与变更收集都比较「序列化后」的值：'' 与 null 等价，避免假 dirty，
// 更重要的是防止 Password 框误敲再清空后把 '' 序列化成 null 静默删除已存密钥。
function isFieldChanged(field: SettingsCenterFieldDto): boolean {
  return serializeValue(field, form[field.key] ?? null) !== serializeValue(field, snapshot[field.key] ?? null)
}

const dirty = computed(() => props.group.fields.some(isFieldChanged))

function setValue(field: SettingsCenterFieldDto, value: FieldValue): void {
  form[field.key] = value
  delete errors[field.key]
}

// 保存前客户端校验（与后端 ValidateFieldValue 同源规则的子集）：required /
// min-max / pattern。Password 例外：已存密钥（isSet）清空序列化为 null 语义是
// "不变更"，不会进 changed 集，故 required 检查不会误伤。
function validateField(field: SettingsCenterFieldDto, serialized: string | null): string | null {
  const v = (key: string, params?: Record<string, unknown>) =>
    interpolate(t(`admin.modules.system.settings.validation.${key}`), params)

  if (serialized == null) return field.isRequired ? v('required') : null

  if (field.type === 'Int' || field.type === 'Decimal') {
    const n = Number(serialized)
    if (field.min != null && n < field.min) return v('min', { min: field.min })
    if (field.max != null && n > field.max) return v('max', { max: field.max })
  }

  if ((field.type === 'String' || field.type === 'Text') && field.pattern && serialized.length > 0) {
    try {
      if (!new RegExp(`^(?:${field.pattern})$`).test(serialized)) return v('pattern')
    } catch {
      // .NET-only regex syntax the JS engine can't parse - the backend still validates.
    }
  }

  // Duration: canonical TimeSpan string (d.hh:mm:ss / hh:mm:ss). Pre-check only;
  // the backend's TimeSpan.TryParse is the authority for any edge form.
  if (field.type === 'Duration' && serialized.length > 0 && !TIMESPAN_RE.test(serialized)) {
    return v('duration')
  }

  return null
}

// Accepts the common TimeSpan forms: hh:mm, hh:mm:ss[.fffffff], [d.]hh:mm:ss.
const TIMESPAN_RE = /^-?(\d+\.)?\d{1,2}:\d{2}(:\d{2}(\.\d{1,7})?)?$/

// Play the currently-selected chat sound preset (silent for 'None' / unknown).
function previewSound(field: SettingsCenterFieldDto): void {
  const v = form[field.key]
  if (typeof v === 'string') playSoundEffect(v)
}

function onDiscard(): void {
  for (const field of props.group.fields) form[field.key] = snapshot[field.key] ?? null
}

async function onSave(): Promise<void> {
  const changed: Record<string, string | null> = {}
  let hasErrors = false
  for (const field of props.group.fields) {
    if (!isFieldChanged(field)) continue
    const serialized = serializeValue(field, form[field.key] ?? null)
    const error = validateField(field, serialized)
    if (error) {
      errors[field.key] = error
      hasErrors = true
      continue
    }
    changed[field.key] = serialized
  }
  if (hasErrors) return
  if (Object.keys(changed).length === 0) return
  saving.value = true
  try {
    const updated = await props.saveGroup(props.group.key, changed)
    lastLocalWriteAt = Date.now()
    emit('updated', updated)
    message.success(t('admin.modules.system.settings.feedback.saved'))
  } catch (error) {
    message.error(error instanceof Error ? error.message : String(error))
  } finally {
    saving.value = false
  }
}

async function onReset(): Promise<void> {
  resetting.value = true
  try {
    const updated = await props.resetGroup(props.group.key)
    lastLocalWriteAt = Date.now()
    emit('updated', updated)
    message.success(t('admin.modules.system.settings.feedback.resetDone'))
  } catch (error) {
    message.error(error instanceof Error ? error.message : String(error))
  } finally {
    resetting.value = false
  }
}
</script>

<style scoped>
.t-settings-group {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.t-settings-group__stale {
  margin-bottom: 12px;
}
/* Subsections sit below the default fields; each collapsible section stacks its
   own fields with the same vertical rhythm as the default area. */
.t-settings-group__sub-fields {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
</style>
