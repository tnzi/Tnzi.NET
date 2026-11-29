<script setup lang="ts">
/**
 * TChipGroup - a row of `TChip`s that make one choice (`v-model` is the chosen
 * chip's `value`, or null) or several (`multiple`; `v-model` is the array of
 * values). A single-choice group is a radio group: pressing the chosen chip
 * again clears it unless `required`. `size` sets the chips' tier; they wrap
 * onto more lines when the row is too narrow (`nowrap` keeps one line that
 * scrolls sideways, for a toolbar).
 */
import { computed, provide } from 'vue'
import type { ControlSize } from '../../headless/control-config'
import { CHIP_GROUP_KEY } from './chip-group'

const props = withDefaults(
  defineProps<{
    multiple?: boolean
    /** A single-choice group always has a choice: pressing the chosen chip keeps it. */
    required?: boolean
    /** The group's accessible name. */
    label: string
    size?: ControlSize
    disabled?: boolean
    nowrap?: boolean
  }>(),
  { multiple: false, required: false, size: undefined, disabled: false, nowrap: false },
)

const model = defineModel<string | null | readonly string[]>({ default: null })

const chosen = computed<readonly string[]>(() => {
  const value = model.value
  if (Array.isArray(value)) return value
  return typeof value === 'string' ? [value] : []
})

provide(CHIP_GROUP_KEY, {
  multiple: computed(() => props.multiple),
  size: computed(() => props.size),
  disabled: computed(() => props.disabled),
  isSelected: (value) => chosen.value.includes(value),
  toggle(value) {
    if (props.multiple) {
      model.value = chosen.value.includes(value) ? chosen.value.filter((v) => v !== value) : [...chosen.value, value]
    } else if (chosen.value.includes(value)) {
      if (!props.required) model.value = null
    } else {
      model.value = value
    }
  },
})
</script>

<template>
  <div
    class="t-chip-group t-ai-scroll"
    :class="{ 't-chip-group--nowrap': nowrap }"
    :role="multiple ? 'group' : 'radiogroup'"
    :aria-label="label"
    data-chip-group
  >
    <slot />
  </div>
</template>

<style scoped>
.t-chip-group {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-width: 0;
}
.t-chip-group--nowrap {
  position: relative;
  flex-wrap: nowrap;
  overflow-x: auto;
  scrollbar-width: none;
}
</style>
