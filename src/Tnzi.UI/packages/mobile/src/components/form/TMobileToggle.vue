<script setup lang="ts">
/**
 * TMobileToggle - an on/off switch. In a list row, put it in the item's
 * `#after` slot. `v-model` is the state.
 */
import { EngineToggle } from '../../engine/components';

defineOptions({ name: 'TMobileToggle' });

const props = withDefaults(defineProps<{ disabled?: boolean; color?: string; name?: string }>(), {
  disabled: false,
  color: undefined,
  name: undefined,
});

const model = defineModel<boolean>({ default: false });
</script>

<template>
  <EngineToggle
    class="tnzi-mobile-toggle"
    :checked="model"
    :disabled="props.disabled"
    :color="props.color"
    :name="props.name"
    @update:checked="(v: boolean) => (model = v)"
  />
</template>
