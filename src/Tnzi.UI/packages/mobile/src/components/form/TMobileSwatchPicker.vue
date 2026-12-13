<script setup lang="ts">
/**
 * TMobileSwatchPicker - one colour out of a small palette: a topic's colour, a
 * label's, a calendar's. `v-model` is the chosen option's `value`.
 *
 * Without `options` the palette is the package's category colours
 * (`--tnzi-mobile-color-*`, light and dark), named in the app's language; with
 * them, each option gives a `value`, a `label` and a `color` (any CSS colour,
 * or a category colour name).
 *
 * A radio group named by `label`: each swatch is a radio named by its
 * option's label ("Teal"), so the colour is never told by its look alone. The
 * arrow keys move the choice; the chosen swatch carries a ring and a check.
 * Swatches are 30px circles with a 44px touch area, wrapping onto more rows.
 */
import { computed, nextTick, ref } from 'vue';
import { useMobileI18n } from '../../i18n';
import { MOBILE_CATEGORY_COLORS, MOBILE_ON_COLOR, mobileCategoryColor, mobileOnCategoryColor, type MobileCategoryColor } from '../../theme/variables';
import type { MobileSwatchOption } from '../types';

defineOptions({ name: 'TMobileSwatchPicker' });

const props = withDefaults(defineProps<{
  options?: readonly MobileSwatchOption[];
  /** Names the group for screen readers ("Colour"). */
  label: string;
  disabled?: boolean;
}>(), { options: undefined, disabled: false });

const model = defineModel<string | null>({ default: null });

const { t } = useMobileI18n();
const CATEGORY_NAMES = new Set<string>(MOBILE_CATEGORY_COLORS);
function cssColor(color: string): string {
  return CATEGORY_NAMES.has(color) ? mobileCategoryColor(color as MobileCategoryColor) : color;
}

/** The check on a swatch: the option's own, else white or dark ink, whichever reads on that colour. */
function checkColorOf(option: MobileSwatchOption): string {
  if (option.checkColor) return option.checkColor;
  return CATEGORY_NAMES.has(option.color) ? mobileOnCategoryColor(option.color as MobileCategoryColor) : MOBILE_ON_COLOR;
}

const swatches = computed<MobileSwatchOption[]>(() =>
  props.options
    ? [...props.options]
    : MOBILE_CATEGORY_COLORS.map((name) => ({
        value: name,
        label: t(`colors.${name}`),
        color: name,
      })),
);

const enabled = computed(() => (props.disabled ? [] : swatches.value.filter((o) => !o.disabled)));
/** The group's one tab stop: the chosen swatch, or the first that can be chosen. */
const tabStop = computed(() => (enabled.value.find((o) => o.value === model.value) ?? enabled.value[0])?.value);

const root = ref<HTMLElement | null>(null);

function choose(option: MobileSwatchOption): void {
  if (props.disabled || option.disabled) return;
  model.value = option.value;
}

const KEY_STEP: Readonly<Record<string, number>> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };

function onKeydown(event: KeyboardEvent): void {
  const list = enabled.value;
  if (list.length === 0) return;
  const focused = (event.target as HTMLElement).closest<HTMLElement>('[data-value]')?.dataset.value;
  const index = list.findIndex((o) => o.value === focused);
  let next: number;
  if (event.key in KEY_STEP) next = (index + KEY_STEP[event.key]! + list.length) % list.length;
  else if (event.key === 'Home') next = 0;
  else if (event.key === 'End') next = list.length - 1;
  else return;
  event.preventDefault();
  const option = list[next]!;
  choose(option);
  void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-value="${CSS.escape(option.value)}"]`)?.focus());
}
</script>

<template>
  <div
    ref="root"
    class="tnzi-mobile-swatches"
    role="radiogroup"
    :aria-label="props.label"
    :aria-disabled="props.disabled ? 'true' : undefined"
    @keydown="onKeydown"
  >
    <button
      v-for="option in swatches"
      :key="option.value"
      type="button"
      role="radio"
      class="tnzi-mobile-swatch"
      :class="{ 'tnzi-mobile-swatch--chosen': option.value === model }"
      :aria-checked="option.value === model ? 'true' : 'false'"
      :aria-label="option.label"
      :tabindex="option.value === tabStop ? 0 : -1"
      :disabled="props.disabled || option.disabled"
      :data-value="option.value"
      :style="{ '--tnzi-mobile-swatch-color': cssColor(option.color) }"
      @click="choose(option)"
    >
      <svg v-if="option.value === model" class="tnzi-mobile-swatch__check" viewBox="0 0 16 16" aria-hidden="true">
        <path d="M3.5 8.5l3 3 6-7" fill="none" :stroke="checkColorOf(option)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
      </svg>
    </button>
  </div>
</template>

<style>
.tnzi-mobile-swatches {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  padding: 4px 12px;
}
/* The button is the 44px touch area; the colour is the 30px circle in it. */
.tnzi-mobile-swatch {
  position: relative;
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  /* The engine's reset makes every button in the shell full width. */
  width: 44px;
  height: 44px;
  margin: 0;
  padding: 0;
  border: none;
  background: none;
  cursor: pointer;
  -webkit-tap-highlight-color: transparent;
}
.tnzi-mobile-swatch::before {
  content: '';
  width: 30px;
  height: 30px;
  border-radius: 50%;
  background: var(--tnzi-mobile-swatch-color);
}
.tnzi-mobile-swatch--chosen::after {
  content: '';
  position: absolute;
  inset: 3px;
  border-radius: 50%;
  border: 2px solid var(--tnzi-mobile-swatch-color);
}
.tnzi-mobile-swatch__check {
  position: absolute;
  width: 16px;
  height: 16px;
}
.tnzi-mobile-swatch:disabled {
  opacity: 0.4;
  cursor: default;
}
.tnzi-mobile-swatch:focus-visible {
  outline: 2px solid var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
  outline-offset: -2px;
  border-radius: 50%;
}
</style>
