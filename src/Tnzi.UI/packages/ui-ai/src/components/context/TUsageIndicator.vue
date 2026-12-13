<script setup lang="ts">
/**
 * @experimental
 * TUsageIndicator - how close the user is to their usage limits, as a small
 * ring beside the avatar in the sidebar's account bar.
 *
 * `sources` are every limit the user is under, as the product read them: the
 * platform's 5-hour and weekly windows, each subscription account's window
 * (`UsageSource`). The ring draws only the tightest one (`rankUsageSources`):
 * its share, in the warning colour from 80 % and the danger colour from 90 %.
 * A source that reports only a status sits on the same scale (`ok` 0, `near`
 * 0.8, `exhausted` 1). With no source that is a limit nothing is drawn.
 *
 * Resting the pointer on the ring opens a panel listing every limit, tightest
 * first: its name, a bar and the share (or the status in words for a source
 * without a share), and when it resets. A click, Enter / Space or a tap opens
 * it too (`TPopover` `openOnHover`). Clicking a row emits `select` with the
 * source, so the product can open its usage page.
 *
 * The framework fetches nothing: the product refreshes `sources`. A good
 * cadence is after each turn, when the page becomes visible again, and every
 * 30 seconds only while some window is past the warning line. When the latest
 * refresh failed, keep the last reading and set `stale` with `readAt`: the
 * panel then says when the figures were read.
 *
 * `TChatApp` puts it in the account bar by itself (`usageSources`); an account
 * bar of a product's own takes it in `TUserMenu`'s `#bar-end` slot.
 */
import { computed, ref } from 'vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { formatResetLabel, wholePercent } from '../../headless/usage-limits'
import {
  rankUsageSources,
  type RankedUsageSource,
  type UsageSource,
  type UsageSourceStatus,
} from '../../headless/usage-indicator'
import { useNow } from '../../headless/useNow'
import TPopover from '../overlay/TPopover.vue'
import TProgress from '../controls/TProgress.vue'

const props = withDefaults(
  defineProps<{
    /** Every limit the user is under; the product refreshes them. */
    sources?: readonly UsageSource[] | null
    /** The latest refresh failed: `sources` are an earlier reading. */
    stale?: boolean
    /** When `sources` were read (a `Date`, ISO string or ms); shown while `stale`. */
    readAt?: Date | string | number | null
  }>(),
  { sources: null, stale: false, readAt: null },
)

const emit = defineEmits<{
  /** A row of the panel was clicked. */
  select: [source: UsageSource]
}>()

const t = useAiI18n()
const texts = computed(() => t.value.usageIndicator)
const limitTexts = computed(() => t.value.usageLimits)

const ranked = computed(() => rankUsageSources(props.sources))
const tightest = computed<RankedUsageSource | null>(() => ranked.value[0] ?? null)

/* The resets count down while the panel is open. */
const isOpen = ref(false)
const now = useNow(() => isOpen.value, 30_000)

const RADIUS = 7
const CIRCUMFERENCE = 2 * Math.PI * RADIUS
const offset = computed(() => CIRCUMFERENCE * (1 - (tightest.value?.pressure ?? 0)))

function statusWord(status: UsageSourceStatus | null): string {
  if (status === 'exhausted') return texts.value.statusExhausted
  if (status === 'near') return texts.value.statusNear
  return texts.value.statusOk
}

function valueText(entry: RankedUsageSource): string {
  return entry.measured
    ? formatAiMessage(texts.value.percent, { percent: wholePercent(entry.pressure * 100) })
    : statusWord(entry.status)
}

function resetText(entry: RankedUsageSource): string | null {
  return formatResetLabel(entry.source.resetsAt, limitTexts.value, new Date(now.value))
}

const readAtText = computed(() => {
  if (!props.stale || props.readAt === null || props.readAt === undefined || props.readAt === '') return null
  const at = props.readAt instanceof Date ? props.readAt : new Date(props.readAt)
  if (Number.isNaN(at.getTime())) return null
  const options: Intl.DateTimeFormatOptions = { hour: 'numeric', minute: '2-digit' }
  let time: string
  try {
    time = at.toLocaleTimeString(limitTexts.value.dateLocale || undefined, options)
  } catch {
    time = at.toLocaleTimeString(undefined, options)
  }
  return formatAiMessage(texts.value.readAt, { time })
})

const ringLabel = computed(() => {
  const entry = tightest.value
  if (!entry) return ''
  const name = entry.source.name
  const label = entry.measured
    ? formatAiMessage(texts.value.ringShare, { name, percent: wholePercent(entry.pressure * 100) })
    : formatAiMessage(texts.value.ringStatus, { name, status: statusWord(entry.status) })
  return readAtText.value ? `${label}, ${readAtText.value}` : label
})

function select(entry: RankedUsageSource, close: () => void): void {
  emit('select', entry.source)
  close()
}
</script>

<template>
  <TPopover
    v-if="tightest"
    class="t-usage-indicator__panel"
    :label="texts.title"
    side="top"
    align="start"
    width="sm"
    open-on-hover
    data-usage-panel
    @update:open="isOpen = $event"
  >
    <template #trigger="{ toggle, attrs, open }">
      <button
        type="button"
        class="t-usage-indicator"
        :class="[`is-${tightest.tone}`, { 'is-open': open }]"
        v-bind="attrs"
        :aria-label="ringLabel"
        data-usage-indicator
        :data-tone="tightest.tone"
        @click="toggle"
      >
        <svg class="t-usage-indicator__ring" viewBox="0 0 18 18" aria-hidden="true">
          <circle cx="9" cy="9" :r="RADIUS" class="t-usage-indicator__track" />
          <circle
            v-if="tightest.pressure > 0"
            cx="9"
            cy="9"
            :r="RADIUS"
            class="t-usage-indicator__fill"
            :stroke-dasharray="CIRCUMFERENCE"
            :stroke-dashoffset="offset"
          />
        </svg>
      </button>
    </template>
    <template #default="{ close }">
      <div class="t-usage-indicator__head">{{ texts.title }}</div>
      <ul class="t-usage-indicator__rows">
        <li v-for="entry in ranked" :key="entry.source.id">
          <button
            type="button"
            class="t-usage-indicator__row"
            :data-usage-row="entry.source.id"
            :data-tone="entry.tone"
            @click="select(entry, close)"
          >
            <span class="t-usage-indicator__line">
              <span class="t-usage-indicator__name">{{ entry.source.name }}</span>
              <span class="t-usage-indicator__value" :class="`is-${entry.tone}`">{{ valueText(entry) }}</span>
            </span>
            <TProgress v-if="entry.measured" :value="entry.pressure * 100" :tone="entry.tone" size="tiny" />
            <span v-if="resetText(entry)" class="t-usage-indicator__reset">{{ resetText(entry) }}</span>
          </button>
        </li>
      </ul>
      <div v-if="readAtText" class="t-usage-indicator__read-at" data-usage-read-at>{{ readAtText }}</div>
    </template>
  </TPopover>
</template>

<!-- The panel is TPopover's, not this component's root: its rules are global, under the component's own class. -->
<style>
.t-popover-root > .t-popover.t-usage-indicator__panel {
  padding: 4px;
}
</style>

<style scoped>
.t-usage-indicator {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-icon-button-size, 30px);
  height: var(--tnzi-ai-icon-button-size, 30px);
  margin: 0;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
  transition: background var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
@media (hover: hover) {
  .t-usage-indicator:hover {
    background: var(--tnzi-ai-sidebar-hover, var(--tnzi-ai-hover));
  }
}
.t-usage-indicator.is-open {
  background: var(--tnzi-ai-sidebar-hover, var(--tnzi-ai-hover));
}
.t-usage-indicator:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -2px;
}
.t-usage-indicator__ring {
  width: 18px;
  height: 18px;
  transform: rotate(-90deg);
}
.t-usage-indicator__ring circle {
  fill: none;
  stroke-width: 2.5;
}
.t-usage-indicator__track {
  stroke: var(--tnzi-ai-border-strong);
}
.t-usage-indicator__fill {
  stroke: var(--tnzi-ai-text-secondary);
  stroke-linecap: round;
  transition: stroke-dashoffset var(--tnzi-ai-duration-base, 200ms) var(--tnzi-ai-easing, ease);
}
.t-usage-indicator.is-warning .t-usage-indicator__fill {
  stroke: var(--tnzi-ai-warning);
}
.t-usage-indicator.is-danger .t-usage-indicator__fill {
  stroke: var(--tnzi-ai-danger);
}
.t-usage-indicator__head {
  padding: 4px 8px 2px;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  font-weight: 600;
  line-height: 20px;
}
.t-usage-indicator__rows {
  display: flex;
  flex-direction: column;
  margin: 0;
  padding: 0;
  list-style: none;
}
.t-usage-indicator__row {
  display: flex;
  flex-direction: column;
  gap: 4px;
  width: 100%;
  margin: 0;
  padding: 6px 8px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.t-usage-indicator__row:hover {
  background: var(--tnzi-ai-hover);
}
.t-usage-indicator__row:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -2px;
}
.t-usage-indicator__line {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 8px;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-usage-indicator__name {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-usage-indicator__value {
  flex-shrink: 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-variant-numeric: tabular-nums;
}
.t-usage-indicator__value.is-warning {
  color: var(--tnzi-ai-warning-text);
}
.t-usage-indicator__value.is-danger {
  color: var(--tnzi-ai-danger);
}
.t-usage-indicator__reset,
.t-usage-indicator__read-at {
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
}
.t-usage-indicator__read-at {
  padding: 4px 8px;
  border-top: 1px solid var(--tnzi-ai-divider);
}
@media (prefers-reduced-motion: reduce) {
  .t-usage-indicator,
  .t-usage-indicator__fill {
    transition: none;
  }
}
</style>
