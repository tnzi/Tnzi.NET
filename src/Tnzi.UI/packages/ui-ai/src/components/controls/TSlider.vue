<script setup lang="ts">
/**
 * TSlider - one value picked on a track between `min` and `max`, in steps of `step`: a volume, a threshold, a
 * temperature.
 *
 * It is the native `<input type="range">` in the package's look, so the keys are the platform's (arrows step, Page Up /
 * Page Down step further, Home / End go to the ends), touch and a screen reader work as everywhere, and a `<label>`
 * pointing at it names it. `v-model` changes while the thumb moves; `change` comes once it is let go (or a key is
 * released), for a value that is costly to apply. The value is kept on the track: inside the range and on a stop.
 *
 * `label` names it when no visible label is attached; `formatValue` words the value for a screen reader
 * (`aria-valuetext`: "40%", "2.5 s") and, with `showValue`, after the track. Inside a `TField` it takes the field's id,
 * its hint or error line and its error state. `size` names the row it sits in (`tiny` to `lg`); without one it takes
 * its scope's. `class` and `style` go on the box, every other attribute on the input.
 */
import { computed, useAttrs } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { useFieldContext } from './field-context'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import { sliderPercent, sliderRange, snapSliderValue } from './slider'

defineOptions({ inheritAttrs: false })

const props = withDefaults(
  defineProps<{
    min?: number
    max?: number
    step?: number
    /** Names the slider for screen readers when no visible label is attached to it. */
    label?: string
    /** The value in words, for screen readers and `showValue`. Default: the number. */
    formatValue?: ((value: number) => string) | null
    /** Show the value after the track. */
    showValue?: boolean
    disabled?: boolean
    /** Marks it in error (`aria-invalid`); inside a `TField`, its `error` does. */
    invalid?: boolean
    size?: ControlSize
    width?: FieldWidth
  }>(),
  {
    min: 0,
    max: 100,
    step: 1,
    label: '',
    formatValue: null,
    showValue: false,
    disabled: false,
    invalid: false,
    size: undefined,
    width: undefined,
  },
)

const value = defineModel<number>({ default: 0 })
const emit = defineEmits<{ change: [value: number] }>()

const attrs = useAttrs()
const field = useFieldContext()
const resolvedSize = useControlSize(() => props.size)

const range = computed(() => sliderRange(props.min, props.max, props.step))
const current = computed(() => snapSliderValue(value.value, range.value))
const percent = computed(() => sliderPercent(current.value, range.value))
const valueText = computed(() => (props.formatValue ? props.formatValue(current.value) : String(current.value)))
const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value))

const inputAttrs = computed(() => {
  const { class: _class, style: _style, ...rest } = attrs
  return {
    id: field?.id,
    'aria-describedby': field?.describedBy.value,
    'aria-label': props.label || undefined,
    ...rest,
    'aria-invalid': (isInvalid.value ? 'true' : rest['aria-invalid']) as 'true' | 'false' | undefined,
  }
})

function read(event: Event): number {
  return snapSliderValue(Number((event.target as HTMLInputElement).value), range.value)
}

function onInput(event: Event): void {
  const next = read(event)
  if (next !== value.value) value.value = next
}

function onChange(event: Event): void {
  emit('change', read(event))
}
</script>

<template>
  <span
    class="t-slider"
    :class="[attrs.class, { 'is-disabled': disabled, 'is-invalid': isInvalid }]"
    :style="[fieldWidthStyle(width), attrs.style as never, { '--_slider-fill': `${percent}%` }]"
    :data-size="resolvedSize"
  >
    <input
      v-bind="inputAttrs"
      type="range"
      class="t-slider__input"
      :min="range.min"
      :max="range.max"
      :step="range.step"
      :value="current"
      :disabled="disabled"
      :aria-valuetext="valueText"
      @input="onInput"
      @change="onChange"
    />
    <output v-if="showValue" class="t-slider__value" aria-hidden="true">{{ valueText }}</output>
  </span>
</template>

<style scoped>
.t-slider {
  --_slider-track: 4px;
  --_slider-thumb: 16px;
  --_slider-row: 28px;
  display: inline-flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  min-width: 80px;
  height: var(--_slider-row);
  font-size: var(--tnzi-ai-chat-font-size-label);
  color: var(--tnzi-ai-text);
}
.t-slider[data-size='tiny'] { --_slider-thumb: 12px; --_slider-row: 20px; }
.t-slider[data-size='sm'] { --_slider-thumb: 14px; --_slider-row: 24px; }
.t-slider[data-size='lg'] { --_slider-track: 6px; --_slider-thumb: 20px; --_slider-row: 36px; }
.t-slider__input {
  flex: 1 1 auto;
  min-width: 0;
  height: var(--_slider-row);
  margin: 0;
  padding: 0;
  background: transparent;
  cursor: pointer;
  appearance: none;
  -webkit-appearance: none;
}
.t-slider__input:focus { outline: none; }
.t-slider__input::-webkit-slider-runnable-track {
  height: var(--_slider-track);
  border-radius: var(--tnzi-ai-radius-pill);
  background: linear-gradient(
    to right,
    var(--tnzi-ai-accent) 0 var(--_slider-fill),
    var(--tnzi-ai-border-strong) var(--_slider-fill) 100%
  );
}
.t-slider__input::-moz-range-track {
  height: var(--_slider-track);
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-border-strong);
}
.t-slider__input::-moz-range-progress {
  height: var(--_slider-track);
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-accent);
}
.t-slider__input::-webkit-slider-thumb {
  width: var(--_slider-thumb);
  height: var(--_slider-thumb);
  margin-top: calc((var(--_slider-track) - var(--_slider-thumb)) / 2);
  border: 2px solid var(--tnzi-ai-accent);
  border-radius: 50%;
  background: var(--tnzi-ai-switch-knob);
  box-shadow: var(--tnzi-ai-shadow-sm);
  appearance: none;
  -webkit-appearance: none;
  transition: transform var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-slider__input::-moz-range-thumb {
  box-sizing: border-box;
  width: var(--_slider-thumb);
  height: var(--_slider-thumb);
  border: 2px solid var(--tnzi-ai-accent);
  border-radius: 50%;
  background: var(--tnzi-ai-switch-knob);
  box-shadow: var(--tnzi-ai-shadow-sm);
}
.t-slider__input:active::-webkit-slider-thumb { transform: scale(1.12); }
.t-slider__input:focus-visible::-webkit-slider-thumb {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-slider__input:focus-visible::-moz-range-thumb {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-slider.is-invalid .t-slider__input::-webkit-slider-thumb { border-color: var(--tnzi-ai-danger); }
.t-slider.is-invalid .t-slider__input::-moz-range-thumb { border-color: var(--tnzi-ai-danger); }
.t-slider.is-disabled { opacity: var(--tnzi-ai-disabled-opacity); }
.t-slider.is-disabled .t-slider__input { cursor: default; }
.t-slider__value {
  flex: none;
  min-width: 3ch;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-variant-numeric: tabular-nums;
  text-align: right;
}
@media (prefers-reduced-motion: reduce) {
  .t-slider__input::-webkit-slider-thumb { transition: none; }
}
</style>
