<script setup lang="ts">
/** TMobileSegmented - a row of mutually exclusive options. `v-model` is the active option's `value`. */
import { EngineButton, EngineSegmented } from '../../engine/components';


import type { MobileSegmentedOption } from '../types';

defineOptions({ name: 'TMobileSegmented' });

const props = withDefaults(defineProps<{
  options: MobileSegmentedOption[];
  /** Filled track with a raised active segment (iOS style). */
  strong?: boolean;
  round?: boolean;
}>(), { strong: true, round: false });

const model = defineModel<string | number | null>({ default: null });
defineSlots<{ option?: (scope: { option: MobileSegmentedOption; active: boolean }) => unknown }>();
</script>

<template>
  <EngineSegmented class="tnzi-mobile-segmented" :strong="props.strong" :round="props.round" tag="div">
    <EngineButton
      v-for="option in props.options"
      :key="option.value"
      :active="option.value === model"
      :disabled="option.disabled"
      @click="model = option.value"
    >
      <slot name="option" :option="option" :active="option.value === model">{{ option.label }}</slot>
    </EngineButton>
  </EngineSegmented>
</template>
