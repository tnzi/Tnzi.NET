<script setup lang="ts">
/**
 * TDateBadge - a day as a small block: the short month over the day of the
 * month ("11月" over "3", "Nov" over "3"), and with `weekday` the short weekday
 * under it. For a row of a ledger, a reminder, an event in a list.
 *
 * `date` is a `Date`, a timestamp or a string; a date-only string
 * (`2026-11-03`) is that calendar day wherever the reader is. The language is
 * `locale`, else the interface's, else the page's. It is a `<time>` whose
 * accessible name is the whole date.
 *
 * `tone` colours it from the tokens: `neutral` (the default, a grey wash),
 * `accent` (today, the next one), `success`, `warning`, `danger` (overdue).
 * `size` is a tier: the block is 32 / 40 / 48 / 56px wide (`tiny` ... `lg`),
 * its scope's when unset.
 */
import { computed, inject, ref } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { AI_LOCALE_KEY } from '../../i18n/key'
import { dateBadgeParts } from './date-badge'

export type DateBadgeTone = 'neutral' | 'accent' | 'success' | 'warning' | 'danger'

const props = withDefaults(
  defineProps<{
    date: string | number | Date
    weekday?: boolean
    tone?: DateBadgeTone
    locale?: string
    size?: ControlSize
  }>(),
  { weekday: false, tone: 'neutral', locale: undefined, size: undefined },
)

const resolvedSize = useControlSize(() => props.size)
const interfaceLocale = inject(AI_LOCALE_KEY, ref(undefined))
const lang = computed(
  () => props.locale ?? interfaceLocale.value ?? (typeof document === 'undefined' ? undefined : document.documentElement.lang || undefined),
)
const parts = computed(() => dateBadgeParts(props.date, lang.value))
</script>

<template>
  <time
    v-if="parts"
    class="t-date-badge"
    :class="[`t-date-badge--${tone}`, { 't-date-badge--weekday': weekday }]"
    :data-size="resolvedSize"
    :datetime="parts.iso"
    :aria-label="parts.full"
    role="img"
    data-date-badge
  >
    <span class="t-date-badge__month" aria-hidden="true">{{ parts.month }}</span>
    <span class="t-date-badge__day" aria-hidden="true">{{ parts.day }}</span>
    <span v-if="weekday" class="t-date-badge__weekday" aria-hidden="true">{{ parts.weekday }}</span>
  </time>
</template>

<style scoped>
.t-date-badge {
  /* The tier's block: its width, the day's size, the small lines' size. */
  --_db-w: 40px;
  --_db-day: var(--tnzi-ai-font-size-lg);
  --_db-small: var(--tnzi-ai-font-size-2xs);
  display: inline-flex;
  flex: none;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  box-sizing: border-box;
  width: var(--_db-w);
  min-height: var(--_db-w);
  padding: var(--tnzi-ai-space-3xs) 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--_db-bg);
  color: var(--_db-fg);
  font-variant-numeric: tabular-nums;
  line-height: 1.15;
  text-align: center;
  vertical-align: middle;
}
.t-date-badge[data-size='tiny'] {
  --_db-w: 32px;
  --_db-day: var(--tnzi-ai-font-size-md);
  --_db-small: var(--tnzi-ai-font-size-2xs);
}
.t-date-badge[data-size='md'] {
  --_db-w: 48px;
  --_db-day: var(--tnzi-ai-font-size-xl);
  --_db-small: var(--tnzi-ai-font-size-xs);
}
.t-date-badge[data-size='lg'] {
  --_db-w: 56px;
  --_db-day: var(--tnzi-ai-font-size-2xl);
  --_db-small: var(--tnzi-ai-font-size-xs);
  border-radius: var(--tnzi-ai-radius-surface);
}
.t-date-badge--neutral {
  --_db-bg: var(--tnzi-ai-fill-secondary);
  --_db-fg: var(--tnzi-ai-text);
  --_db-soft: var(--tnzi-ai-text-secondary);
}
.t-date-badge--accent {
  --_db-bg: var(--tnzi-ai-accent-soft);
  --_db-fg: var(--tnzi-ai-accent-text);
  --_db-soft: var(--tnzi-ai-accent-text);
}
.t-date-badge--success {
  --_db-bg: var(--tnzi-ai-success-soft);
  --_db-fg: var(--tnzi-ai-success-text);
  --_db-soft: var(--tnzi-ai-success-text);
}
.t-date-badge--warning {
  --_db-bg: var(--tnzi-ai-warning-soft);
  --_db-fg: var(--tnzi-ai-warning-text);
  --_db-soft: var(--tnzi-ai-warning-text);
}
.t-date-badge--danger {
  --_db-bg: var(--tnzi-ai-danger-soft);
  --_db-fg: var(--tnzi-ai-danger-text);
  --_db-soft: var(--tnzi-ai-danger-text);
}
.t-date-badge__month,
.t-date-badge__weekday {
  max-width: 100%;
  overflow: hidden;
  color: var(--_db-soft);
  font-size: var(--_db-small);
  font-weight: var(--tnzi-ai-font-weight-control);
  white-space: nowrap;
}
.t-date-badge__day {
  font-size: var(--_db-day);
  font-weight: var(--tnzi-ai-font-weight-heading);
  line-height: 1.1;
}
</style>
