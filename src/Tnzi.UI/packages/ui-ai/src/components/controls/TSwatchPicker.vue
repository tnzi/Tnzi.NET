<script setup lang="ts" generic="T extends string">
/**
 * TSwatchPicker - one colour out of a small fixed palette: a topic's colour, a
 * label's, a calendar's.
 *
 * A radio group (`role="radiogroup"`, named by `label`): each swatch is a radio
 * named by its option's `label` ("Teal"), which is also its tooltip, so the
 * colour is never told by its look alone. The arrow keys move the choice
 * (wrapping), Home / End go to the ends, and Tab enters and leaves the group at
 * the chosen swatch. The chosen one carries a ring around it and a check mark,
 * in a colour that stands out on the swatch (`checkColor` per option when the
 * default white does not, e.g. on yellow).
 *
 * A swatch is a circle as tall as its tier (`size`, else its scope's: 28px at
 * `sm`). Without `options` it offers the package's palette
 * (`--tnzi-ai-palette-*`, values `red` ... `grey`, named in the interface's
 * language), so the colours a page stores are names that follow the theme.
 *
 * `custom` adds a last swatch for any colour: it opens a panel with the
 * system's colour picker and a hex field, and its choice is the value as
 * `#rrggbb`. While the value is not one of the options, that swatch shows it
 * and carries the check. A palette still comes first: `custom` is for the one
 * colour the palette lacks (a brand's).
 */
import { computed, nextTick, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { vTooltip } from '../../headless/tooltip'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import TPopover from '../overlay/TPopover.vue'
import { useControlsText } from './controls-text'
import { normalizeHex, paletteSwatches, readsDarkOn, type PaletteColor } from './palette'

export interface SwatchOption<V extends string = string> {
  readonly value: V
  /** The colour's name: the swatch's accessible name and tooltip. */
  readonly label: string
  /** Any CSS colour (a hex value, `var(--tnzi-ai-accent)`). */
  readonly color: string
  /** The check mark's colour on this swatch; white by default. */
  readonly checkColor?: string
  readonly disabled?: boolean
}

const props = withDefaults(
  defineProps<{
    /** The colours to choose from; the package's palette when unset. */
    options?: readonly SwatchOption<T>[]
    /** Names the group for screen readers. */
    label: string
    disabled?: boolean
    /** A last swatch for any colour (`#rrggbb`), through the system's picker or a hex field. */
    custom?: boolean
    size?: ControlSize
  }>(),
  { options: undefined, disabled: false, custom: false, size: undefined },
)

const value = defineModel<T | null>({ default: null })
const words = useControlsText()
const colorName = (color: PaletteColor) => words.value[`color${color[0]!.toUpperCase()}${color.slice(1)}` as 'colorRed']
const options = computed<readonly SwatchOption<T>[]>(
  () => props.options ?? (paletteSwatches(colorName) as unknown as readonly SwatchOption<T>[]),
)

/* The custom swatch: the value when it is none of the options. */
const customValue = computed(() =>
  value.value !== null && !options.value.some((o) => o.value === value.value) ? normalizeHex(value.value) : null,
)
const hexDraft = ref('')
watch(customValue, (hex) => (hexDraft.value = hex ?? ''), { immediate: true })
const hexInvalid = computed(() => hexDraft.value.trim() !== '' && normalizeHex(hexDraft.value) === null)

function chooseCustom(input: string): void {
  const hex = normalizeHex(input)
  if (!hex || props.disabled) return
  value.value = hex as T
}
const resolvedSize = useControlSize(() => props.size)
const root = ref<HTMLElement | null>(null)

const enabled = computed(() => (props.disabled ? [] : options.value.filter((o) => !o.disabled)))
/* The group's one tab stop: the chosen swatch, or the first that can be chosen. */
const tabStop = computed(() => {
  const chosen = enabled.value.find((o) => o.value === value.value)
  return (chosen ?? enabled.value[0])?.value
})

function choose(option: SwatchOption<T>): void {
  if (props.disabled || option.disabled) return
  value.value = option.value
}

function onKeydown(event: KeyboardEvent): void {
  const list = enabled.value
  if (list.length === 0) return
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
  choose(option)
  void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-value="${CSS.escape(option.value)}"]`)?.focus())
}
</script>

<template>
  <div
    ref="root"
    class="t-swatch-picker t-sized"
    :data-size="resolvedSize"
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
      class="t-swatch-picker__swatch"
      :class="{ 'is-selected': option.value === value }"
      :style="{ '--t-swatch': option.color, '--t-swatch-check': option.checkColor ?? '#fff' }"
      :aria-label="option.label"
      :aria-checked="option.value === value"
      :tabindex="option.value === tabStop ? 0 : -1"
      :disabled="disabled || option.disabled"
      :data-value="option.value"
      @click="choose(option)"
    >
      <Icon v-if="option.value === value" icon="lucide:check" class="t-swatch-picker__check" aria-hidden="true" />
    </button>
    <TPopover v-if="custom" :label="words.customColor" :width="220">
      <template #trigger="{ toggle, attrs }">
        <button
          v-bind="attrs"
          v-tooltip="customValue ? `${words.customColor}: ${customValue}` : words.customColor"
          type="button"
          class="t-swatch-picker__swatch t-swatch-picker__custom"
          :class="{ 'is-selected': !!customValue, 'is-empty': !customValue }"
          :style="customValue ? { '--t-swatch': customValue, '--t-swatch-check': readsDarkOn(customValue) ? '#1f1f1f' : '#fff' } : undefined"
          :aria-label="customValue ? `${words.customColor}: ${customValue}` : words.customColor"
          :disabled="disabled"
          data-swatch-custom
          @click="toggle"
        >
          <Icon v-if="customValue" icon="lucide:check" class="t-swatch-picker__check" aria-hidden="true" />
          <Icon v-else icon="lucide:plus" class="t-swatch-picker__plus" aria-hidden="true" />
        </button>
      </template>
      <div class="t-swatch-picker__panel">
        <input
          type="color"
          class="t-swatch-picker__native"
          :value="customValue ?? '#3e63dd'"
          :aria-label="words.customColor"
          data-swatch-native
          @input="chooseCustom(($event.target as HTMLInputElement).value)"
        />
        <input
          v-model="hexDraft"
          class="t-input t-swatch-picker__hex"
          data-size="sm"
          :aria-label="words.hexColor"
          :aria-invalid="hexInvalid || undefined"
          placeholder="#3e63dd"
          spellcheck="false"
          maxlength="7"
          data-swatch-hex
          @keydown.enter.prevent="chooseCustom(hexDraft)"
          @blur="chooseCustom(hexDraft)"
        />
      </div>
    </TPopover>
  </div>
</template>

<style scoped>
.t-swatch-picker {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 8px;
  /* Room for the chosen swatch's ring, outside the circle. */
  padding: 3px;
}
.t-swatch-picker__swatch {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--_h);
  height: var(--_h);
  padding: 0;
  border: none;
  border-radius: 50%;
  background: var(--t-swatch);
  /* A hairline inside, so a swatch as light as the page still has an edge. */
  box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--tnzi-ai-text) 12%, transparent);
  cursor: pointer;
  transition: transform var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-swatch-picker__swatch:hover:not(:disabled) {
  transform: scale(1.08);
}
/* Chosen: a ring in the text colour 2px outside the circle. */
.t-swatch-picker__swatch.is-selected {
  box-shadow:
    inset 0 0 0 1px color-mix(in srgb, var(--tnzi-ai-text) 12%, transparent),
    0 0 0 2px var(--tnzi-ai-surface),
    0 0 0 4px var(--tnzi-ai-text);
}
.t-swatch-picker__swatch:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 5px;
}
.t-swatch-picker__swatch:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-swatch-picker__custom.is-empty {
  background: conic-gradient(
    var(--tnzi-ai-palette-red),
    var(--tnzi-ai-palette-yellow),
    var(--tnzi-ai-palette-green),
    var(--tnzi-ai-palette-blue),
    var(--tnzi-ai-palette-purple),
    var(--tnzi-ai-palette-red)
  );
}
.t-swatch-picker__plus {
  width: 55%;
  height: 55%;
  padding: 1px;
  border-radius: 50%;
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
}
.t-swatch-picker__panel {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 8px;
}
.t-swatch-picker__native {
  flex: none;
  width: 36px;
  height: 28px;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: none;
  cursor: pointer;
}
.t-swatch-picker__hex {
  flex: 1;
  min-width: 0;
  font-family: var(--tnzi-ai-font-mono);
}
.t-swatch-picker__check {
  width: 55%;
  height: 55%;
  color: var(--t-swatch-check);
}
@media (prefers-reduced-motion: reduce) {
  .t-swatch-picker__swatch {
    transition: none;
  }
}
</style>
