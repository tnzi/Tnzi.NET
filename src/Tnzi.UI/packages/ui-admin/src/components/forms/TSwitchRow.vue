<script setup lang="ts">
/**
 * `TSwitchRow` - one on/off setting: its name, an ⓘ with what it does, and
 * the switch at the right edge.
 *
 * ```vue
 * <TSwitchRow v-model:value="notify" label="Email me when a run fails" hint="Sent to the address on your profile." />
 * ```
 *
 * The name is part of the target: a click on it flips the switch (a click on
 * the ⓘ does not). `description` is a muted line under the name, for the rare
 * fact the person must see before choosing; anything else goes in `hint`.
 * `loading` shows the switch busy while a save is in flight. The default slot
 * replaces the switch with another control (a select, a button) so a list of
 * settings keeps one row shape.
 */
import { computed, getCurrentInstance, useSlots } from 'vue'
import { NSwitch } from 'naive-ui'
import THint from '../display/THint.vue'

defineOptions({ name: 'TSwitchRow' })

const props = withDefaults(
  defineProps<{
    value?: boolean
    label: string
    /** Supplementary information in an ⓘ after the name. */
    hint?: string
    /** A muted line under the name. */
    description?: string
    disabled?: boolean
    /** The switch shows busy and ignores clicks (a save in flight). */
    loading?: boolean
    /** Switch size. Default `small`, the size of the admin forms. */
    size?: 'small' | 'medium' | 'large'
  }>(),
  {
    value: false,
    hint: undefined,
    description: undefined,
    disabled: false,
    loading: false,
    size: 'small',
  },
)

const emit = defineEmits<{ (e: 'update:value', value: boolean): void }>()

defineSlots<{
  /** Replaces the switch. */
  default?: () => unknown
}>()

const slots = useSlots()
const uid = getCurrentInstance()?.uid ?? 0
const labelId = `t-switch-row-${uid}-label`
const inert = computed(() => props.disabled || props.loading)

function toggleFromLabel(): void {
  if (slots.default || inert.value) return
  emit('update:value', !props.value)
}
</script>

<template>
  <div class="t-switch-row" :class="{ 't-switch-row--disabled': props.disabled }">
    <div class="t-switch-row__text">
      <div class="t-switch-row__label">
        <span
          :id="labelId"
          class="t-switch-row__name"
          :class="{ 't-switch-row__name--toggle': !$slots.default && !inert }"
          @click="toggleFromLabel"
        >{{ props.label }}</span>
        <span v-if="props.hint" class="t-switch-row__hint"><THint :content="props.hint" :size="14" :aria-label="props.label" /></span>
      </div>
      <div v-if="props.description" class="t-switch-row__description">{{ props.description }}</div>
    </div>
    <div class="t-switch-row__control">
      <slot>
        <NSwitch
          :value="props.value"
          :disabled="props.disabled"
          :loading="props.loading"
          :size="props.size"
          :aria-labelledby="labelId"
          @update:value="(v: boolean) => { if (!props.loading) emit('update:value', v) }"
        />
      </slot>
    </div>
  </div>
</template>

<style scoped>
.t-switch-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  min-height: 36px;
  padding: 6px 0;
}
.t-switch-row__text {
  flex: 1 1 auto;
  min-width: 0;
}
/* The ⓘ stays beside the last word of a wrapped name: inline, not a flex item. */
.t-switch-row__label {
  font-size: 14px;
  line-height: 1.45;
  color: var(--tnzi-base-text);
}
.t-switch-row__name--toggle {
  cursor: pointer;
}
.t-switch-row__hint {
  display: inline-flex;
  margin-left: 4px;
  vertical-align: -2px;
}
.t-switch-row__description {
  margin-top: 2px;
  font-size: 12px;
  line-height: 1.5;
  color: var(--tnzi-base-text-muted);
}
.t-switch-row__control {
  flex: 0 0 auto;
  display: flex;
  align-items: center;
  gap: 8px;
}
.t-switch-row--disabled .t-switch-row__label {
  color: var(--tnzi-base-text-muted);
}
</style>
