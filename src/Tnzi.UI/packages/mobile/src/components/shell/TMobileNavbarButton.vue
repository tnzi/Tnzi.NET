<script setup lang="ts">
/**
 * TMobileNavbarButton - a button for the navbar's left or right side (the
 * `NavbarButton` part).
 *
 * - Icon button: put the icon in the default slot and give `label` (its
 *   accessible name). In the iOS theme it is the round Liquid Glass button.
 * - Text button: `text` ("Cancel", "Save"); `strong` for the main action.
 *   An icon in the slot together with `text` shows both.
 *
 * `openPanel` opens a drawer (`true` = the left one) on tap, the same as
 * `useMobileShell().openPanel(side)`; `closePanel` closes one. `click` still
 * fires. Use it in `TMobilePage`'s `#navbar-left` / `#navbar-right` or
 * `TMobileNavbar`'s `#left` / `#right`.
 */
import { computed } from 'vue';
import { EngineLink } from '../../engine/components';
import { useMobileShell } from '../../headless/mobile-shell';

// Attributes are bound explicitly, after the button's own, so a consumer's
// `aria-*` / `data-*` / `id` reach the button element and win over defaults.
defineOptions({ name: 'TMobileNavbarButton', inheritAttrs: false });

const props = withDefaults(defineProps<{
  /** Text of a text button. */
  text?: string;
  /** Accessible name (`aria-label`). Required for an icon button; defaults to `text`. */
  label?: string;
  /** Main action of the bar (bold text). */
  strong?: boolean;
  disabled?: boolean;
  /** Open this drawer on tap (`true` = left). */
  openPanel?: boolean | 'left' | 'right';
  /** Close this drawer on tap (`true` = left). */
  closePanel?: boolean | 'left' | 'right';
}>(), {
  text: undefined,
  label: undefined,
  strong: false,
  disabled: false,
  openPanel: false,
  closePanel: false,
});

const emit = defineEmits<{ (e: 'click', event: MouseEvent): void }>();
defineSlots<{ default?: () => unknown }>();

const shell = useMobileShell();
const iconOnly = computed(() => !props.text);
const ariaLabel = computed(() => props.label ?? props.text);

function side(value: boolean | 'left' | 'right'): 'left' | 'right' | null {
  if (value === false) return null;
  return value === true ? 'left' : value;
}

function onClick(event: MouseEvent): void {
  if (props.disabled) return;
  emit('click', event);
  const open = side(props.openPanel);
  const close = side(props.closePanel);
  if (open) shell?.openPanel(open);
  if (close) shell?.closePanel(close);
}
</script>

<template>
  <EngineLink
    :class="[
      'tnzi-mobile-navbar-button',
      iconOnly ? 'tnzi-mobile-navbar-button--icon' : 'tnzi-mobile-navbar-button--text',
      { 'tnzi-mobile-navbar-button--strong': props.strong },
    ]"
    :icon-only="iconOnly"
    :disabled="props.disabled"
    role="button"
    :aria-label="ariaLabel"
    :aria-disabled="props.disabled ? 'true' : undefined"
    v-bind="$attrs"
    @click="onClick"
  >
    <span v-if="$slots.default" class="tnzi-mobile-navbar-button__icon" aria-hidden="true"><slot /></span>
    <span v-if="props.text" class="tnzi-mobile-navbar-button__text">{{ props.text }}</span>
  </EngineLink>
</template>

<style>
.tnzi-mobile-navbar-button__icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  line-height: 0;
  font-size: var(--tnzi-mobile-navbar-icon-size, 22px);
}
.tnzi-mobile-navbar-button__icon > svg {
  width: 1em;
  height: 1em;
}
.tnzi-mobile-navbar-button__icon + .tnzi-mobile-navbar-button__text {
  margin-left: 4px;
}
.tnzi-mobile-navbar-button--strong {
  font-weight: 600;
}
</style>
