<script setup lang="ts">
/** TMobileButton - a button: plain, `fill`, `tonal` or `outline`; `large` / `small`; `loading` shows a spinner. */
import { EngineButton } from '../../engine/components';

defineOptions({ name: 'TMobileButton' });

const props = withDefaults(defineProps<{
  text?: string;
  fill?: boolean;
  tonal?: boolean;
  outline?: boolean;
  round?: boolean;
  large?: boolean;
  small?: boolean;
  loading?: boolean;
  disabled?: boolean;
  /** Engine colour name (`red`, `green`, ...); default the primary colour. */
  color?: string;
  /** `submit` inside a form. */
  type?: 'button' | 'submit' | 'reset';
}>(), {
  text: undefined,
  fill: false,
  tonal: false,
  outline: false,
  round: false,
  large: false,
  small: false,
  loading: false,
  disabled: false,
  color: undefined,
  type: 'button',
});

const emit = defineEmits<{ (e: 'click', event: MouseEvent): void }>();
defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EngineButton
    class="tnzi-mobile-button"
    :type="props.type"
    :fill="props.fill"
    :tonal="props.tonal"
    :outline="props.outline"
    :round="props.round"
    :large="props.large"
    :small="props.small"
    :preloader="props.loading"
    :loading="props.loading"
    :disabled="props.disabled || props.loading"
    :color="props.color"
    @click="(e: MouseEvent) => emit('click', e)"
  >
    <slot>{{ props.text }}</slot>
  </EngineButton>
</template>
