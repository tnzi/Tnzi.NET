<script setup lang="ts">
/**
 * TSpinner - a page or panel waiting on something it cannot draw yet: a ring
 * in the accent (as text, so a light brand colour still shows). `size` names
 * the row it sits in: `tiny` 12, `sm` 16, `md` 20, `lg` 24 (a page or a
 * panel); without one it takes its scope's. It never shrinks in a row.
 *
 * It is decoration (`aria-hidden`): the element around it says what is going
 * on (`aria-busy`, or a status with words).
 */
import { useControlSize, type ControlSize } from '../../headless/control-config'

const props = withDefaults(defineProps<{ size?: ControlSize }>(), { size: undefined })
const resolvedSize = useControlSize(() => props.size)
</script>

<template>
  <span class="t-spinner" :data-size="resolvedSize" aria-hidden="true" />
</template>

<style scoped>
.t-spinner {
  display: inline-block;
  flex: none;
  box-sizing: border-box;
  --_spin: 16px;
  width: var(--_spin);
  height: var(--_spin);
  border: 2px solid var(--tnzi-ai-border);
  border-top-color: var(--tnzi-ai-accent-text);
  border-radius: 50%;
  animation: t-spinner-turn 0.8s linear infinite;
}
.t-spinner[data-size='tiny'] {
  --_spin: 12px;
  border-width: 1.5px;
}
.t-spinner[data-size='md'] {
  --_spin: 20px;
}
.t-spinner[data-size='lg'] {
  --_spin: 24px;
}
@keyframes t-spinner-turn {
  to {
    transform: rotate(360deg);
  }
}
@media (prefers-reduced-motion: reduce) {
  .t-spinner {
    animation-duration: 2.4s;
  }
}
</style>
