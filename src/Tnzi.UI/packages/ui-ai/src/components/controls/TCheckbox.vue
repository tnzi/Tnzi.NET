<script setup lang="ts">
/**
 * TCheckbox - a box to tick and its words: the native checkbox in a label
 * (`.t-check`), so the whole line is the target and Space ticks it.
 *
 * `v-model` is the boolean. The words are `label` or the default slot;
 * `description` is a quieter line under them. `indeterminate` shows the mixed
 * state of a box that stands for several (ticking it gives `true`). `error`
 * marks it in error the way a `TField` does: the message under it in the danger
 * colour, announced (`role="alert"`), and the box `aria-invalid` and described
 * by it. `size` sets the box by the row it sits in (by default its scope's).
 *
 * `class` and `style` go on the label, every other attribute (`name`, `value`,
 * `id`, `aria-*`) on the `<input>`.
 */
import { computed, ref, useAttrs, useId, useSlots, watchEffect } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'

defineOptions({ inheritAttrs: false })

const props = withDefaults(
  defineProps<{
    label?: string
    description?: string
    indeterminate?: boolean
    disabled?: boolean
    /** A message under it, in the danger colour, announced; marks the box in error. */
    error?: string | null
    size?: ControlSize
  }>(),
  { label: '', description: '', indeterminate: false, disabled: false, error: null, size: undefined },
)

const checked = defineModel<boolean>({ default: false })

defineSlots<{ default?: () => unknown; description?: () => unknown }>()

const attrs = useAttrs()
const slots = useSlots()
const id = useId()
const resolvedSize = useControlSize(() => props.size)
const box = ref<HTMLInputElement | null>(null)

/* `indeterminate` is a property, never an attribute. */
watchEffect(() => {
  if (box.value) box.value.indeterminate = props.indeterminate
})

const describedBy = computed(() => {
  const ids = [props.description || slots.description ? `${id}-desc` : '', props.error ? `${id}-error` : '', attrs['aria-describedby'] as string | undefined]
  return ids.filter(Boolean).join(' ') || undefined
})

const inputAttrs = computed(() => {
  const { class: _class, style: _style, ...rest } = attrs
  return { ...rest, 'aria-describedby': describedBy.value, 'aria-invalid': (props.error ? 'true' : undefined) as 'true' | undefined }
})

function onChange(event: Event): void {
  checked.value = (event.target as HTMLInputElement).checked
}
</script>

<template>
  <span class="t-checkbox" :class="[attrs.class, { 'is-invalid': !!error, 'is-disabled': disabled }]" :style="attrs.style as never">
    <label class="t-check" :data-size="resolvedSize">
      <input
        ref="box"
        v-bind="inputAttrs"
        type="checkbox"
        :checked="checked"
        :disabled="disabled"
        @change="onChange"
      />
      <span class="t-checkbox__text">
        <span class="t-checkbox__label"><slot>{{ label }}</slot></span>
        <span v-if="description || $slots.description" :id="`${id}-desc`" class="t-checkbox__desc">
          <slot name="description">{{ description }}</slot>
        </span>
      </span>
    </label>
    <p v-if="error" :id="`${id}-error`" class="t-checkbox__error" role="alert">{{ error }}</p>
  </span>
</template>
