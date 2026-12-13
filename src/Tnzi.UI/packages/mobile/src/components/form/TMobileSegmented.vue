<script setup lang="ts">
/**
 * TMobileSegmented - a row of mutually exclusive options. `v-model` is the
 * active option's `value`.
 *
 * Each option is a button with `aria-pressed` (the active one `true`); the row
 * is a group named by `label`. An option's `dot` puts a small mark in its
 * top-right corner (something new behind it), coloured by
 * `--tnzi-mobile-segmented-dot` (red by default). An option's box clips what
 * it holds, so a mark drawn in the `option` slot has to stay inside it.
 */
import { EngineButton, EngineSegmented } from '../../engine/components';
import type { MobileSegmentedOption } from '../types';

defineOptions({ name: 'TMobileSegmented' });

const props = withDefaults(defineProps<{
  options: MobileSegmentedOption[];
  /** Filled track with a raised active segment (iOS style). */
  strong?: boolean;
  round?: boolean;
  /** Names the row for screen readers ("View"). */
  label?: string;
}>(), { strong: true, round: false, label: undefined });

const model = defineModel<string | number | null>({ default: null });
defineSlots<{ option?: (scope: { option: MobileSegmentedOption; active: boolean }) => unknown }>();
</script>

<template>
  <EngineSegmented
    class="tnzi-mobile-segmented"
    :strong="props.strong"
    :round="props.round"
    tag="div"
    role="group"
    :aria-label="props.label"
  >
    <EngineButton
      v-for="option in props.options"
      :key="option.value"
      class="tnzi-mobile-segmented__option"
      role="button"
      :aria-pressed="option.value === model ? 'true' : 'false'"
      :aria-disabled="option.disabled ? 'true' : undefined"
      :active="option.value === model"
      :disabled="option.disabled"
      @click="model = option.value"
    >
      <slot name="option" :option="option" :active="option.value === model">{{ option.label }}</slot>
      <span v-if="option.dot" class="tnzi-mobile-segmented__dot" aria-hidden="true" />
    </EngineButton>
  </EngineSegmented>
</template>

<style>
.tnzi-mobile-segmented__dot {
  position: absolute;
  top: 5px;
  right: 7px;
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--tnzi-mobile-segmented-dot, var(--tnzi-mobile-color-red));
  pointer-events: none;
}
</style>
