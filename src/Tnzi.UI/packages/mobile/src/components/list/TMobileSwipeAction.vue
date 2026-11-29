<script setup lang="ts">
/**
 * TMobileSwipeAction - a button revealed by swiping a list item sideways
 * (the `SwipeAction` part). Put it in the item's `#actions-right` /
 * `#actions-left` slot.
 */
import { EngineSwipeoutButton } from '../../engine/components';

defineOptions({ name: 'TMobileSwipeAction' });

const props = withDefaults(defineProps<{
  text?: string;
  /** Engine colour name (`red`, `orange`, `blue`, ...). */
  color?: string;
  /** Swiping all the way across triggers this action. */
  overswipe?: boolean;
  /** Close the item after the tap. */
  close?: boolean;
  /** Ask this question first (a confirm dialog); the action fires only on yes. */
  confirm?: string;
  /** Remove the item with an animation after the tap (and the confirm, if any). */
  delete?: boolean;
}>(), { text: undefined, color: undefined, overswipe: false, close: true, confirm: undefined, delete: false });

const emit = defineEmits<{ (e: 'click', event: Event): void }>();
defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EngineSwipeoutButton
    class="tnzi-mobile-swipe-action"
    :color="props.color"
    :overswipe="props.overswipe"
    :close="props.close && !props.delete"
    :delete="props.delete"
    :confirm-text="props.confirm"
    @click="(e: Event) => emit('click', e)"
  >
    <slot>{{ props.text }}</slot>
  </EngineSwipeoutButton>
</template>
