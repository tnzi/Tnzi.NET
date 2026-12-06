<script setup lang="ts">
/**
 * @experimental
 * TComposerModelPicker - the model and thinking effort switch in the
 * composer's toolbar: `TModelPicker` with the borderless trigger, opening
 * upward (the composer sits at the bottom of the screen) and lined up with
 * the trigger's right edge.
 *
 * The trigger reads "model · effort" ("Opus 5.5 · High"), or the model alone
 * when no effort is chosen or the model offers none. Null or an unknown model
 * id is the first model; there are no default entries. Menu, submenu,
 * keyboard and touch rows are `TModelPicker`'s. `TChatApp` shows the picker
 * when it is given more than one model, or one model that offers efforts.
 */
import TModelPicker, { type ModelPickerOption } from './TModelPicker.vue'

/** A model of the composer's picker (`ChatModelDto` is one). */
export type ComposerModelOption = ModelPickerOption

withDefaults(
  defineProps<{
    models: ReadonlyArray<ComposerModelOption>
    /** The selected model id; the first model when null or unknown. */
    modelValue?: string | null
    /** The selected effort (`v-model:effort`); none chosen when null or not one the current model offers. */
    effort?: string | null
    disabled?: boolean
  }>(),
  {
    modelValue: null,
    effort: null,
    disabled: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [modelId: string]
  'update:effort': [effort: string]
}>()

/* Without default entries the picker never emits null. */
function onModel(id: string | null): void {
  if (id !== null) emit('update:modelValue', id)
}
function onEffort(value: string | null): void {
  if (value !== null) emit('update:effort', value)
}
</script>

<template>
  <TModelPicker
    class="t-composer-model-picker"
    variant="borderless"
    placement="top"
    align="right"
    :models="models"
    :model-value="modelValue"
    :effort="effort"
    :disabled="disabled"
    @update:model-value="onModel"
    @update:effort="onEffort"
  />
</template>
