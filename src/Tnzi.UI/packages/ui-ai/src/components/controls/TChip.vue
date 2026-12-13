<script setup lang="ts">
/**
 * TChip - a pill to press: a filter to turn on, a choice among a few, a
 * removable applied filter. A block control (the height of its size tier; its
 * scope's when unset), unlike `TTag`, which is a read-only mark.
 *
 * On its own it toggles `v-model:checked` (`aria-pressed`). Inside a
 * `TChipGroup` it is one of the group's choices, named by `value`: the group
 * decides whether it is checked (a radio in a single-choice group, a toggle
 * in a multiple one). `icon` goes before the words, `count` after them;
 * `closable` adds a remove button (emits `close`; Backspace or Delete on the
 * chip does the same), for an applied filter in a toolbar.
 *
 * Checked, it takes the accent's wash and text; at rest the grey wash.
 *
 * `readonly` makes it a pill that only shows (an applied filter shown in a
 * summary, a property): no button, no hover, nothing to press; `closable`
 * still gives it a remove button.
 */
import { computed, inject, onBeforeUnmount, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { CHIP_GROUP_KEY } from './chip-group'
import { fillText, useControlsText } from './controls-text'

const props = withDefaults(
  defineProps<{
    /** The words, when not in the default slot (and the remove button's name). */
    label?: string
    /** The choice it stands for in a `TChipGroup`. */
    value?: string
    icon?: string
    /** A number after the words (how many match). */
    count?: number
    closable?: boolean
    disabled?: boolean
    /** Only shows: a pill with nothing to press (its remove button, if `closable`, still works). */
    readonly?: boolean
    size?: ControlSize
  }>(),
  { label: '', value: undefined, icon: '', count: undefined, closable: false, disabled: false, readonly: false, size: undefined },
)

const checkedModel = defineModel<boolean>('checked', { default: false })
const emit = defineEmits<{ close: [] }>()

const group = inject(CHIP_GROUP_KEY, null)
const words = useControlsText()

const resolvedSize = useControlSize(() => props.size ?? group?.size.value)
const isDisabled = computed(() => props.disabled || (group?.disabled.value ?? false))
const inGroup = computed(() => Boolean(group && props.value !== undefined))
const isChecked = computed(() => (inGroup.value ? group!.isChecked(props.value!) : checkedModel.value))
const asRadio = computed(() => inGroup.value && !group!.multiple.value)
const mainEl = ref<HTMLElement | null>(null)

/* A radio group is one tab stop: the other chips are reached with the arrow keys. */
const tabIndex = computed(() => (asRadio.value && group!.tabStop.value !== props.value ? -1 : undefined))

if (group && props.value !== undefined) {
  const leave = group.register({ value: () => props.value!, disabled: () => isDisabled.value, element: () => mainEl.value })
  onBeforeUnmount(leave)
}

function press(): void {
  if (isDisabled.value) return
  if (inGroup.value) group!.toggle(props.value!)
  else checkedModel.value = !checkedModel.value
}

function onKeydown(event: KeyboardEvent): void {
  if (props.closable && !isDisabled.value && (event.key === 'Backspace' || event.key === 'Delete')) {
    event.preventDefault()
    emit('close')
  }
}
</script>

<template>
  <span
    class="t-chip t-sized"
    :data-size="resolvedSize"
    :class="{ 'is-checked': isChecked, 'is-disabled': isDisabled, 't-chip--closable': closable, 'is-readonly': readonly }"
    data-chip
  >
    <span v-if="readonly" class="t-chip__main" data-chip-readonly>
      <Icon v-if="icon" :icon="icon" class="t-chip__icon" aria-hidden="true" />
      <span class="t-chip__label"><slot>{{ label }}</slot></span>
      <span v-if="count !== undefined" class="t-chip__count">{{ count }}</span>
    </span>
    <button
      v-else
      ref="mainEl"
      type="button"
      class="t-chip__main"
      :role="asRadio ? 'radio' : undefined"
      :aria-checked="asRadio ? isChecked : undefined"
      :aria-pressed="asRadio ? undefined : isChecked"
      :tabindex="tabIndex"
      :data-value="inGroup ? value : undefined"
      :disabled="isDisabled"
      @click="press"
      @keydown="onKeydown"
    >
      <Icon v-if="icon" :icon="icon" class="t-chip__icon" aria-hidden="true" />
      <span class="t-chip__label"><slot>{{ label }}</slot></span>
      <span v-if="count !== undefined" class="t-chip__count">{{ count }}</span>
    </button>
    <button
      v-if="closable"
      type="button"
      class="t-chip__close"
      :aria-label="fillText(words.removeItem, { name: label })"
      :disabled="isDisabled"
      tabindex="-1"
      data-chip-close
      @click="emit('close')"
    >
      <Icon icon="lucide:x" aria-hidden="true" />
    </button>
  </span>
</template>

<style scoped>
.t-chip {
  display: inline-flex;
  flex: none;
  align-items: center;
  height: var(--_h);
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
  font-size: var(--_fs);
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-chip:not(.is-disabled):not(.is-readonly):hover {
  background: var(--tnzi-ai-fill-secondary-hover);
}
.t-chip.is-checked {
  background: var(--tnzi-ai-accent-soft);
  color: var(--tnzi-ai-accent-text);
}
.t-chip.is-disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
}
.t-chip__main {
  display: inline-flex;
  align-items: center;
  gap: var(--_gap);
  height: 100%;
  min-width: 0;
  padding: 0 var(--_px);
  border: none;
  border-radius: inherit;
  background: none;
  color: inherit;
  font: inherit;
  font-weight: var(--tnzi-ai-font-weight-control);
  line-height: 1;
  white-space: nowrap;
  cursor: pointer;
}
.t-chip--closable .t-chip__main {
  padding-right: var(--tnzi-ai-space-2xs);
}
.t-chip__main:disabled {
  cursor: default;
}
.t-chip__main:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-chip__icon {
  flex: none;
  font-size: var(--_icon);
}
.t-chip__label {
  overflow: hidden;
  text-overflow: ellipsis;
}
.t-chip__count {
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
.t-chip.is-checked .t-chip__count {
  color: inherit;
  opacity: 0.75;
}
.t-chip__close {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: calc(var(--_h) - 6px);
  height: calc(var(--_h) - 6px);
  margin-right: 3px;
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-pill);
  background: none;
  color: inherit;
  font-size: var(--_icon);
  opacity: 0.7;
  cursor: pointer;
}
.t-chip__close:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
  opacity: 1;
}
</style>
