<script setup lang="ts">
/**
 * TMobileToggle - an on/off switch. In a list row, put it in the item's
 * `#after` slot. `v-model` is the state.
 *
 * `label` is the switch's accessible name (a row's title is not one: the
 * switch is its own control). Attributes: `class`, `style` and listeners go
 * to the switch (the root); the rest (`aria-*`, `data-*`, `id`...) go to
 * the checkbox inside it, which is what assistive technology reads.
 */
import { computed, onMounted, onUpdated, ref, useAttrs } from 'vue';
import { EngineToggle } from '../../engine/components';
import { splitFieldAttrs, syncElementAttrs } from '../field-attrs';

defineOptions({ name: 'TMobileToggle', inheritAttrs: false });

const props = withDefaults(defineProps<{
  disabled?: boolean;
  color?: string;
  name?: string;
  /** Accessible name of the switch ("Notifications"). */
  label?: string;
}>(), {
  disabled: false,
  color: undefined,
  name: undefined,
  label: undefined,
});

const model = defineModel<boolean>({ default: false });

const attrs = useAttrs();
const split = computed(() => splitFieldAttrs(attrs));
const fieldAttrs = computed(() => (props.label ? { 'aria-label': props.label, ...split.value.field } : split.value.field));
const engineRef = ref<{ $el?: Element } | null>(null);
let applied: string[] = [];
function applyFieldAttrs(): void {
  const root = engineRef.value?.$el ?? null;
  const input = root instanceof Element ? (root.matches('input') ? root : root.querySelector('input')) : null;
  applied = syncElementAttrs(input, fieldAttrs.value, applied);
}
onMounted(applyFieldAttrs);
onUpdated(applyFieldAttrs);
</script>

<template>
  <EngineToggle
    ref="engineRef"
    v-bind="split.root"
    class="tnzi-mobile-toggle"
    :checked="model"
    :disabled="props.disabled"
    :color="props.color"
    :name="props.name"
    @update:checked="(v: boolean) => (model = v)"
  />
</template>
