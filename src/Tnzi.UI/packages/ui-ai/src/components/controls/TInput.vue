<script setup lang="ts">
/**
 * TInput - a one-line text field: the native `<input>` in the package's look
 * (`.t-input`), so autofill, IME, the phone's keyboards and `type` (email,
 * search, date, time, datetime-local, number) stay the browser's.
 *
 * `v-model` is the text. Inside a `TField` it takes the field's id, its
 * described-by line and its error state by itself; outside one, `invalid`
 * marks it in error. `icon` (or `#prefix`) goes before the text, `#suffix`
 * after it, `clearable` adds a clear button while there is text. `size` is the
 * tier (by default its scope's), `width` a named width, px or a CSS length.
 *
 * `class` and `style` go on the outer box, every other attribute (`id`, `name`,
 * `type`, `autocomplete`, `aria-*`, `maxlength`) on the `<input>`.
 */
import { computed, ref, useAttrs, useSlots } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import { useFieldContext } from './field-context'
import { useControlsText } from './controls-text'

defineOptions({ inheritAttrs: false })

const props = withDefaults(
  defineProps<{
    placeholder?: string
    disabled?: boolean
    readonly?: boolean
    /** Marks the field in error (`aria-invalid`); inside a `TField`, its `error` does. */
    invalid?: boolean
    /** An icon before the text (`#prefix` for anything else). */
    icon?: string
    /** A clear button while there is text; it empties the field and gives focus back. */
    clearable?: boolean
    size?: ControlSize
    width?: FieldWidth
  }>(),
  { placeholder: '', disabled: false, readonly: false, invalid: false, icon: '', clearable: false, size: undefined, width: undefined },
)

const value = defineModel<string>({ default: '' })
const emit = defineEmits<{ clear: [] }>()

defineSlots<{ prefix?: () => unknown; suffix?: () => unknown }>()

const attrs = useAttrs()
const slots = useSlots()
const field = useFieldContext()
const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)
const input = ref<HTMLInputElement | null>(null)

const boxed = computed(() => Boolean(props.icon || props.clearable || slots.prefix || slots.suffix))
const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value))

const inputAttrs = computed(() => {
  const { class: _class, style: _style, ...rest } = attrs
  return {
    id: field?.id,
    'aria-describedby': field?.describedBy.value,
    ...rest,
    'aria-invalid': (isInvalid.value ? 'true' : rest['aria-invalid']) as 'true' | 'false' | undefined,
  }
})

function onInput(event: Event): void {
  value.value = (event.target as HTMLInputElement).value
}

function clear(): void {
  value.value = ''
  emit('clear')
  input.value?.focus()
}

defineExpose({ focus: () => input.value?.focus(), input })
</script>

<template>
  <input
    v-if="!boxed"
    ref="input"
    v-bind="inputAttrs"
    class="t-input"
    :class="attrs.class"
    :style="[fieldWidthStyle(width), attrs.style as never]"
    :data-size="resolvedSize"
    :data-width="width === undefined ? undefined : ''"
    :value="value"
    :placeholder="placeholder || undefined"
    :disabled="disabled"
    :readonly="readonly"
    @input="onInput"
  />
  <span
    v-else
    class="t-input t-input-box"
    :class="[attrs.class, { 'is-invalid': isInvalid, 'is-disabled': disabled }]"
    :style="[fieldWidthStyle(width), attrs.style as never]"
    :data-size="resolvedSize"
    :data-width="width === undefined ? undefined : ''"
    @mousedown.self.prevent="input?.focus()"
  >
    <span v-if="icon || $slots.prefix" class="t-input-box__prefix">
      <slot name="prefix"><Icon :icon="icon" aria-hidden="true" /></slot>
    </span>
    <input
      ref="input"
      v-bind="inputAttrs"
      class="t-input-box__field"
      :value="value"
      :placeholder="placeholder || undefined"
      :disabled="disabled"
      :readonly="readonly"
      @input="onInput"
    />
    <button
      v-if="clearable && value && !disabled && !readonly"
      type="button"
      class="t-input-box__clear"
      :aria-label="words.clear"
      data-input-clear
      @click="clear"
    >
      <Icon icon="lucide:x" aria-hidden="true" />
    </button>
    <span v-if="$slots.suffix" class="t-input-box__suffix"><slot name="suffix" /></span>
  </span>
</template>
