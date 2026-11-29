<script setup lang="ts">
/**
 * TListFooter - the line under a list that loads more (`useInfiniteList`).
 *
 *   idle     an invisible sentinel: when it scrolls into view (within 400px)
 *            `load-more` is emitted; with `manual`, a "Load more" button instead
 *   loading  a spinner and "Loading more"
 *   error    "Couldn't load more." and Retry (`retry`)
 *   done     "That's everything", only once more than one page was loaded
 *            (`pages`): a list that fits one page needs no end mark
 *
 * Put it right after the list (a `TList`, a `TTable`, a `TCardGrid`).
 */
import { onBeforeUnmount, ref, watch } from 'vue'
import TButton from '../controls/TButton.vue'
import TSpinner from '../controls/TSpinner.vue'
import { useAiI18n } from '../../i18n/index'
import type { InfiniteListStatus } from '../../headless/useInfiniteList'

const props = withDefaults(
  defineProps<{
    status: InfiniteListStatus
    /** Pages loaded so far: the end mark shows from the second page on. */
    pages?: number
    /** A button instead of loading as the end comes into view. */
    manual?: boolean
    /** How far before the end (px) the next page is asked for. */
    margin?: number
  }>(),
  { pages: 1, manual: false, margin: 400 },
)

const emit = defineEmits<{ 'load-more': []; retry: [] }>()

const t = useAiI18n()
const sentinel = ref<HTMLElement | null>(null)
let observer: IntersectionObserver | null = null

function disconnect(): void {
  observer?.disconnect()
  observer = null
}

watch(
  [sentinel, () => props.status, () => props.manual],
  ([el, status, manual]) => {
    disconnect()
    if (!el || status !== 'idle' || manual || typeof IntersectionObserver === 'undefined') return
    observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) emit('load-more')
      },
      { rootMargin: `0px 0px ${props.margin}px 0px` },
    )
    observer.observe(el)
  },
  { flush: 'post' },
)

onBeforeUnmount(disconnect)
</script>

<template>
  <div class="t-list-footer" :data-status="status" data-list-footer>
    <template v-if="status === 'idle'">
      <TButton v-if="manual" variant="secondary" data-list-load-more @click="emit('load-more')">{{ t.list.loadMore }}</TButton>
      <div v-else ref="sentinel" class="t-list-footer__sentinel" aria-hidden="true" />
    </template>
    <div v-else-if="status === 'loading'" class="t-list-footer__line" role="status">
      <TSpinner size="sm" />
      <span>{{ t.list.loadingMore }}</span>
    </div>
    <div v-else-if="status === 'error'" class="t-list-footer__line" role="alert">
      <span>{{ t.list.loadMoreFailed }}</span>
      <TButton variant="link" data-list-retry @click="emit('retry')">{{ t.common.retry }}</TButton>
    </div>
    <div v-else-if="pages > 1" class="t-list-footer__line t-list-footer__end">{{ t.list.end }}</div>
  </div>
</template>

<style scoped>
.t-list-footer {
  display: flex;
  justify-content: center;
  min-height: var(--tnzi-ai-space-2xs);
  padding: var(--tnzi-ai-pad-md) 0;
}
.t-list-footer__sentinel {
  width: 100%;
  height: 1px;
}
.t-list-footer__line {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-list-footer__end {
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
}
</style>
