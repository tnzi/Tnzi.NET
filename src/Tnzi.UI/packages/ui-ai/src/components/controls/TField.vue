<script setup lang="ts">
/**
 * TField - a labelled form field: the label above, the control in the default
 * slot, then either the error (in the danger colour, announced) or the hint.
 *
 * The slot receives `id` (put it on the control: the label's `for` points at
 * it), `describedBy` (the id of the line under it, for `aria-describedby`;
 * undefined when there is none) and `invalid` (for `aria-invalid`):
 *
 * ```vue
 * <TField label="Name" :error="nameError">
 *   <template #default="{ id, describedBy, invalid }">
 *     <input :id="id" v-model="name" class="t-input" :aria-describedby="describedBy" :aria-invalid="invalid" />
 *   </template>
 * </TField>
 * ```
 *
 * The package's own controls (`TInput`, `TTextarea`) read the same three
 * through `useFieldContext`, so they need no slot props:
 * `<TField label="Name" :error="nameError"><TInput v-model="name" /></TField>`.
 *
 * `tip` puts an "i" (`TInfoTip`) right after the label text, for what most
 * people skip (why it is asked, what happens with it); the `#label-end` slot
 * puts anything else there (a `TTag` "Optional", a link). Both sit beside the
 * `<label>`, not inside it: a button inside a label would also focus or toggle
 * the control when pressed.
 */
import { computed, useId } from 'vue'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import TInfoTip from './TInfoTip.vue'
import { provideFieldContext } from './field-context'

const props = withDefaults(
  defineProps<{
    label: string
    hint?: string
    error?: string | null
    /** Marks the label with an asterisk. The control's own `required` is the caller's. */
    required?: boolean
    /** The field's width (label, control and the line under it): a named width, px or a CSS length. */
    width?: FieldWidth
    /** Supplementary information behind an "i" right after the label. */
    tip?: string
  }>(),
  { hint: '', error: null, required: false, width: undefined, tip: '' },
)

const id = useId()
const describedBy = computed(() => (props.error || props.hint ? `${id}-desc` : undefined))
provideFieldContext({ id, describedBy, invalid: computed(() => !!props.error) })
</script>

<template>
  <div
    class="t-field"
    :class="{ 'is-invalid': !!error }"
    :style="fieldWidthStyle(width)"
    :data-width="width === undefined ? undefined : ''"
  >
    <div v-if="tip || $slots['label-end']" class="t-field__label-row">
      <label class="t-field__label" :for="id">
        {{ label }}<span v-if="required" class="t-field__required" aria-hidden="true">*</span>
      </label>
      <TInfoTip v-if="tip" :text="tip" size="tiny" />
      <slot name="label-end" />
    </div>
    <label v-else class="t-field__label" :for="id">
      {{ label }}<span v-if="required" class="t-field__required" aria-hidden="true">*</span>
    </label>
    <slot :id="id" :described-by="describedBy" :invalid="!!error" />
    <p v-if="error" :id="`${id}-desc`" class="t-field__error" role="alert">{{ error }}</p>
    <p v-else-if="hint" :id="`${id}-desc`" class="t-field__hint">{{ hint }}</p>
  </div>
</template>

<style scoped>
.t-field {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
}
.t-field__label-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  min-width: 0;
}
/* The "i" (22px) does not make the label's line taller than the label alone. */
.t-field__label-row :deep(.t-info-tip__button) {
  margin-block: -4px;
}
.t-field__label {
  font-size: var(--tnzi-ai-font-size-sm);
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
.t-field__required {
  margin-left: 2px;
  color: var(--tnzi-ai-danger);
}
.t-field__hint,
.t-field__error {
  margin: 0;
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 1.5;
  overflow-wrap: anywhere;
}
.t-field__hint {
  color: var(--tnzi-ai-text-tertiary);
}
.t-field__error {
  color: var(--tnzi-ai-danger);
}
</style>
