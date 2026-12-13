<template>
  <span class="t-unread-badge">
    <slot />
    <span
      v-if="visible"
      class="t-unread-badge__sup"
      :class="{ 't-unread-badge__sup--dot': dot }"
      aria-hidden="true"
    >{{ dot ? '' : label }}</span>
  </span>
</template>

<script setup lang="ts">
/**
 * Unread count over an avatar or icon.
 *
 * Deliberately not naive's NBadge: NBadge renders the number through a
 * slot-machine (one overflow-hidden column per digit, rolled with translateY)
 * inside a sup that is itself positioned with translateX(-50%) and scaled in.
 * Every count change creates and tears down composited layers, and older
 * Safari/WebKit paints those frames blank, so the badge flickered on each new
 * message (worse while the launcher icon next to it was animating).
 *
 * Here the number is plain text in a box positioned with top/right only: no
 * transform, no transition on change. The only motion is a one-off opacity
 * fade when the badge first appears.
 */
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    /** Unread count; nothing renders at 0 (unless `dot` with a positive count). */
    count: number
    /** Counts above this show as `max+`. */
    max?: number
    /** Show a plain dot instead of the number (e.g. a muted conversation). */
    dot?: boolean
  }>(),
  { max: 99, dot: false },
)

const visible = computed(() => props.count > 0)
const label = computed(() => (props.count > props.max ? `${props.max}+` : String(props.count)))
</script>

<style scoped>
.t-unread-badge {
  position: relative;
  display: inline-flex;
  flex-shrink: 0;
  vertical-align: middle;
}

.t-unread-badge__sup {
  position: absolute;
  top: var(--t-unread-badge-top, -6px);
  right: var(--t-unread-badge-right, -6px);
  z-index: 1;
  box-sizing: border-box;
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  border-radius: 9px;
  background: rgb(var(--tnzi-error-rgb, 224 64 64));
  /* A thin ring in the surface colour keeps the badge legible over avatars. */
  box-shadow: 0 0 0 1.5px var(--t-unread-badge-ring, var(--tnzi-container-bg, #fff));
  color: #fff;
  font-size: 11px;
  font-weight: 600;
  line-height: 18px;
  text-align: center;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
  -webkit-font-smoothing: antialiased;
  pointer-events: none;
  user-select: none;
}

.t-unread-badge__sup--dot {
  top: var(--t-unread-badge-dot-top, -3px);
  right: var(--t-unread-badge-dot-right, -3px);
  min-width: 10px;
  width: 10px;
  height: 10px;
  padding: 0;
  border-radius: 5px;
}

@media (prefers-reduced-motion: no-preference) {
  .t-unread-badge__sup {
    animation: t-unread-badge-in 0.18s ease-out;
  }
}

@keyframes t-unread-badge-in {
  from { opacity: 0; }
  to { opacity: 1; }
}
</style>
