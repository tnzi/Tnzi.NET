<script setup lang="ts">
/**
 * TMobileInput - a labelled input row; put it in a `TMobileList`.
 * `v-model` is the text. `type="textarea"` gives a multi-line field.
 *
 * Attributes: `class`, `style` and listeners go to the row (the root);
 * every other attribute (`maxlength`, `autocapitalize`, `spellcheck`,
 * `enterkeyhint`, `autocorrect`, `data-*`, `aria-*`...) goes to the input
 * element itself, where the browser and the keyboard read them.
 */
import { computed, onMounted, onUpdated, ref, useAttrs } from 'vue';
import { EngineListInput } from '../../engine/components';
import { splitFieldAttrs, syncElementAttrs } from '../field-attrs';

defineOptions({ name: 'TMobileInput', inheritAttrs: false });

const props = withDefaults(defineProps<{
  label?: string;
  type?: string;
  placeholder?: string;
  /** Label sits inside the field and floats up on focus (Material style). */
  floatingLabel?: boolean;
  clearButton?: boolean;
  /** Shown under the field; set to show an error. */
  errorMessage?: string;
  info?: string;
  required?: boolean;
  disabled?: boolean;
  readonly?: boolean;
  inputmode?: string;
  autocomplete?: string;
  name?: string;
  resizable?: boolean;
}>(), {
  label: undefined,
  type: 'text',
  placeholder: undefined,
  floatingLabel: false,
  clearButton: false,
  errorMessage: undefined,
  info: undefined,
  required: false,
  disabled: false,
  readonly: false,
  inputmode: undefined,
  autocomplete: undefined,
  name: undefined,
  resizable: false,
});

const model = defineModel<string>({ default: '' });
const emit = defineEmits<{ (e: 'focus', event: FocusEvent): void; (e: 'blur', event: FocusEvent): void }>();
defineSlots<{ media?: () => unknown; label?: () => unknown; info?: () => unknown; default?: () => unknown }>();

const attrs = useAttrs();
const split = computed(() => splitFieldAttrs(attrs));
const engineRef = ref<{ $el?: Element } | null>(null);
let applied: string[] = [];
function applyFieldAttrs(): void {
  const field = engineRef.value?.$el?.querySelector?.('input, textarea, select') ?? null;
  applied = syncElementAttrs(field, split.value.field, applied);
}
onMounted(applyFieldAttrs);
onUpdated(applyFieldAttrs);
</script>

<template>
  <EngineListInput
    ref="engineRef"
    v-bind="split.root"
    class="tnzi-mobile-input"
    :label="props.label"
    :type="props.type"
    :placeholder="props.placeholder"
    :floating-label="props.floatingLabel"
    :clear-button="props.clearButton"
    :error-message="props.errorMessage"
    :error-message-force="!!props.errorMessage"
    :info="props.info"
    :required="props.required"
    :disabled="props.disabled"
    :readonly="props.readonly"
    :inputmode="props.inputmode"
    :autocomplete="props.autocomplete"
    :name="props.name"
    :resizable="props.resizable"
    :value="model"
    @update:value="(v: string) => (model = v)"
    @input:clear="model = ''"
    @focus="(e: FocusEvent) => emit('focus', e)"
    @blur="(e: FocusEvent) => emit('blur', e)"
  >
    <template v-if="$slots.media" #media><slot name="media" /></template>
    <template v-if="$slots.label" #label><slot name="label" /></template>
    <template v-if="$slots.info" #info><slot name="info" /></template>
    <slot />
  </EngineListInput>
</template>
