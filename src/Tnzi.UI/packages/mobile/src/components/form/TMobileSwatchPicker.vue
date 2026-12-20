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
 *
 * `custom` adds a last cell for a colour of the person's own: it opens the
 * system colour picker and the model becomes the colour picked (`#rrggbb`).
 * A model that matches no option shows in that cell, chosen.
 */
import { computed, nextTick, ref, watch } from 'vue';
import { useMobileI18n } from '../../i18n';
import { MOBILE_CATEGORY_COLORS, MOBILE_ON_COLOR, mobileCategoryColor, mobileOnCategoryColor, type MobileCategoryColor } from '../../theme/variables';
import type { MobileSwatchOption } from '../types';

defineOptions({ name: 'TMobileSwatchPicker' });

const props = withDefaults(defineProps<{
  options?: readonly MobileSwatchOption[];
  /** Names the group for screen readers ("Colour"). */
  label: string;
  disabled?: boolean;
  /** Add a "custom colour" cell that opens the system colour picker. */
  custom?: boolean;
  /** The custom cell's accessible name (default: the built-in "Custom colour"). */
  customLabel?: string;
}>(), { options: undefined, disabled: false, custom: false, customLabel: undefined });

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

/** The custom cell's key among the swatches (not a colour name nor a CSS colour, so no option's value). */
const CUSTOM_KEY = 'tnzi:custom';

/** The model is a colour of the person's own: not one of the options. */
const customChosen = computed(() =>
  props.custom && typeof model.value === 'string' && model.value !== '' && !swatches.value.some((o) => o.value === model.value),
);
/** The last colour of the person's own (shown in the custom cell). */
const customColor = ref<string | null>(null);
watch(customChosen, (chosen) => {
  if (chosen) customColor.value = model.value;
}, { immediate: true });
watch(model, (value) => {
  if (customChosen.value) customColor.value = value;
});

/** Dark ink on a light colour of the person's own, white on the rest (the check must read on it). */
function inkOn(color: string | null): string {
  const hex = hexOf(color);
  const [r, g, b] = [1, 3, 5].map((i) => Number.parseInt(hex.slice(i, i + 2), 16) / 255) as [number, number, number];
  return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.6 ? 'rgba(0, 0, 0, 0.8)' : MOBILE_ON_COLOR;
}

/** `#rrggbb` for the colour input, which takes nothing else. */
function hexOf(color: string | null): string {
  return color && /^#[0-9a-f]{6}$/i.test(color) ? color.toLowerCase() : '#000000';
}

const keys = computed<string[]>(() => {
  const list = props.disabled ? [] : swatches.value.filter((o) => !o.disabled).map((o) => o.value);
  return props.custom && !props.disabled ? [...list, CUSTOM_KEY] : list;
});
const chosenKey = computed(() => (customChosen.value ? CUSTOM_KEY : model.value));
/** The group's one tab stop: the chosen swatch, or the first that can be chosen. */
const tabStop = computed(() => (keys.value.find((k) => k === chosenKey.value) ?? keys.value[0]));

const root = ref<HTMLElement | null>(null);
const colorInput = ref<HTMLInputElement | null>(null);

function choose(option: MobileSwatchOption): void {
  if (props.disabled || option.disabled) return;
  model.value = option.value;
}

function openCustom(): void {
  if (props.disabled) return;
  const input = colorInput.value;
  if (!input) return;
  input.value = hexOf(customColor.value);
  const picker = input as HTMLInputElement & { showPicker?: () => void };
  try {
    if (typeof picker.showPicker === 'function') {
      picker.showPicker();
      return;
    }
  } catch {
    // Not allowed here (no user activation, or the browser has none): the click below opens it.
  }
  input.click();
}

function onCustomInput(event: Event): void {
  const value = (event.target as HTMLInputElement).value;
  if (!value) return;
  customColor.value = value;
  model.value = value;
}

const KEY_STEP: Readonly<Record<string, number>> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };

function onKeydown(event: KeyboardEvent): void {
  const list = keys.value;
  if (list.length === 0) return;
  const focused = (event.target as HTMLElement).closest<HTMLElement>('[data-value]')?.dataset.value;
  const index = list.findIndex((k) => k === focused);
  let next: number;
  if (event.key in KEY_STEP) next = (index + KEY_STEP[event.key]! + list.length) % list.length;
  else if (event.key === 'Home') next = 0;
  else if (event.key === 'End') next = list.length - 1;
  else return;
  event.preventDefault();
  const key = list[next]!;
  if (key === CUSTOM_KEY) {
    // Arriving on the custom cell chooses the person's last colour; with none yet, Enter or Space opens the picker.
    if (customColor.value) model.value = customColor.value;
  } else {
    const option = swatches.value.find((o) => o.value === key);
    if (option) choose(option);
  }
  void nextTick(() => root.value?.querySelector<HTMLElement>(`[data-value="${CSS.escape(key)}"]`)?.focus());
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
    <button
      v-if="props.custom"
      type="button"
      role="radio"
      class="tnzi-mobile-swatch tnzi-mobile-swatch--custom"
      :class="{ 'tnzi-mobile-swatch--chosen': customChosen, 'tnzi-mobile-swatch--custom-set': !!customColor }"
      :aria-checked="customChosen ? 'true' : 'false'"
      :aria-label="props.customLabel ?? t('colors.custom')"
      :tabindex="tabStop === CUSTOM_KEY ? 0 : -1"
      :disabled="props.disabled"
      :data-value="CUSTOM_KEY"
      :style="customColor ? { '--tnzi-mobile-swatch-color': customColor } : undefined"
      @click="openCustom"
    >
      <svg v-if="customChosen" class="tnzi-mobile-swatch__check" viewBox="0 0 16 16" aria-hidden="true">
        <path d="M3.5 8.5l3 3 6-7" fill="none" :stroke="inkOn(customColor)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
      </svg>
    </button>
    <input
      v-if="props.custom"
      ref="colorInput"
      type="color"
      class="tnzi-mobile-swatch__input"
      tabindex="-1"
      aria-hidden="true"
      :value="hexOf(customColor)"
      @input="onCustomInput"
      @change="onCustomInput"
    >
  </div>
</template>

<style>
.tnzi-mobile-swatches {
  position: relative;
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
.tnzi-mobile-swatch--custom::before {
  background: conic-gradient(#ff3b30, #ff9500, #ffcc00, #34c759, #00c7be, #007aff, #5856d6, #af52de, #ff2d55, #ff3b30);
}
/* A colour of the person's own: their colour in the middle, the rainbow round it says it is the custom cell. */
.tnzi-mobile-swatch--custom-set::before {
  background:
    radial-gradient(circle closest-side, var(--tnzi-mobile-swatch-color) 74%, var(--tnzi-mobile-list-bg, var(--tnzi-mobile-default-list-bg)) 74% 86%, transparent 86%),
    conic-gradient(#ff3b30, #ff9500, #ffcc00, #34c759, #00c7be, #007aff, #5856d6, #af52de, #ff2d55, #ff3b30);
}
.tnzi-mobile-swatch__input {
  position: absolute;
  width: 1px;
  height: 1px;
  margin: 0;
  padding: 0;
  border: 0;
  opacity: 0;
  pointer-events: none;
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
