<script setup lang="ts">
/**
 * TRelativeTime - "5 days ago", kept current, with the full date and time
 * ("2026年11月23日 10:27") as its tooltip and in its `datetime`.
 *
 * The language is `locale`, else the interface's (`createAiI18n`'s locale),
 * else the page's. A `<time>` element, so it reads as a date to assistive
 * technology; tabbable when `focusable`, so a keyboard reaches the tooltip.
 */
import { computed, inject, ref } from 'vue'
import { vTooltip } from '../../headless/tooltip'
import { formatFullDateTime, formatRelativeTime, useRelativeClock } from '../../headless/relative-time'
import { AI_LOCALE_KEY } from '../../i18n/key'

const props = withDefaults(
  defineProps<{
    time: string | number | Date
    locale?: string
    focusable?: boolean
  }>(),
  { locale: undefined, focusable: false },
)

const now = useRelativeClock()
const interfaceLocale = inject(AI_LOCALE_KEY, ref(undefined))
const lang = computed(
  () => props.locale ?? interfaceLocale.value ?? (typeof document === 'undefined' ? undefined : document.documentElement.lang || undefined),
)
const iso = computed(() => {
  const date = props.time instanceof Date ? props.time : new Date(props.time)
  return Number.isNaN(date.getTime()) ? undefined : date.toISOString()
})
const relative = computed(() => formatRelativeTime(props.time, now.value, lang.value))
const full = computed(() => formatFullDateTime(props.time, lang.value))
</script>

<template>
  <time
    v-tooltip="full"
    class="t-relative-time"
    :datetime="iso"
    :tabindex="focusable ? 0 : undefined"
    :aria-label="full || undefined"
  >{{ relative }}</time>
</template>

<style scoped>
.t-relative-time {
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}
.t-relative-time:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
  border-radius: var(--tnzi-ai-radius-inner);
}
</style>
