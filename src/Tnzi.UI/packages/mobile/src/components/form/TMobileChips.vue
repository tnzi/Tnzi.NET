<script setup lang="ts">
/**
 * TMobileChips - a row of filter pills that scrolls sideways (iOS style): the
 * topics above a news list, the statuses above a list of orders.
 *
 * One choice by default (`v-model` is the chosen option's `value`); with
 * `multiple`, `v-model` is the array of chosen values and each pill toggles.
 * Each pill is a button with `aria-pressed`; the row is a group named by
 * `label`. An option's `count` is a number after its label, in quieter text;
 * its `color` puts a colour mark before the label (a category colour by name,
 * or any CSS colour); the `leading` slot replaces that mark.
 *
 * A pill is drawn 32px tall but takes touches 44px tall: the row keeps 6px
 * above and below it for that.
 *
 * The row never wraps: wider than the screen, it scrolls sideways under a
 * finger (no scroll bar), its first and last pills kept clear of the screen
 * edge by `inset` (the page's margin, 16px by default). A vertical move on it
 * still scrolls the page: only the browser's own sideways scrolling is used,
 * no touch handlers. A chosen pill out of view is scrolled into view when it
 * is chosen (and when the row mounts), inside the row only.
 *
 * Colours: the chosen pill takes the app's primary colour; at rest a pill is
 * a grey wash. Class hooks: `--tnzi-mobile-chip-bg`, `--tnzi-mobile-chip-text`,
 * `--tnzi-mobile-chip-active-bg`, `--tnzi-mobile-chip-active-text`.
 */
import { nextTick, onMounted, ref, watch } from 'vue';
import type { MobileChipOption } from '../types';
import { chipsAfterPress, isChipChosen, scrollLeftToShow } from '../../headless/chips';
import { MOBILE_CATEGORY_COLORS, mobileCategoryColor, type MobileCategoryColor } from '../../theme/variables';

defineOptions({ name: 'TMobileChips' });

const props = withDefaults(defineProps<{
  options: readonly MobileChipOption[];
  /** Names the row for screen readers ("Topics"). */
  label: string;
  /** Several chosen at once; `v-model` is then an array. */
  multiple?: boolean;
  /** Space before the first pill and after the last, matching the page's margin. */
  inset?: number | string;
}>(), { multiple: false, inset: 16 });

const model = defineModel<string | number | null | ReadonlyArray<string | number>>({ default: null });

defineSlots<{
  /** Before an option's label, in place of its colour mark. */
  leading?: (scope: { option: MobileChipOption; chosen: boolean }) => unknown;
}>();

const row = ref<HTMLElement | null>(null);

const CATEGORY_NAMES = new Set<string>(MOBILE_CATEGORY_COLORS);

/** A category colour name follows light and dark; anything else is used as it is. */
function markColor(color: string): string {
  return CATEGORY_NAMES.has(color) ? mobileCategoryColor(color as MobileCategoryColor) : color;
}

function press(option: MobileChipOption): void {
  if (option.disabled) return;
  model.value = chipsAfterPress(model.value, option.value, props.multiple);
}

function reveal(smooth: boolean): void {
  const scroller = row.value;
  if (!scroller) return;
  const chosen = scroller.querySelector<HTMLElement>('[aria-pressed="true"]');
  if (!chosen) return;
  const left = scrollLeftToShow(scroller.getBoundingClientRect(), chosen.getBoundingClientRect(), scroller.scrollLeft, insetPx());
  if (left === null) return;
  const reduce = typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (typeof scroller.scrollTo === 'function') scroller.scrollTo({ left, behavior: smooth && !reduce ? 'smooth' : 'auto' });
  else scroller.scrollLeft = left;
}

function insetPx(): number {
  return typeof props.inset === 'number' ? props.inset : Number.parseFloat(props.inset) || 0;
}

onMounted(() => reveal(false));
watch(model, () => void nextTick(() => reveal(true)), { deep: true });
</script>

<template>
  <div
    ref="row"
    class="tnzi-mobile-chips"
    role="group"
    :aria-label="props.label"
    :style="{ '--tnzi-mobile-chips-inset': typeof props.inset === 'number' ? `${props.inset}px` : props.inset }"
  >
    <button
      v-for="option in props.options"
      :key="option.value"
      type="button"
      class="tnzi-mobile-chip"
      :aria-pressed="isChipChosen(model, option.value)"
      :disabled="option.disabled"
      :data-value="option.value"
      @click="press(option)"
    >
      <slot name="leading" :option="option" :chosen="isChipChosen(model, option.value)">
        <span
          v-if="option.color"
          class="tnzi-mobile-chip__mark"
          :style="{ background: markColor(option.color) }"
          aria-hidden="true"
        />
      </slot>
      <span class="tnzi-mobile-chip__label">{{ option.label }}</span>
      <span v-if="typeof option.count === 'number'" class="tnzi-mobile-chip__count">{{ option.count }}</span>
    </button>
  </div>
</template>

<style>
/* The row scrolls sideways with no bar; its inset is padding, so the first
   and last pills scroll to the screen's margin, not under its edge. */
.tnzi-mobile-chips {
  display: flex;
  gap: 8px;
  overflow-x: auto;
  overflow-y: hidden;
  /* 6px above and below: a pill's touch area reaches 44px (see ::before). */
  padding: 6px var(--tnzi-mobile-chips-inset, 16px);
  scroll-padding-inline: var(--tnzi-mobile-chips-inset, 16px);
  scrollbar-width: none;
  -webkit-overflow-scrolling: touch;
  overscroll-behavior-x: contain;
}
.tnzi-mobile-chips::-webkit-scrollbar {
  display: none;
}
.tnzi-mobile-chip {
  position: relative;
  display: inline-flex;
  flex: none;
  align-items: center;
  gap: 6px;
  /* The engine's reset makes every button in the shell full width. */
  width: auto;
  height: 32px;
  margin: 0;
  padding: 0 14px;
  border: none;
  border-radius: 16px;
  background: var(--tnzi-mobile-chip-bg, rgba(127, 127, 127, 0.14));
  color: var(--tnzi-mobile-chip-text, inherit);
  font: inherit;
  font-size: 15px;
  line-height: 1;
  white-space: nowrap;
  cursor: pointer;
  -webkit-tap-highlight-color: transparent;
  transition: background-color 0.15s ease, color 0.15s ease;
}
/* The touch area: 6px above and below the drawn pill (44px in all). */
.tnzi-mobile-chip::before {
  content: '';
  position: absolute;
  inset: -6px 0;
}
.tnzi-mobile-chip__mark {
  flex: none;
  width: 10px;
  height: 10px;
  border-radius: 50%;
}
.tnzi-mobile-chip[aria-pressed='true'] .tnzi-mobile-chip__mark {
  box-shadow: 0 0 0 1.5px var(--tnzi-mobile-chip-active-text, #fff);
}
.tnzi-mobile-chip[aria-pressed='true'] {
  background: var(--tnzi-mobile-chip-active-bg, var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary)));
  color: var(--tnzi-mobile-chip-active-text, #fff);
}
.tnzi-mobile-chip:active:not(:disabled) {
  opacity: 0.7;
}
.tnzi-mobile-chip:disabled {
  opacity: 0.4;
  cursor: default;
}
.tnzi-mobile-chip:focus-visible {
  outline: 2px solid var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
  outline-offset: 2px;
}
.tnzi-mobile-chip__count {
  opacity: 0.6;
  font-variant-numeric: tabular-nums;
}
@media (prefers-reduced-motion: reduce) {
  .tnzi-mobile-chip {
    transition: none;
  }
}
</style>
