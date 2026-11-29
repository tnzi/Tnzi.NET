<script setup lang="ts">
/**
 * TCardGrid - the grid a card list lays its `TCard`s out in.
 *
 * As many columns as fit at least `minWidth` each (`sm` 220, `md` 260 by
 * default, `lg` 340, or px), every card as tall as its row. On a phone the
 * columns drop to one where two would be narrower than the minimum. The grid
 * is the list: put it in a `TContentPage`, with a `TListFooter` under it when
 * the list loads more.
 */
import { computed } from 'vue'

const props = withDefaults(defineProps<{ minWidth?: 'sm' | 'md' | 'lg' | number }>(), { minWidth: 'md' })

const MIN_WIDTHS = { sm: 220, md: 260, lg: 340 } as const
const style = computed(() => ({
  '--t-card-grid-min': `${typeof props.minWidth === 'number' ? props.minWidth : MIN_WIDTHS[props.minWidth]}px`,
}))
</script>

<template>
  <div class="t-card-grid" :style="style" data-card-grid>
    <slot />
  </div>
</template>

<style scoped>
.t-card-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(var(--t-card-grid-min), 100%), 1fr));
  gap: var(--tnzi-ai-gap-lg);
}
/* Every card in a row is as tall as the row, wrapped or not. */
.t-card-grid > :slotted(*) {
  height: 100%;
}
</style>
