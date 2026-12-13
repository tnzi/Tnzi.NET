<script setup lang="ts">
/**
 * TMobileSwipeAction - a button revealed by swiping a list item sideways
 * (the `SwipeAction` part). Put it in the item's `#actions-right` /
 * `#actions-left` slot.
 *
 * `color` is one of the engine's colour names (`red`, `orange`, `blue`, ...)
 * or one of the package's category colours the engine does not have (`gray`,
 * `mint`, `cyan`, `indigo`, `brown`), which follow light and dark. Grey uses
 * `--tnzi-mobile-swipe-gray`, darker than the category grey so its white
 * text stays readable; the text on the others is that colour's
 * `--tnzi-mobile-on-color-<name>`. The button's colours can be set outright with
 * `--tnzi-mobile-swipe-action-bg` / `-text` on it.
 */
import { computed } from 'vue';
import { EngineSwipeoutButton } from '../../engine/components';
import { mobileCategoryColor, mobileOnCategoryColor, type MobileCategoryColor } from '../../theme/variables';

/** Category colours the engine has no colour of its own for. */
const PACKAGE_COLORS: ReadonlySet<string> = new Set(['gray', 'mint', 'cyan', 'indigo', 'brown']);

defineOptions({ name: 'TMobileSwipeAction' });

const props = withDefaults(defineProps<{
  text?: string;
  /** Engine colour name (`red`, `orange`, `blue`, ...) or a category colour (`gray`, `mint`, ...). */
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

const packageColor = computed(() => (props.color && PACKAGE_COLORS.has(props.color) ? props.color : undefined));
const tint = computed(() => {
  const name = packageColor.value;
  if (!name) return undefined;
  if (name === 'gray') {
    return { '--tnzi-mobile-swipe-action-default-bg': 'var(--tnzi-mobile-swipe-gray)', '--tnzi-mobile-swipe-action-default-text': 'var(--tnzi-mobile-on-color)' };
  }
  return {
    '--tnzi-mobile-swipe-action-default-bg': mobileCategoryColor(name as MobileCategoryColor),
    '--tnzi-mobile-swipe-action-default-text': mobileOnCategoryColor(name as MobileCategoryColor),
  };
});
defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EngineSwipeoutButton
    class="tnzi-mobile-swipe-action"
    :class="{ 'tnzi-mobile-swipe-action--tinted': packageColor }"
    :style="tint"
    :color="packageColor ? undefined : props.color"
    :overswipe="props.overswipe"
    :close="props.close && !props.delete"
    :delete="props.delete"
    :confirm-text="props.confirm"
    @click="(e: Event) => emit('click', e)"
  >
    <slot>{{ props.text }}</slot>
  </EngineSwipeoutButton>
</template>
