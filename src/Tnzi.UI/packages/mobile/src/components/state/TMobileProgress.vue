<script setup lang="ts">
/**
 * TMobileProgress - how much of something is used or done, as a thin bar
 * (the iOS progress view): a rounded track in the system fill with a fill in
 * the tone. `accent` (default) for progress and ordinary use, `warning` when
 * a limit is near, `danger` when it is reached. `value` is a percentage,
 * clamped to 0..100, so usage past its limit draws a full bar.
 *
 * It is a `role="progressbar"` when it has a `label` (what a screen reader
 * hears); without one it is decorative and hidden from the accessibility
 * tree, since the figures beside it usually say the same in words.
 *
 * Class hooks: `--tnzi-mobile-progress-track`, `--tnzi-mobile-progress-fill`.
 */
import { computed } from 'vue';
import type { MobileProgressTone } from '../types';

defineOptions({ name: 'TMobileProgress' });

const props = withDefaults(defineProps<{
  /** Percentage, clamped to 0..100. */
  value: number;
  tone?: MobileProgressTone;
  /** Thickness in px (default 4, as iOS draws it). */
  thickness?: number;
  /** Accessible name. Without it the bar is decorative. */
  label?: string;
}>(), { tone: 'accent', thickness: 4, label: undefined });

const percent = computed(() => {
  const v = Number.isFinite(props.value) ? props.value : 0;
  return Math.min(100, Math.max(0, v));
});
</script>

<template>
  <div
    class="tnzi-mobile-progress"
    :class="`tnzi-mobile-progress--${props.tone}`"
    :style="{ height: `${props.thickness}px` }"
    :role="props.label ? 'progressbar' : undefined"
    :aria-label="props.label"
    :aria-valuenow="props.label ? Math.round(percent) : undefined"
    :aria-valuemin="props.label ? 0 : undefined"
    :aria-valuemax="props.label ? 100 : undefined"
    :aria-hidden="props.label ? undefined : 'true'"
  >
    <div class="tnzi-mobile-progress__fill" :style="{ width: `${percent}%` }" />
  </div>
</template>

<style scoped>
.tnzi-mobile-progress {
  --tnzi-mobile-progress-tone: var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
  position: relative;
  overflow: hidden;
  width: 100%;
  border-radius: 999px;
  background: var(--tnzi-mobile-progress-track, var(--tnzi-mobile-fill));
}
.tnzi-mobile-progress--warning {
  --tnzi-mobile-progress-tone: var(--tnzi-mobile-warning);
}
.tnzi-mobile-progress--danger {
  --tnzi-mobile-progress-tone: var(--tnzi-mobile-danger);
}
.tnzi-mobile-progress__fill {
  height: 100%;
  border-radius: inherit;
  background: var(--tnzi-mobile-progress-fill, var(--tnzi-mobile-progress-tone));
  transition: width 0.25s ease, background-color 0.25s ease;
}
@media (prefers-reduced-motion: reduce) {
  .tnzi-mobile-progress__fill {
    transition: none;
  }
}
</style>
