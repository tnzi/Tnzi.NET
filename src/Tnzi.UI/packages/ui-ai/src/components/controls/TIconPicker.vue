<script setup lang="ts">
/**
 * TIconPicker - one icon out of a list the page gives: a group's icon, a
 * project's, a shortcut's.
 *
 * A radio group (`role="radiogroup"`, named by `label`) of square tiles, each
 * a radio named by its option's `label` (also its tooltip); a plain iconify
 * name as an option is named after the icon ("folder open" for
 * `lucide:folder-open`). The arrow keys move the choice (wrapping), Home / End
 * go to the ends, and Tab enters and leaves the group at the chosen tile, as
 * `TSwatchPicker` does. The value is the icon's iconify name.
 */
import { computed, nextTick, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { vTooltip } from '../../headless/tooltip'
import { iconOptionsOf, type IconPickerOption } from './icon-options'

const props = withDefaults(
  defineProps<{
    /** The icons to choose from: iconify names, or `{ value, label }`. */
    icons: readonly (string | IconPickerOption)[]
    /** Names the group for screen readers. */
    label: string
    disabled?: boolean
  }>(),
  { disabled: false },
)

const value = defineModel<string | null>({ default: null })
const options = computed(() => iconOptionsOf(props.icons))
const root = ref<HTMLElement | null>(null)

/* The group's one tab stop: the chosen tile, or the first. */
const tabStop = computed(() => (options.value.find((o) => o.value === value.value) ?? options.value[0])?.value)

function choose(icon: string): void {
  if (!props.disabled) value.value = icon
}

function onKeydown(event: KeyboardEvent): void {
  const list = options.value
  if (list.length === 0 || props.disabled) return
  const focused = (event.target as HTMLElement).closest<HTMLElement>('[data-value]')?.dataset.value
  const index = list.findIndex((o) => o.value === focused)
  let next: number
  if (event.key === 'ArrowRight' || event.key === 'ArrowDown') next = (index + 1) % list.length
  else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') next = (index - 1 + list.length) % list.length
  else if (event.key === 'Home') next = 0
  else if (event.key === 'End') next = list.length - 1
  else return
  event.preventDefault()
  const option = list[next]!
  choose(option.value)
  void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-value="${CSS.escape(option.value)}"]`)?.focus())
}
</script>

<template>
  <div
    ref="root"
    class="t-icon-picker"
    role="radiogroup"
    :aria-label="label"
    :aria-disabled="disabled || undefined"
    @keydown="onKeydown"
  >
    <button
      v-for="option in options"
      :key="option.value"
      v-tooltip="option.label"
      type="button"
      role="radio"
      class="t-icon-picker__tile"
      :class="{ 'is-selected': option.value === value }"
      :aria-label="option.label"
      :aria-checked="option.value === value"
      :tabindex="option.value === tabStop ? 0 : -1"
      :disabled="disabled"
      :data-value="option.value"
      @click="choose(option.value)"
    >
      <Icon :icon="option.value" aria-hidden="true" />
    </button>
  </div>
</template>

<style scoped>
.t-icon-picker {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}
.t-icon-picker__tile {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 36px;
  height: 36px;
  padding: 0;
  border: 1px solid transparent;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-xl);
  cursor: pointer;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-icon-picker__tile:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-icon-picker__tile.is-selected {
  border-color: var(--tnzi-ai-text);
  background: var(--tnzi-ai-fill-secondary-hover);
  color: var(--tnzi-ai-text);
}
.t-icon-picker__tile:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 2px;
}
.t-icon-picker__tile:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
</style>
