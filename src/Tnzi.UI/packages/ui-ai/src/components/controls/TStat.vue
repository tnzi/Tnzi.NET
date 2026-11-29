<script setup lang="ts">
/**
 * TStat - one figure and what it is: a label, the big number (with a `unit`),
 * and a line under it (`sub`: "of 50 GB", "since last week"), with an optional
 * `trend` ("+12%", up and good). On the tinted card surface; `plain` drops the
 * surface for a figure inside a card of its own.
 *
 * `clickable` (emits `select`) or `href` makes the whole block a target: the
 * figure that opens its detail ("12 running" opening the running tasks).
 *
 * `tone` colours the number (not the label or the line): `success` for income,
 * `danger` for a loss or a negative balance, `warning` for one to look at,
 * `neutral` for a quiet one (secondary text); unset, the text colour.
 *
 * `size` sets the number: `tiny` 18px, `sm` 22px (the default), `md` 28px,
 * `lg` 36px; the label and the line stay small. Numbers are tabular.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'

/** The colour of a stat's number. */
export type StatTone = 'success' | 'danger' | 'warning' | 'neutral'

export interface StatTrend {
  direction: 'up' | 'down' | 'flat'
  text: string
  /** Whether the change is good, bad or neither; by default up is good and down bad. */
  tone?: 'success' | 'danger' | 'neutral'
}

const props = withDefaults(
  defineProps<{
    label: string
    value: string | number
    unit?: string
    sub?: string
    trend?: StatTrend
    icon?: string
    clickable?: boolean
    href?: string
    plain?: boolean
    /** The number's colour; unset, the text colour. */
    tone?: StatTone
    size?: ControlSize
  }>(),
  { unit: '', sub: '', trend: undefined, icon: '', clickable: false, href: undefined, plain: false, tone: undefined, size: undefined },
)

const emit = defineEmits<{ select: [] }>()

const resolvedSize = useControlSize(() => props.size)
const element = computed(() => (props.href ? 'a' : props.clickable ? 'button' : 'div'))
const trendTone = computed(() => {
  const trend = props.trend
  if (!trend) return 'neutral'
  if (trend.tone) return trend.tone
  return trend.direction === 'up' ? 'success' : trend.direction === 'down' ? 'danger' : 'neutral'
})
const trendIcon = computed(() =>
  props.trend?.direction === 'up' ? 'lucide:trending-up' : props.trend?.direction === 'down' ? 'lucide:trending-down' : 'lucide:minus',
)
</script>

<template>
  <component
    :is="element"
    :href="href"
    :type="element === 'button' ? 'button' : undefined"
    class="t-stat"
    :class="{ 't-stat--plain': plain, 'is-interactive': element !== 'div' }"
    :data-size="resolvedSize"
    data-stat
    @click="clickable && emit('select')"
  >
    <span class="t-stat__label">
      <Icon v-if="icon" :icon="icon" class="t-stat__icon" aria-hidden="true" />
      <span>{{ label }}</span>
    </span>
    <span class="t-stat__figure">
      <span class="t-stat__value" :class="tone && `t-stat__value--${tone}`">{{ value }}</span>
      <span v-if="unit" class="t-stat__unit">{{ unit }}</span>
    </span>
    <span v-if="sub || trend || $slots.sub" class="t-stat__sub">
      <span v-if="trend" class="t-stat__trend" :class="`t-stat__trend--${trendTone}`">
        <Icon :icon="trendIcon" aria-hidden="true" />
        {{ trend.text }}
      </span>
      <slot name="sub">{{ sub }}</slot>
    </span>
  </component>
</template>

<style scoped>
.t-stat {
  --_stat-fs: var(--tnzi-ai-font-size-2xl);
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: var(--tnzi-ai-space-2xs);
  min-width: 0;
  padding: var(--tnzi-ai-pad-md) var(--tnzi-ai-pad-lg);
  border: none;
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  text-decoration: none;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-stat[data-size='tiny'] { --_stat-fs: var(--tnzi-ai-font-size-xl); }
.t-stat[data-size='md'] { --_stat-fs: var(--tnzi-ai-font-size-3xl); }
.t-stat[data-size='lg'] { --_stat-fs: var(--tnzi-ai-font-size-4xl); }
.t-stat--plain {
  padding: 0;
  background: none;
}
.t-stat.is-interactive {
  cursor: pointer;
}
.t-stat.is-interactive:hover {
  background: var(--tnzi-ai-fill-card-hover);
}
.t-stat--plain.is-interactive:hover {
  background: none;
}
.t-stat--plain.is-interactive:hover .t-stat__value {
  text-decoration: underline;
  text-underline-offset: 4px;
}
.t-stat:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-stat__label {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-width: 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-type-caption-size);
  line-height: var(--tnzi-ai-type-caption-line-height);
}
.t-stat__icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
}
.t-stat__figure {
  display: flex;
  align-items: baseline;
  gap: var(--tnzi-ai-gap-xs);
  min-width: 0;
}
.t-stat__value {
  overflow: hidden;
  font-size: var(--_stat-fs);
  font-variant-numeric: tabular-nums;
  font-weight: var(--tnzi-ai-font-weight-heading);
  line-height: 1.2;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-stat__value--success { color: var(--tnzi-ai-success-text); }
.t-stat__value--danger { color: var(--tnzi-ai-danger-text); }
.t-stat__value--warning { color: var(--tnzi-ai-warning-text); }
.t-stat__value--neutral { color: var(--tnzi-ai-text-secondary); }
.t-stat__unit {
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-stat__sub {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-type-caption-size);
  line-height: var(--tnzi-ai-type-caption-line-height);
}
.t-stat__trend {
  display: inline-flex;
  align-items: center;
  gap: var(--tnzi-ai-space-3xs);
  font-variant-numeric: tabular-nums;
  font-weight: var(--tnzi-ai-font-weight-control);
}
.t-stat__trend--success { color: var(--tnzi-ai-success-text); }
.t-stat__trend--danger { color: var(--tnzi-ai-danger-text); }
.t-stat__trend--neutral { color: var(--tnzi-ai-text-secondary); }
</style>
