<script setup lang="ts">
/**
 * TDivider - the line between parts of a page, a list or a conversation,
 * optionally with a few words on it ("Earlier", "Continued after a background
 * task").
 *
 * `variant` is `line` (a hairline, the default) or `wave` (the package's wavy
 * hairline, for a break in time rather than in topic). `label` (or the default
 * slot) puts the words on the line, in the tertiary text colour; `align`
 * places them at the `center` (default) or the `start`. A `separator` for
 * screen readers, named by its words.
 */
import { computed, useSlots } from 'vue'

const props = withDefaults(
  defineProps<{ label?: string; variant?: 'line' | 'wave'; align?: 'center' | 'start' }>(),
  { label: '', variant: 'line', align: 'center' },
)

const slots = useSlots()
const hasWords = computed(() => Boolean(props.label || slots.default))
</script>

<template>
  <div
    class="t-divider"
    :class="[`t-divider--${variant}`, `t-divider--${align}`, { 'has-label': hasWords }]"
    role="separator"
    :aria-label="label || undefined"
    data-divider
  >
    <span v-if="hasWords" class="t-divider__label"><slot>{{ label }}</slot></span>
  </div>
</template>

<style scoped>
.t-divider {
  display: flex;
  align-items: center;
  gap: 10px;
  margin: var(--tnzi-ai-space-sm) 0;
  color: var(--tnzi-ai-border-strong);
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 18px;
}
.t-divider::before,
.t-divider::after {
  content: '';
  flex: 1 1 0;
  min-width: 12px;
  height: 1px;
  background: var(--tnzi-ai-divider);
}
/* No words: one line. Words at the start: the line only after them. */
.t-divider:not(.has-label)::after,
.t-divider--start.has-label::before {
  display: none;
}
.t-divider--wave::before,
.t-divider--wave::after {
  height: 6px;
  background: currentColor;
  -webkit-mask: var(--tnzi-ai-wave) repeat-x left center / 12px 6px;
  mask: var(--tnzi-ai-wave) repeat-x left center / 12px 6px;
}
.t-divider__label {
  flex: none;
  max-width: 80%;
  color: var(--tnzi-ai-text-tertiary);
  text-align: center;
}
</style>
