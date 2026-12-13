<script setup lang="ts">
/**
 * TMobileDateTimeRow - a list row that edits a date, a time or both (iOS
 * Calendar's "Starts" row): the name on the left, the value as one or two
 * pills on the right. A tap on a pill opens the system's own date or time
 * picker. Put it in a `TMobileList`.
 *
 * `v-model` is local and zone-less, as the browser's inputs write it:
 * `YYYY-MM-DD` (`type="date"`), `HH:mm` (`time`) or `YYYY-MM-DDTHH:mm`
 * (`datetime`, two pills). In `datetime`, choosing one part first fills the
 * other with today or `defaultTime`. The pills show the value in the app's
 * language; an empty one reads "None". `clearable` adds a button that empties
 * the value. `min` / `max` are in the same format as the value.
 */
import { computed } from 'vue';
import { EngineListItem } from '../../engine/components';
import { useMobileI18n, mobileLocale } from '../../i18n';
import { formatDatePill, formatTimePill, joinDateTime, localDateString, splitDateTime } from '../../headless/date-time';
import type { MobileDateTimeType } from '../types';

defineOptions({ name: 'TMobileDateTimeRow' });

const props = withDefaults(defineProps<{
  title: string;
  type?: MobileDateTimeType;
  min?: string;
  max?: string;
  /** Time filled in when only the date is chosen (`datetime`). */
  defaultTime?: string;
  clearable?: boolean;
  disabled?: boolean;
}>(), { type: 'date', min: undefined, max: undefined, defaultTime: '09:00', clearable: false, disabled: false });

const model = defineModel<string | null>({ default: null });
const { t } = useMobileI18n();

const hasDate = computed(() => props.type !== 'time');
const hasTime = computed(() => props.type !== 'date');

const parts = computed(() => {
  if (props.type === 'datetime') return splitDateTime(model.value);
  if (props.type === 'date') return { date: model.value || null, time: null };
  return { date: null, time: model.value || null };
});
const bounds = computed(() => ({ min: splitDateTime(props.min), max: splitDateTime(props.max) }));

function boundOf(which: 'min' | 'max', part: 'date' | 'time'): string | undefined {
  const raw = props[which];
  if (!raw) return undefined;
  if (props.type === 'datetime') return bounds.value[which][part] ?? undefined;
  return raw;
}

const dateText = computed(() => (parts.value.date ? formatDatePill(parts.value.date, mobileLocale.value) : t('dateTimeRow.none')));
const timeText = computed(() => (parts.value.time ? formatTimePill(parts.value.time, mobileLocale.value) : t('dateTimeRow.none')));

function onInput(part: 'date' | 'time', event: Event): void {
  const value = (event.target as HTMLInputElement).value || null;
  if (props.type !== 'datetime') {
    model.value = value;
    return;
  }
  const next = { ...parts.value, [part]: value };
  // Emptying one part of a datetime empties it all: half a moment is none.
  model.value = value === null ? null : joinDateTime(next, localDateString(), props.defaultTime);
}

/** Desktop browsers open their picker only from its icon; ask for it on a click. */
function openPicker(event: Event): void {
  const input = event.currentTarget as HTMLInputElement & { showPicker?: () => void };
  try {
    input.showPicker?.();
  } catch {
    // Not allowed here (no user gesture, a cross-origin frame): the input still opens on its own.
  }
}
</script>

<template>
  <EngineListItem class="tnzi-mobile-datetime-row" :title="props.title" :disabled="props.disabled">
    <template #after>
      <span class="tnzi-mobile-datetime-row__pills">
        <label
          v-if="hasDate"
          class="tnzi-mobile-datetime-row__pill"
          :class="{ 'tnzi-mobile-datetime-row__pill--empty': !parts.date }"
        >
          {{ dateText }}
          <input
            class="tnzi-mobile-datetime-row__input"
            type="date"
            :value="parts.date ?? ''"
            :min="boundOf('min', 'date')"
            :max="boundOf('max', 'date')"
            :disabled="props.disabled"
            :aria-label="props.title"
            @change="onInput('date', $event)"
            @click="openPicker"
          >
        </label>
        <label
          v-if="hasTime"
          class="tnzi-mobile-datetime-row__pill"
          :class="{ 'tnzi-mobile-datetime-row__pill--empty': !parts.time }"
        >
          {{ timeText }}
          <input
            class="tnzi-mobile-datetime-row__input"
            type="time"
            :value="parts.time ?? ''"
            :min="boundOf('min', 'time')"
            :max="boundOf('max', 'time')"
            :disabled="props.disabled"
            :aria-label="props.title"
            @change="onInput('time', $event)"
            @click="openPicker"
          >
        </label>
        <button
          v-if="props.clearable && model && !props.disabled"
          type="button"
          class="tnzi-mobile-datetime-row__clear"
          :aria-label="t('dateTimeRow.clear')"
          @click="model = null"
        >
          <svg viewBox="0 0 20 20" aria-hidden="true">
            <circle cx="10" cy="10" r="9" />
            <path d="M7 7l6 6M13 7l-6 6" />
          </svg>
        </button>
      </span>
    </template>
  </EngineListItem>
</template>

<style>
.tnzi-mobile-datetime-row__pills {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}
.tnzi-mobile-datetime-row__pill {
  position: relative;
  display: inline-flex;
  align-items: center;
  min-height: 34px;
  padding: 0 11px;
  border-radius: 8px;
  background: var(--tnzi-mobile-datetime-pill-bg, var(--tnzi-mobile-fill));
  color: var(--tnzi-mobile-datetime-pill-text, var(--tnzi-mobile-text, inherit));
  font-size: var(--tnzi-mobile-font-body, 17px);
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}
.tnzi-mobile-datetime-row__pill--empty {
  color: var(--tnzi-mobile-text-secondary);
}
/* The input lies over the pill, invisible: a tap on the pill is a tap on the
   input, which is what opens the system picker on a phone. Its box reaches
   44px tall for the finger. */
.tnzi-mobile-datetime-row__input {
  position: absolute;
  inset: -5px 0;
  width: 100%;
  height: calc(100% + 10px);
  margin: 0;
  padding: 0;
  border: none;
  opacity: 0;
  cursor: pointer;
  -webkit-appearance: none;
  appearance: none;
}
.tnzi-mobile-datetime-row__clear {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: 44px;
  height: 44px;
  margin: 0 -10px 0 -6px;
  padding: 0;
  border: none;
  background: none;
  cursor: pointer;
}
.tnzi-mobile-datetime-row__clear svg {
  width: 20px;
  height: 20px;
}
.tnzi-mobile-datetime-row__clear circle {
  fill: var(--tnzi-mobile-text-tertiary);
}
.tnzi-mobile-datetime-row__clear path {
  stroke: var(--tnzi-mobile-list-bg, #fff);
  stroke-width: 1.8;
  stroke-linecap: round;
}
</style>
