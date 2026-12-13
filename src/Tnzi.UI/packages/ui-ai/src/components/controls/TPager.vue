<script setup lang="ts">
/**
 * TPager - page numbers under a list that is read page by page (an audit log,
 * a ledger's entries): previous and next, the first and last pages, the
 * current one with `siblings` either side, "…" where pages are left out
 * (`pager.ts`).
 *
 * `v-model` is the page, 1-based. The number of pages is `pageCount`, or
 * `total` and `pageSize`. With `total`, `showRange` puts "21–40 of 312" at the
 * start. `compact` (or a narrow container, below 420px: the
 * width of the element it sits in) shows "3 / 12" between
 * the arrows instead of the numbers. A single page shows nothing.
 *
 * A `nav` landmark (`label`, "Pagination" by default); the current page is
 * `aria-current="page"`. Its buttons follow the scope's tier.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { useElementSize } from '../../headless/useElementSize'
import { clampPage, pageCountOf, pageRange, pagerEntries } from './pager'
import { fillText, useControlsText } from './controls-text'

const COMPACT_BELOW = 420

const props = withDefaults(
  defineProps<{
    pageCount?: number
    total?: number
    pageSize?: number
    /** Pages shown either side of the current one. Default 1. */
    siblings?: number
    showRange?: boolean
    /** "3 / 12" instead of the numbers; unset follows the container's width. */
    compact?: boolean
    label?: string
    disabled?: boolean
    size?: ControlSize
  }>(),
  {
    pageCount: undefined,
    total: undefined,
    pageSize: 20,
    siblings: 1,
    showRange: false,
    compact: undefined,
    label: '',
    disabled: false,
    size: undefined,
  },
)

const page = defineModel<number>({ default: 1 })

const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)
const root = ref<HTMLElement | null>(null)
/* The room its container gives it: in a row of other things the pager is only
   as wide as its buttons, which would always read as narrow. */
const { width } = useElementSize(() => root.value?.parentElement)

const count = computed(() => props.pageCount ?? pageCountOf(props.total ?? 0, props.pageSize))
const current = computed(() => clampPage(page.value, count.value))
const entries = computed(() => pagerEntries(current.value, count.value, props.siblings))
const isCompact = computed(() => props.compact ?? (width.value > 0 && width.value < COMPACT_BELOW))
const range = computed(() =>
  props.showRange && props.total !== undefined ? pageRange(current.value, props.pageSize, props.total) : null,
)

function go(next: number): void {
  if (props.disabled) return
  const target = clampPage(next, count.value)
  if (target !== page.value) page.value = target
}
</script>

<template>
  <nav
    v-if="count > 1 || range"
    ref="root"
    class="t-pager t-sized"
    :class="{ 't-pager--compact': isCompact }"
    :data-size="resolvedSize"
    :aria-label="label || words.pagination"
    data-pager
  >
    <span v-if="range" class="t-pager__range" data-pager-range>
      {{ fillText(words.pageRange, { from: range.from, to: range.to, total: total ?? 0 }) }}
    </span>
    <div v-if="count > 1" class="t-pager__pages">
      <button
        type="button"
        class="t-pager__button"
        :disabled="disabled || current <= 1"
        :aria-label="words.previousPage"
        data-pager-prev
        @click="go(current - 1)"
      >
        <Icon icon="lucide:chevron-left" aria-hidden="true" />
      </button>
      <span v-if="isCompact" class="t-pager__compact" aria-live="polite">{{ current }} / {{ count }}</span>
      <template v-else>
        <template v-for="entry in entries" :key="entry.kind === 'page' ? entry.page : entry.key">
          <span v-if="entry.kind === 'gap'" class="t-pager__gap" aria-hidden="true">…</span>
          <button
            v-else
            type="button"
            class="t-pager__button t-pager__page"
            :class="{ 'is-current': entry.page === current }"
            :aria-current="entry.page === current ? 'page' : undefined"
            :aria-label="fillText(words.pageNumber, { page: entry.page })"
            :disabled="disabled"
            :data-page="entry.page"
            @click="go(entry.page)"
          >
            {{ entry.page }}
          </button>
        </template>
      </template>
      <button
        type="button"
        class="t-pager__button"
        :disabled="disabled || current >= count"
        :aria-label="words.nextPage"
        data-pager-next
        @click="go(current + 1)"
      >
        <Icon icon="lucide:chevron-right" aria-hidden="true" />
      </button>
    </div>
  </nav>
</template>

<style scoped>
.t-pager {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: var(--tnzi-ai-gap-sm);
  padding: var(--tnzi-ai-space-sm) 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-pager__range {
  font-variant-numeric: tabular-nums;
}
.t-pager__pages {
  display: flex;
  align-items: center;
  gap: 2px;
  margin-left: auto;
}
.t-pager__button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: var(--_h);
  height: var(--_h);
  padding: 0 6px;
  box-sizing: border-box;
  border: 0;
  border-radius: var(--_radius);
  background: none;
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--_fs);
  font-variant-numeric: tabular-nums;
  cursor: pointer;
}
.t-pager__button .iconify {
  font-size: var(--_icon);
}
.t-pager__button:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-pager__button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 1px;
}
.t-pager__button:disabled {
  color: var(--tnzi-ai-text-disabled);
  cursor: default;
}
.t-pager__page.is-current {
  background: var(--tnzi-ai-fill-ghost-selected);
  font-weight: 600;
}
.t-pager__gap {
  min-width: 20px;
  text-align: center;
  color: var(--tnzi-ai-text-tertiary);
}
.t-pager__compact {
  padding: 0 8px;
  color: var(--tnzi-ai-text);
  font-variant-numeric: tabular-nums;
}
</style>
