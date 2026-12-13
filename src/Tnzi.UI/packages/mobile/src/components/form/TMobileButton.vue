<script setup lang="ts">
/**
 * TMobileButton - a button in the content (not in a navbar: that is
 * `TMobileNavbarButton`).
 *
 * `variant` picks the role and with it the colours, all from
 * `--tnzi-mobile-button-*` variables:
 * - `primary`: filled with the accent colour (the one main action);
 * - `secondary`: a tinted fill with accent-coloured text;
 * - `danger`: filled red (deleting, leaving).
 * `size` (`small` / `medium` / `large`, default `medium` once `variant` or
 * `size` is given) sets the height: 32 / 44 / 50 px by default. A small
 * button is drawn small but still takes taps over 44 x 44 px around it: it
 * is wrapped in a `tnzi-mobile-button-target` box that passes a tap on the
 * margin to the button.
 *
 * Without `variant` and `size` the button is the plain one, styled by the
 * older switches (`fill`, `tonal`, `outline`, `large`, `small`, `color`);
 * those still apply on top of a variant.
 */
import { computed, ref } from 'vue';
import { EngineButton } from '../../engine/components';
import type { MobileButtonSize, MobileButtonVariant } from '../types';

defineOptions({ name: 'TMobileButton' });

const props = withDefaults(defineProps<{
  text?: string;
  /** Role and colours; see the component's description. */
  variant?: MobileButtonVariant;
  /** Height (`small` keeps a 44 px touch target). */
  size?: MobileButtonSize;
  /** As wide as its container. */
  block?: boolean;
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
  variant: undefined,
  size: undefined,
  block: false,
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

const sized = computed<MobileButtonSize | undefined>(() => props.size ?? (props.variant ? 'medium' : undefined));
const classes = computed(() => [
  'tnzi-mobile-button',
  {
    [`tnzi-mobile-button--${props.variant}`]: !!props.variant,
    [`tnzi-mobile-button--${sized.value}`]: !!sized.value,
    'tnzi-mobile-button--block': props.block,
  },
]);
const filled = computed(() => props.fill || props.variant === 'primary' || props.variant === 'danger');
const tinted = computed(() => props.tonal || props.variant === 'secondary');

const engineRef = ref<{ $el?: Element } | null>(null);

/** A tap on the small button's margin acts as a tap on the button (submit included). */
function onTargetClick(event: MouseEvent): void {
  const button = engineRef.value?.$el;
  if (!(button instanceof HTMLElement) || button.contains(event.target as Node)) return;
  if (props.disabled || props.loading) return;
  button.click();
}
</script>

<template>
  <span
    v-if="sized === 'small'"
    class="tnzi-mobile-button-target"
    :class="{ 'tnzi-mobile-button-target--block': props.block }"
    @click="onTargetClick"
  >
    <EngineButton
      ref="engineRef"
      :class="classes"
      :type="props.type"
      :fill="filled"
      :tonal="tinted"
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
  </span>
  <EngineButton
    v-else
    ref="engineRef"
    :class="classes"
    :type="props.type"
    :fill="filled"
    :tonal="tinted"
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

<style>
.tnzi-mobile-button-target {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 44px;
  min-height: 44px;
  vertical-align: middle;
  cursor: pointer;
}
.tnzi-mobile-button-target--block {
  display: flex;
  width: 100%;
}
.tnzi-mobile-button--block {
  width: 100%;
}
</style>
