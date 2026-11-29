<script setup lang="ts" generic="T">
/**
 * TVirtualList - a long list of rows of one height, drawn only where it is seen:
 * for thousands of rows already in memory (a log, a contact list, the messages
 * of a mailbox loaded page by page). It scrolls on its own, so give it a height
 * (`height`, or a flex parent that sizes it).
 *
 * `itemHeight` (px) is every row's height; `#default` draws a row
 * (`{ item, index }`); `overscan` rows are drawn past each edge so a fast
 * scroll does not show blank space. `reached-end` is emitted when the last row
 * comes into view (to load the next page with `useInfiniteList`).
 *
 * Rows of different heights do not belong here: a list that needs them is short
 * enough to draw whole, or is a table (`TTable`) paged by the server.
 */
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'

const props = withDefaults(
  defineProps<{
    items: readonly T[]
    itemHeight: number
    overscan?: number
    /** The scroller's height (number = px); unset fills its container. */
    height?: number | string
    /** The accessible name of the list. */
    label?: string
  }>(),
  { overscan: 6, height: undefined, label: undefined },
)

const emit = defineEmits<{ 'reached-end': [] }>()

defineSlots<{ default: (props: { item: T; index: number }) => unknown }>()

const scroller = ref<HTMLElement | null>(null)
const scrollTop = ref(0)
const viewport = ref(0)
let resize: ResizeObserver | null = null

const first = computed(() => Math.max(0, Math.floor(scrollTop.value / props.itemHeight) - props.overscan))
const last = computed(() =>
  Math.min(props.items.length, Math.ceil((scrollTop.value + viewport.value) / props.itemHeight) + props.overscan),
)
const visible = computed(() => props.items.slice(first.value, last.value).map((item, i) => ({ item, index: first.value + i })))
const total = computed(() => props.items.length * props.itemHeight)

function measure(): void {
  const el = scroller.value
  if (!el) return
  scrollTop.value = el.scrollTop
  viewport.value = el.clientHeight
}

watch(last, (end) => {
  if (props.items.length > 0 && end >= props.items.length && viewport.value > 0) emit('reached-end')
})

onMounted(() => {
  measure()
  if (typeof ResizeObserver !== 'undefined' && scroller.value) {
    resize = new ResizeObserver(measure)
    resize.observe(scroller.value)
  }
})
onBeforeUnmount(() => resize?.disconnect())

const heightStyle = computed(() =>
  props.height === undefined ? undefined : { height: typeof props.height === 'number' ? `${props.height}px` : props.height },
)
</script>

<template>
  <div ref="scroller" class="t-virtual-list t-ai-scroll" :style="heightStyle" role="list" :aria-label="label" data-virtual-list @scroll.passive="measure">
    <div class="t-virtual-list__space" :style="{ height: `${total}px` }">
      <div
        v-for="row in visible"
        :key="row.index"
        class="t-virtual-list__row"
        role="listitem"
        :style="{ top: `${row.index * itemHeight}px`, height: `${itemHeight}px` }"
      >
        <slot :item="row.item" :index="row.index" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.t-virtual-list {
  position: relative;
  min-height: 0;
  overflow-y: auto;
  overscroll-behavior: contain;
}
.t-virtual-list__space {
  position: relative;
}
.t-virtual-list__row {
  position: absolute;
  left: 0;
  right: 0;
}
</style>
