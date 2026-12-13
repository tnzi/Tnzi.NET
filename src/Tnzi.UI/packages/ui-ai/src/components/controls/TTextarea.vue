<script setup lang="ts">
/**
 * TTextarea - text on several lines: the native `<textarea>` in the package's
 * look (`.t-input`).
 *
 * `v-model` is the text. Inside a `TField` it takes the field's id, its
 * described-by line and its error state; outside one, `invalid`. `rows` is its
 * starting height; `autosize` grows it with the text up to `maxRows` lines,
 * then it scrolls. With `maxlength`, `showCount` puts "12 / 200" under it.
 *
 * `class` and `style` go on the textarea itself (or on the box holding it and
 * its count), every other attribute on the textarea.
 */
import { computed, onMounted, ref, toRef, useAttrs } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { useAutoGrowTextarea } from '../../headless/useAutoGrowTextarea'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import { useFieldContext } from './field-context'

defineOptions({ inheritAttrs: false })

const LINE_HEIGHT_EM = 1.5
const DEFAULT_LINE_PX = 21
const DEFAULT_FRAME_PX = 14

const props = withDefaults(
  defineProps<{
    placeholder?: string
    disabled?: boolean
    readonly?: boolean
    invalid?: boolean
    rows?: number
    /** Grow with the text, up to `maxRows` lines. */
    autosize?: boolean
    maxRows?: number
    maxlength?: number
    /** "12 / 200" under the field (needs `maxlength`). */
    showCount?: boolean
    size?: ControlSize
    width?: FieldWidth
  }>(),
  {
    placeholder: '',
    disabled: false,
    readonly: false,
    invalid: false,
    rows: 3,
    autosize: false,
    maxRows: 10,
    maxlength: undefined,
    showCount: false,
    size: undefined,
    width: undefined,
  },
)

const value = defineModel<string>({ default: '' })

const attrs = useAttrs()
const field = useFieldContext()
const resolvedSize = useControlSize(() => props.size)
const area = ref<HTMLTextAreaElement | null>(null)

/* The most it grows to: `maxRows` lines of the field's line height (1.5 of the
   tier's font size, about 21px at sm) and its padding and border. Read when
   it mounts; a page that changes the tier afterwards keeps the first height. */
function maxHeightOf(el: HTMLTextAreaElement | null): number {
  if (!el || typeof getComputedStyle === 'undefined') return props.maxRows * DEFAULT_LINE_PX + DEFAULT_FRAME_PX
  const style = getComputedStyle(el)
  const line = Number.parseFloat(style.lineHeight) || (Number.parseFloat(style.fontSize) || 14) * LINE_HEIGHT_EM
  const frame = ['paddingTop', 'paddingBottom', 'borderTopWidth', 'borderBottomWidth']
    .reduce((sum, key) => sum + (Number.parseFloat(style[key as 'paddingTop']) || 0), 0)
  return Math.round(line * props.maxRows + frame)
}
const grownText = computed(() => (props.autosize ? value.value : ''))
const ceiling = ref(props.maxRows * DEFAULT_LINE_PX + DEFAULT_FRAME_PX)
const resize = props.autosize ? useAutoGrowTextarea(area, toRef(() => grownText.value), () => ceiling.value) : null
onMounted(() => {
  if (!resize) return
  ceiling.value = maxHeightOf(area.value)
  resize()
})

const isInvalid = computed(() => props.invalid || Boolean(field?.invalid.value))
const counted = computed(() => props.showCount && props.maxlength !== undefined)

const areaAttrs = computed(() => {
  const { class: _class, style: _style, ...rest } = attrs
  return {
    id: field?.id,
    'aria-describedby': field?.describedBy.value,
    ...rest,
    'aria-invalid': (isInvalid.value ? 'true' : rest['aria-invalid']) as 'true' | 'false' | undefined,
  }
})

function onInput(event: Event): void {
  value.value = (event.target as HTMLTextAreaElement).value
}

defineExpose({ focus: () => area.value?.focus(), textarea: area })
</script>

<template>
  <span
    v-if="counted"
    class="t-textarea-box"
    :class="attrs.class"
    :style="[fieldWidthStyle(width), attrs.style as never]"
    :data-width="width === undefined ? undefined : ''"
  >
    <textarea
      ref="area"
      v-bind="areaAttrs"
      class="t-input"
      :data-size="resolvedSize"
      :value="value"
      :rows="rows"
      :maxlength="maxlength"
      :placeholder="placeholder || undefined"
      :disabled="disabled"
      :readonly="readonly"
      @input="onInput"
    />
    <span class="t-textarea-box__count" aria-hidden="true" data-textarea-count>{{ value.length }} / {{ maxlength }}</span>
  </span>
  <textarea
    v-else
    ref="area"
    v-bind="areaAttrs"
    class="t-input"
    :class="attrs.class"
    :style="[fieldWidthStyle(width), attrs.style as never]"
    :data-size="resolvedSize"
    :data-width="width === undefined ? undefined : ''"
    :value="value"
    :rows="rows"
    :maxlength="maxlength"
    :placeholder="placeholder || undefined"
    :disabled="disabled"
    :readonly="readonly"
    @input="onInput"
  />
</template>
