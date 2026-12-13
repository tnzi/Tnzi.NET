<script setup lang="ts">
/**
 * TStatusTag - the state of a thing (a build, a run, a merge) in the app's one
 * status vocabulary (`status.ts`): its word, its colour and a dot, the same on
 * every page.
 *
 * `status` is one of `pending` / `running` / `success` / `attention` /
 * `failed` / `ended`; the tone and the dot come from it (`statusTone`), the
 * running dot pulses (still when reduced motion is asked for). The words are
 * the catalogue's ("Waiting", "In progress", ...); the default slot or `label`
 * replaces them with the page's own word ("Building", "Merged") while the
 * colour stays the status's. `dotOnly` shows the dot alone, for a dense row,
 * with the words for screen readers and as its tooltip.
 *
 * Read-only, like `TTag`; sizes as `TTag`'s.
 */
import { computed, useSlots } from 'vue'
import TTag from './TTag.vue'
import { useControlsText } from './controls-text'
import { statusTone, type StatusKind } from './status'
import { vTooltip } from '../../headless/tooltip'
import type { ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    status: StatusKind
    /** The page's own word for the state; the catalogue's word by default. */
    label?: string
    /** Only the dot, the words read by screen readers and shown as its tooltip. */
    dotOnly?: boolean
    size?: ControlSize
  }>(),
  { label: '', dotOnly: false, size: undefined },
)

defineSlots<{ default?: () => unknown }>()

const slots = useSlots()
const words = useControlsText()

const WORD_KEYS = {
  pending: 'statusPending',
  running: 'statusRunning',
  success: 'statusSuccess',
  attention: 'statusAttention',
  failed: 'statusFailed',
  ended: 'statusEnded',
} as const

const tone = computed(() => statusTone(props.status))
const word = computed(() => props.label || words.value[WORD_KEYS[props.status]])
</script>

<template>
  <span
    v-if="dotOnly"
    v-tooltip="word"
    class="t-status-tag t-status-tag--dot-only"
    :class="`t-status-tag--${tone}`"
    :data-status="status"
    role="img"
    :aria-label="word"
  >
    <span class="t-status-tag__dot" :class="{ 'is-running': status === 'running' }" aria-hidden="true" />
  </span>
  <TTag
    v-else
    class="t-status-tag"
    :class="{ 't-status-tag--running': status === 'running' }"
    :tone="tone"
    :size="size"
    dot
    :data-status="status"
  >
    <slot v-if="slots.default" />
    <template v-else>{{ word }}</template>
  </TTag>
</template>

<style scoped>
/* Never squeezed in a row: the name beside it gives way. */
.t-status-tag {
  flex-shrink: 0;
}
.t-status-tag--dot-only {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 14px;
  height: 14px;
}
.t-status-tag__dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--tnzi-ai-neutral);
}
.t-status-tag--info .t-status-tag__dot { background: var(--tnzi-ai-info); }
.t-status-tag--success .t-status-tag__dot { background: var(--tnzi-ai-success); }
.t-status-tag--warning .t-status-tag__dot { background: var(--tnzi-ai-warning); }
.t-status-tag--danger .t-status-tag__dot { background: var(--tnzi-ai-danger); }

/* Under way: the dot breathes. */
.t-status-tag__dot.is-running,
.t-status-tag--running :deep(.t-tag__dot) {
  animation: t-status-tag-pulse 1.6s ease-in-out infinite;
}
@keyframes t-status-tag-pulse {
  0%, 100% { opacity: 1; }
  50% { opacity: 0.35; }
}
@media (prefers-reduced-motion: reduce) {
  .t-status-tag__dot.is-running,
  .t-status-tag--running :deep(.t-tag__dot) {
    animation: none;
  }
}
</style>
