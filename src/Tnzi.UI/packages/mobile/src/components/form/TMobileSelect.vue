<script setup lang="ts">
/**
 * TMobileSelect - a labelled choice row; put it in a `TMobileList`. Opens
 * the system picker (the wheel on iOS). `v-model` is the chosen option's
 * `value`.
 */
import { computed } from 'vue';
import { EngineListInput } from '../../engine/components';


import type { MobileSelectOption } from '../types';

defineOptions({ name: 'TMobileSelect' });

const props = withDefaults(defineProps<{
  label?: string;
  options: MobileSelectOption[];
  placeholder?: string;
  disabled?: boolean;
  name?: string;
}>(), { label: undefined, placeholder: undefined, disabled: false, name: undefined });

const model = defineModel<string | number | null>({ default: null });
defineSlots<{ media?: () => unknown; label?: () => unknown }>();

// <option> values are strings: index the options so a number comes back a number.
const selectedIndex = computed(() => {
  const index = props.options.findIndex(o => o.value === model.value);
  return index < 0 ? '' : String(index);
});

function onChange(event: Event): void {
  const raw = (event.target as HTMLSelectElement | null)?.value ?? '';
  const option = raw === '' ? undefined : props.options[Number(raw)];
  model.value = option ? option.value : null;
}
</script>

<template>
  <EngineListInput
    class="tnzi-mobile-select"
    type="select"
    :label="props.label"
    :disabled="props.disabled"
    :name="props.name"
    :value="selectedIndex"
    @change="onChange"
  >
    <template v-if="$slots.media" #media><slot name="media" /></template>
    <template v-if="$slots.label" #label><slot name="label" /></template>
    <option v-if="props.placeholder !== undefined" value="" disabled>{{ props.placeholder }}</option>
    <option v-for="(option, index) in props.options" :key="index" :value="String(index)" :disabled="option.disabled">
      {{ option.label }}
    </option>
  </EngineListInput>
</template>
