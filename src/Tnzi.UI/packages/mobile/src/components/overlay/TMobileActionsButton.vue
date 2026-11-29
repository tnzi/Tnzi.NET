<script setup lang="ts">
/** TMobileActionsButton - one button of an action sheet (the `ActionsButton` part). */
import { EngineActionsButton } from '../../engine/components';

defineOptions({ name: 'TMobileActionsButton' });

const props = withDefaults(defineProps<{
  text?: string;
  /** Engine colour name (`red` for destructive actions). */
  color?: string;
  bold?: boolean;
  disabled?: boolean;
}>(), { text: undefined, color: undefined, bold: false, disabled: false });

const emit = defineEmits<{ (e: 'click', event: Event): void }>();
defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EngineActionsButton
    class="tnzi-mobile-actions-button"
    :color="props.color"
    :strong="props.bold"
    :disabled="props.disabled"
    @click="(e: Event) => emit('click', e)"
  >
    <slot>{{ props.text }}</slot>
  </EngineActionsButton>
</template>
