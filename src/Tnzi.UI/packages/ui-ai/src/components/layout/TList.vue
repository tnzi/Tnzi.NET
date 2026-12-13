<script setup lang="ts">
/**
 * TList - a list of rows (`TListItem`): things read one per line, with a
 * hairline between them. `variant="card"` puts the rows on one tinted surface
 * (a list inside a page of cards); `plain` (the default) keeps the page's
 * background. `size` is the rows' least height, a row-height tier (`sm` 32,
 * `md` 40 by default, `lg` 52, from the theme's `row-height` tokens); a row
 * with a line of description is 52 in every tier.
 *
 * The rows' `#actions` share one column as wide as the widest row's, so the
 * rows' trailing content lines up whatever number of actions each row has.
 */
import { computed, provide, shallowReactive } from 'vue'
import { LIST_ACTIONS_KEY, LIST_SIZE_KEY, type ListSize } from './list-context'

const props = withDefaults(defineProps<{ variant?: 'plain' | 'card'; size?: ListSize }>(), { variant: 'plain', size: 'md' })

provide(LIST_SIZE_KEY, computed(() => props.size))

const actionWidths = shallowReactive(new Map<symbol, number>())
provide(LIST_ACTIONS_KEY, {
  width: computed(() => Math.max(0, ...actionWidths.values())),
  report(row, width) {
    if (width === null) actionWidths.delete(row)
    else if (actionWidths.get(row) !== width) actionWidths.set(row, width)
  },
})
</script>

<template>
  <div class="t-list" :class="`t-list--${variant}`" role="list" data-list>
    <slot />
  </div>
</template>

<style scoped>
.t-list {
  display: flex;
  flex-direction: column;
}
.t-list--card {
  padding: var(--tnzi-ai-space-2xs) var(--tnzi-ai-pad-md);
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-fill-card);
}
/* The divider between rows: a straight line along the top of every row but the
   first, stopping short of the row's rounded corners (a hover or selected fill
   keeps them). Not an inset shadow on the rounded row, which bends at its ends. */
.t-list > :slotted(.t-list-item + .t-list-item)::before {
  content: '';
  position: absolute;
  top: 0;
  left: var(--tnzi-ai-radius-control);
  right: var(--tnzi-ai-radius-control);
  height: var(--tnzi-ai-border-width);
  background: var(--tnzi-ai-divider-soft);
  pointer-events: none;
}
/* A filled row (selected, checked, hovered) stands as one rounded block: the
   lines above and below it give way. */
.t-list > :slotted(.t-list-item.is-selected)::before,
.t-list > :slotted(.t-list-item.is-checked)::before,
.t-list > :slotted(.t-list-item.is-selected + .t-list-item)::before,
.t-list > :slotted(.t-list-item.is-checked + .t-list-item)::before {
  visibility: hidden;
}
.t-list > :slotted(.t-list-item.is-interactive:hover)::before,
.t-list > :slotted(.t-list-item.is-interactive:hover + .t-list-item)::before {
  visibility: hidden;
}
</style>
