<script setup lang="ts">
/**
 * TMobileModelPicker - the phone's picker of an AI model and its thinking
 * effort, the counterpart of `@tnzi/ui-ai`'s `TModelPicker` with the same
 * model: the same options (`ModelChoiceOption` of `@tnzi/core/services/ai`),
 * the same default entries, the same `v-model` / `v-model:effort`, and the
 * same rule for when the effort is offered (`offersEffortChoice`: the model
 * offers at least one level).
 *
 * Trigger (`variant`):
 * - `row` (default): a list row, title `label` ("Model") and on its right
 *   "Model · Effort", with a chevron; put it in a `TMobileList`. Its `#media`
 *   slot is the row's leading icon, so it lines up with sibling rows that
 *   have one;
 * - `chip`: a pill "Model · Effort ⌄", for a prompt box or a toolbar.
 * The trigger text is "model · effort", or the model alone when no effort is
 * chosen, the model's default is chosen or the model offers none.
 *
 * Tapping it opens a bottom sheet with two levels, as the web menu has:
 * - the models (the default entry first when `defaultModelLabel` is given),
 *   each a 44px row with its description and a check on the current one;
 *   under them, in a group of its own, one "Thinking effort" row showing the
 *   chosen effort, with a chevron, whenever the current model offers efforts;
 * - tapping it pushes the efforts in place, under a back button: "Model
 *   default" first when `effortDefault` is set, then each effort with
 *   "Default" beside the model's default and one line of what it does.
 * With a single model and no default entry the sheet opens on the efforts.
 * Picking a model or an effort closes the sheet.
 *
 * The row's sheet lives inside the row's own `<li>` (teleported there once
 * the row is mounted), so the list's rows stay its only children and the
 * last row keeps its missing bottom divider.
 */
import { computed, ref, watch, type ComponentPublicInstance } from 'vue';
import {
  effortChoicesOf,
  modelChoiceName,
  resolveChosenEffort,
  resolveChosenModel,
  type ModelChoiceOption,
} from '@tnzi/core/services/ai';
import TMobileSheet from '../overlay/TMobileSheet.vue';
import TMobileListItem from '../list/TMobileListItem.vue';
import { useMobileI18n } from '../../i18n';

/* The trigger gets `class`, `style` and the rest; the sheet is not part of it. */
defineOptions({ name: 'TMobileModelPicker', inheritAttrs: false });

const props = withDefaults(defineProps<{
  models: ReadonlyArray<ModelChoiceOption>;
  /** The selected model id. Null: the default entry when there is one, else the first model. */
  modelValue?: string | null;
  /** The selected effort (`v-model:effort`). Null: the model's default, or none chosen. */
  effort?: string | null;
  /** `row`: a list row (put it in a `TMobileList`). `chip`: a pill. */
  variant?: 'row' | 'chip';
  /** Offer a default model entry first, with this label; it stands for null. */
  defaultModelLabel?: string | null;
  /** The model the default entry stands for: named under the entry, its efforts offered while it is chosen. */
  defaultModelId?: string | null;
  /** Offer "Model default" first in the efforts (a string replaces the label); it stands for null. */
  effortDefault?: boolean | string;
  /** The row's title and the picker's accessible name (default the localised "Model"). */
  label?: string;
  disabled?: boolean;
}>(), {
  modelValue: null,
  effort: null,
  variant: 'row',
  defaultModelLabel: null,
  defaultModelId: null,
  effortDefault: false,
  label: undefined,
  disabled: false,
});

defineSlots<{
  /** `row` only: the row's leading icon or avatar (the list row's `media`). */
  media?: () => unknown;
}>();

const emit = defineEmits<{
  (e: 'update:modelValue', modelId: string | null): void;
  (e: 'update:effort', effort: string | null): void;
}>();

const { t } = useMobileI18n();

/** A localised word by the runtime's value, or the value itself when the locale has none. */
function lookup(group: 'effortNames' | 'effortHints', value: string): string | null {
  const key = `modelPicker.${group}.${value}`;
  const text = t(key);
  return text && text !== key ? text : null;
}
const effortName = (value: string): string => lookup('effortNames', value) ?? value;

const hasModelDefault = computed(() => !!props.defaultModelLabel);
const hasEffortDefault = computed(() => props.effortDefault !== false);
const modelById = (id: string | null | undefined) => (id ? (props.models.find((m) => m.id === id) ?? null) : null);

const current = computed(() => resolveChosenModel(props.models, props.modelValue, hasModelDefault.value));
const effortModel = computed(() => current.value ?? (hasModelDefault.value ? modelById(props.defaultModelId) : null));
const efforts = computed(() => effortChoicesOf(effortModel.value));
const chosenEffort = computed(() => resolveChosenEffort(effortModel.value, props.effort));

const pickerLabel = computed(() => props.label || t('modelPicker.model'));
const effortTitle = computed(() => t('modelPicker.effort'));
const effortDefaultLabel = computed(() =>
  typeof props.effortDefault === 'string' && props.effortDefault ? props.effortDefault : t('modelPicker.effortModelDefault'),
);
const modelText = computed(() => (current.value ? modelChoiceName(current.value) : (props.defaultModelLabel ?? '')));
const triggerText = computed(() =>
  chosenEffort.value ? `${modelText.value} · ${effortName(chosenEffort.value)}` : modelText.value,
);

interface Row {
  readonly key: string;
  readonly value: string | null;
  readonly name: string;
  readonly tag: string | null;
  readonly description: string | null;
  readonly checked: boolean;
}

const modelRows = computed<Row[]>(() => {
  const rows: Row[] = props.models.map((m) => ({
    key: `model:${m.id}`,
    value: m.id,
    name: modelChoiceName(m),
    tag: null,
    description: m.description ?? null,
    checked: m.id === current.value?.id,
  }));
  if (!hasModelDefault.value) return rows;
  const standsFor = modelById(props.defaultModelId);
  return [
    {
      key: 'model-default',
      value: null,
      name: props.defaultModelLabel ?? '',
      tag: null,
      description: standsFor ? modelChoiceName(standsFor) : null,
      checked: current.value === null,
    },
    ...rows,
  ];
});

const effortRows = computed<Row[]>(() => {
  if (!efforts.value.length) return [];
  const model = effortModel.value;
  const rows: Row[] = efforts.value.map((value) => ({
    key: `effort:${value}`,
    value,
    name: effortName(value),
    tag: value === model?.defaultEffort ? t('modelPicker.effortDefault') : null,
    description: lookup('effortHints', value),
    checked: value === chosenEffort.value,
  }));
  if (!hasEffortDefault.value) return rows;
  const fallback = model?.defaultEffort && efforts.value.includes(model.defaultEffort) ? model.defaultEffort : null;
  return [
    {
      key: 'effort-default',
      value: null,
      name: effortDefaultLabel.value,
      tag: null,
      description: fallback ? effortName(fallback) : null,
      checked: chosenEffort.value === null,
    },
    ...rows,
  ];
});

/* One model and efforts: the sheet is the effort list itself. */
const listsModels = computed(() => modelRows.value.length > 1 || !effortRows.value.length);
const effortRowValue = computed(() => {
  if (chosenEffort.value) return effortName(chosenEffort.value);
  return hasEffortDefault.value ? effortDefaultLabel.value : '';
});

/*
 * Where the sheet is rendered: in the row's `<li>`, not beside it. Beside it,
 * it is a child of the list's `<ul>` after the last row, and the list draws
 * that row's bottom divider. Until the row exists (and for the chip) it stays
 * in place; the engine takes it to the app root while it is open either way.
 */
const rowRef = ref<ComponentPublicInstance | null>(null);
const sheetHost = computed<HTMLElement | null>(() => {
  if (props.variant !== 'row') return null;
  const el = rowRef.value?.$el as unknown;
  return el instanceof HTMLElement ? el : null;
});

const opened = ref(false);
/** Which level the sheet shows: the models (with the effort row) or the efforts. */
const level = ref<'models' | 'efforts'>('models');
const showsEfforts = computed(() => level.value === 'efforts' || !listsModels.value);

/* A model without efforts has no effort level to stay on. */
watch(effortRows, (rows) => {
  if (!rows.length) level.value = 'models';
});

function show(): void {
  if (props.disabled) return;
  level.value = 'models';
  opened.value = true;
}

const sheetRef = ref<ComponentPublicInstance | null>(null);

/* A tap inside the sheet reaches the row it lives in (a simple list listens on the `<li>`): not a tap on the row. */
function onRowClick(event: Event): void {
  const sheetEl = sheetRef.value?.$el as unknown;
  if (sheetEl instanceof Node && event.target instanceof Node && sheetEl.contains(event.target)) return;
  show();
}

function chooseModel(id: string | null): void {
  opened.value = false;
  if (id !== (current.value?.id ?? null)) emit('update:modelValue', id);
}

function chooseEffort(value: string | null): void {
  opened.value = false;
  if (value !== chosenEffort.value) emit('update:effort', value);
}
</script>

<template>
  <TMobileListItem
    v-if="variant === 'row'"
    ref="rowRef"
    v-bind="$attrs"
    class="tnzi-mobile-model-picker"
    :title="pickerLabel"
    :after="triggerText"
    :link="!disabled"
    :disabled="disabled"
    @click="onRowClick"
  >
    <template v-if="$slots.media" #media><slot name="media" /></template>
  </TMobileListItem>
  <button
    v-else
    v-bind="$attrs"
    type="button"
    class="tnzi-mobile-model-picker tnzi-mobile-model-picker__chip"
    :disabled="disabled"
    :aria-label="`${pickerLabel}: ${triggerText}`"
    aria-haspopup="dialog"
    :aria-expanded="opened"
    @click="show"
  >
    <span class="tnzi-mobile-model-picker__chip-text">{{ triggerText }}</span>
    <svg class="tnzi-mobile-model-picker__chevron" viewBox="0 0 24 24" aria-hidden="true">
      <path d="m6 9 6 6 6-6" />
    </svg>
  </button>

  <Teleport :to="sheetHost ?? 'body'" :disabled="!sheetHost">
    <TMobileSheet ref="sheetRef" v-model:opened="opened" class="tnzi-mobile-model-picker__sheet" height="auto">
      <template #header>
        <div class="tnzi-mobile-model-picker__head">
          <button
            v-if="showsEfforts && listsModels"
            type="button"
            class="tnzi-mobile-model-picker__back"
            :aria-label="`${t('common.back')}: ${pickerLabel}`"
            @click="level = 'models'"
          >
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="m15 18-6-6 6-6" /></svg>
            <span>{{ pickerLabel }}</span>
          </button>
          <h2 class="tnzi-mobile-model-picker__title">{{ showsEfforts ? effortTitle : pickerLabel }}</h2>
        </div>
      </template>

      <div v-if="!showsEfforts" class="tnzi-mobile-model-picker__body">
        <div class="tnzi-mobile-model-picker__group" role="radiogroup" :aria-label="pickerLabel">
          <button
            v-for="row in modelRows"
            :key="row.key"
            type="button"
            role="radio"
            class="tnzi-mobile-model-picker__row"
            :aria-checked="row.checked"
            :data-picker-item="row.key"
            @click="chooseModel(row.value)"
          >
            <span class="tnzi-mobile-model-picker__text">
              <span class="tnzi-mobile-model-picker__name">{{ row.name }}</span>
              <span v-if="row.description" class="tnzi-mobile-model-picker__desc">{{ row.description }}</span>
            </span>
            <svg v-if="row.checked" class="tnzi-mobile-model-picker__check" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M20 6 9 17l-5-5" />
            </svg>
          </button>
        </div>
        <div v-if="effortRows.length" class="tnzi-mobile-model-picker__group">
          <button
            type="button"
            class="tnzi-mobile-model-picker__row"
            data-effort-row
            @click="level = 'efforts'"
          >
            <span class="tnzi-mobile-model-picker__name tnzi-mobile-model-picker__grow">{{ effortTitle }}</span>
            <span v-if="effortRowValue" class="tnzi-mobile-model-picker__value">{{ effortRowValue }}</span>
            <svg class="tnzi-mobile-model-picker__go" viewBox="0 0 24 24" aria-hidden="true"><path d="m9 18 6-6-6-6" /></svg>
          </button>
        </div>
      </div>

      <div v-else class="tnzi-mobile-model-picker__body">
        <div class="tnzi-mobile-model-picker__group" role="radiogroup" :aria-label="effortTitle">
          <button
            v-for="row in effortRows"
            :key="row.key"
            type="button"
            role="radio"
            class="tnzi-mobile-model-picker__row"
            :aria-checked="row.checked"
            :data-picker-item="row.key"
            :data-value="row.value ?? ''"
            @click="chooseEffort(row.value)"
          >
            <span class="tnzi-mobile-model-picker__text">
              <span class="tnzi-mobile-model-picker__name">
                {{ row.name }}<span v-if="row.tag" class="tnzi-mobile-model-picker__tag">{{ row.tag }}</span>
              </span>
              <span v-if="row.description" class="tnzi-mobile-model-picker__desc">{{ row.description }}</span>
            </span>
            <svg v-if="row.checked" class="tnzi-mobile-model-picker__check" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M20 6 9 17l-5-5" />
            </svg>
          </button>
        </div>
      </div>
    </TMobileSheet>
  </Teleport>
</template>

<style>
.tnzi-mobile-model-picker__chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  /* The engine's reset makes every button in the shell full width. */
  width: auto;
  max-width: 100%;
  min-height: 44px;
  margin: 0;
  padding: 0 12px;
  border: none;
  border-radius: 22px;
  background: transparent;
  color: inherit;
  font: inherit;
  font-size: 15px;
  cursor: pointer;
  -webkit-tap-highlight-color: transparent;
}
.tnzi-mobile-model-picker__chip:active:not(:disabled) {
  opacity: 0.6;
}
.tnzi-mobile-model-picker__chip:disabled {
  opacity: 0.4;
  cursor: default;
}
.tnzi-mobile-model-picker__chip-text {
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.tnzi-mobile-model-picker svg,
.tnzi-mobile-model-picker__sheet svg {
  flex: none;
  width: 16px;
  height: 16px;
  fill: none;
  stroke: currentColor;
  stroke-width: 2;
  stroke-linecap: round;
  stroke-linejoin: round;
}
.tnzi-mobile-model-picker__sheet {
  max-height: 85%;
}
.tnzi-mobile-model-picker__head {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 44px;
  padding: 0 16px;
}
.tnzi-mobile-model-picker__title {
  margin: 0;
  font-size: 17px;
  font-weight: 600;
}
.tnzi-mobile-model-picker__back {
  position: absolute;
  left: 8px;
  top: 0;
  display: inline-flex;
  align-items: center;
  gap: 2px;
  width: auto;
  height: 44px;
  margin: 0;
  padding: 0 8px;
  border: none;
  background: transparent;
  color: var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
  font: inherit;
  font-size: 17px;
  cursor: pointer;
}
.tnzi-mobile-model-picker__back svg {
  width: 22px;
  height: 22px;
}
.tnzi-mobile-model-picker__body {
  padding: 4px 16px calc(16px + env(safe-area-inset-bottom, 0px));
}
.tnzi-mobile-model-picker__group {
  overflow: hidden;
  margin-bottom: 16px;
  border-radius: var(--tnzi-mobile-list-radius, 10px);
  background: var(--tnzi-mobile-list-bg, rgba(127, 127, 127, 0.08));
}
.tnzi-mobile-model-picker__row {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  min-height: 44px;
  margin: 0;
  padding: 8px 16px;
  border: none;
  border-bottom: 1px solid var(--tnzi-mobile-list-border, rgba(127, 127, 127, 0.2));
  background: transparent;
  color: inherit;
  font: inherit;
  font-size: 17px;
  text-align: left;
  cursor: pointer;
  -webkit-tap-highlight-color: transparent;
}
.tnzi-mobile-model-picker__row:last-child {
  border-bottom: none;
}
.tnzi-mobile-model-picker__row:active {
  background: rgba(127, 127, 127, 0.15);
}
.tnzi-mobile-model-picker__row:focus-visible,
.tnzi-mobile-model-picker__back:focus-visible,
.tnzi-mobile-model-picker__chip:focus-visible {
  outline: 2px solid var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
  outline-offset: -2px;
}
.tnzi-mobile-model-picker__text {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
}
.tnzi-mobile-model-picker__grow {
  flex: 1;
  min-width: 0;
}
.tnzi-mobile-model-picker__name {
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
  color: var(--tnzi-mobile-list-title, inherit);
}
.tnzi-mobile-model-picker__tag {
  margin-left: 6px;
  font-size: 13px;
  opacity: 0.55;
}
.tnzi-mobile-model-picker__desc {
  font-size: 13px;
  line-height: 1.35;
  opacity: 0.6;
}
.tnzi-mobile-model-picker__value {
  color: var(--tnzi-mobile-list-after, rgba(127, 127, 127, 0.9));
}
.tnzi-mobile-model-picker__go {
  opacity: 0.4;
}
.tnzi-mobile-model-picker__sheet svg.tnzi-mobile-model-picker__check {
  width: 20px;
  height: 20px;
  color: var(--tnzi-mobile-primary, var(--tnzi-mobile-default-primary));
}
</style>
