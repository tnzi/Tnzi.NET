<script setup lang="ts">
/**
 * TInputNumber - a number with a minus and a plus button either side: how many
 * articles a topic shows, a retry count, a quantity.
 *
 * The field is a spin button (`role="spinbutton"`): Up / Down step, Page Up /
 * Page Down step ten times, Home / End go to `min` / `max`. Typed text is read
 * when the field is left or Enter is pressed (a comma as the decimal point is
 * understood), kept inside `min` / `max` and on the decimals of `step`; text
 * that is not a number goes back to the value. Emptying the field gives null,
 * unless `required`, which puts the value back. The buttons are not tab stops
 * (the keys do the same) and are disabled at the ends.
 *
 * `unit` is a word after the number ("articles", "%"). Looks like a `.t-input`
 * and takes its tier; `class` and `style` go on the box, every other attribute
 * (`id`, `aria-*`, `name`) on the field, so it fits a `TField`'s slot.
 */
import { computed, ref, useAttrs, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import { useControlsText } from './controls-text'
import { normalizeNumber, parseNumberText, stepNumber } from './input-number'

defineOptions({ inheritAttrs: false })

const PAGE_STEPS = 10

const props = withDefaults(
  defineProps<{
    min?: number
    max?: number
    step?: number
    /** A word after the number ("articles", "%"). */
    unit?: string
    /** Emptying the field puts the value back instead of giving null. */
    required?: boolean
    placeholder?: string
    disabled?: boolean
    size?: ControlSize
    width?: FieldWidth
  }>(),
  { min: undefined, max: undefined, step: 1, unit: '', required: false, placeholder: '', disabled: false, size: undefined, width: undefined },
)

const value = defineModel<number | null>({ default: null })

const attrs = useAttrs()
const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)
const range = computed(() => ({ min: props.min, max: props.max, step: props.step }))
const text = ref('')

const shown = (v: number | null) => (v === null || !Number.isFinite(v) ? '' : String(v))
watch(value, (v) => (text.value = shown(v)), { immediate: true })

const atMin = computed(() => props.min !== undefined && value.value !== null && value.value <= props.min)
const atMax = computed(() => props.max !== undefined && value.value !== null && value.value >= props.max)

function fieldAttrs(): Record<string, unknown> {
  const { class: _class, style: _style, ...rest } = attrs
  return rest
}

function set(next: number | null): void {
  if (next !== value.value) value.value = next
  text.value = shown(next)
}

function commit(): void {
  const parsed = parseNumberText(text.value)
  if (parsed === null) set(props.required ? value.value : null)
  else if (Number.isNaN(parsed)) text.value = shown(value.value)
  else set(normalizeNumber(parsed, range.value))
}

function stepBy(steps: number): void {
  if (props.disabled) return
  commit()
  set(stepNumber(value.value, steps, range.value))
}

function onKeydown(event: KeyboardEvent): void {
  if (event.isComposing) return
  const moves: Record<string, () => void> = {
    ArrowUp: () => stepBy(1),
    ArrowDown: () => stepBy(-1),
    PageUp: () => stepBy(PAGE_STEPS),
    PageDown: () => stepBy(-PAGE_STEPS),
    Home: () => props.min !== undefined && set(props.min),
    End: () => props.max !== undefined && set(props.max),
    Enter: commit,
  }
  const move = moves[event.key]
  if (!move) return
  /* Enter commits and goes on to the form; Home / End without a bound move the caret. */
  if ((event.key === 'Home' && props.min === undefined) || (event.key === 'End' && props.max === undefined)) return
  if (event.key !== 'Enter') event.preventDefault()
  move()
}
</script>

<template>
  <div
    class="t-input-number t-input"
    :class="[attrs.class, { 'is-disabled': disabled }]"
    :style="[fieldWidthStyle(width), attrs.style as never]"
    :data-size="resolvedSize"
    :aria-invalid="fieldAttrs()['aria-invalid'] as never"
  >
    <button
      type="button"
      class="t-input-number__step"
      tabindex="-1"
      :aria-label="words.decrease"
      :disabled="disabled || atMin"
      data-step-down
      @click="stepBy(-1)"
    >
      <Icon icon="lucide:minus" aria-hidden="true" />
    </button>
    <input
      v-bind="fieldAttrs()"
      v-model="text"
      class="t-input-number__field"
      type="text"
      inputmode="decimal"
      autocomplete="off"
      role="spinbutton"
      :aria-valuenow="value ?? undefined"
      :aria-valuemin="min"
      :aria-valuemax="max"
      :aria-valuetext="value !== null && unit ? `${value} ${unit}` : undefined"
      :placeholder="placeholder"
      :disabled="disabled"
      @keydown="onKeydown"
      @blur="commit"
    />
    <span v-if="unit" class="t-input-number__unit" aria-hidden="true">{{ unit }}</span>
    <button
      type="button"
      class="t-input-number__step"
      tabindex="-1"
      :aria-label="words.increase"
      :disabled="disabled || atMax"
      data-step-up
      @click="stepBy(1)"
    >
      <Icon icon="lucide:plus" aria-hidden="true" />
    </button>
  </div>
</template>

<style scoped>
/* The `.t-input` box around a minus, the field (and its unit) and a plus;
   the buttons are squares 4px inside it. */
/* As wide as its content (a column of fields does not stretch it); `width` sets it. */
.t-input-number.t-input {
  display: inline-flex;
  align-self: flex-start;
  align-items: center;
  gap: 2px;
  width: auto;
  height: var(--_fh);
  padding: 0 3px;
}
.t-input-number.t-input:focus-within {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-input-number.t-input[aria-invalid='true']:focus-within {
  border-color: var(--tnzi-ai-focus-border-error);
  box-shadow: var(--tnzi-ai-focus-ring-error);
}
.t-input-number.is-disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
}
.t-input-number__step {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: calc(var(--_fh) - 8px);
  height: calc(var(--_fh) - 8px);
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-inner);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
}
.t-input-number__step:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-input-number__step:disabled {
  opacity: 0.4;
  cursor: default;
}
.t-input-number__step :deep(svg) {
  width: 14px;
  height: 14px;
}
.t-input-number__field {
  flex: 1 1 auto;
  width: 5ch;
  min-width: 3ch;
  height: 100%;
  padding: 0;
  border: none;
  outline: none;
  background: transparent;
  color: inherit;
  font: inherit;
  font-variant-numeric: tabular-nums;
  text-align: center;
}
.t-input-number__unit {
  flex: none;
  padding-inline-end: 4px;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-sm);
  white-space: nowrap;
}
</style>
