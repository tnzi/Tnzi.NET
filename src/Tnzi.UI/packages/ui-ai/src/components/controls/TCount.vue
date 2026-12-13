<script setup lang="ts">
/**
 * TCount - how many things a heading or a label covers, in the line after it
 * ("Files 12", "Members 4"): a plain number in quieter text, the same one
 * `TSegmented` and `TChip` show after their words. Not a call for attention;
 * a count that waits on the person is `TBadge`.
 *
 * `value` is shown whenever it is a number, 0 included, `max+` above `max`;
 * `label` is what a screen reader hears instead ("12 files"). It takes the
 * font size of the text it sits in.
 */
import { computed } from 'vue'

const props = withDefaults(defineProps<{ value: number; max?: number; label?: string }>(), { max: undefined, label: '' })

const text = computed(() => {
  const n = Math.max(0, Math.floor(props.value))
  return props.max !== undefined && n > props.max ? `${props.max}+` : n.toLocaleString()
})
</script>

<template>
  <span v-if="Number.isFinite(value)" class="t-count" data-count>
    <span :aria-hidden="label ? 'true' : undefined">{{ text }}</span>
    <span v-if="label" class="sr-only">{{ label }}</span>
  </span>
</template>

<style scoped>
.t-count {
  margin-left: 0.4em;
  color: var(--tnzi-ai-text-tertiary);
  font-weight: 400;
  font-variant-numeric: tabular-nums;
}
</style>
