<script setup lang="ts">
/**
 * TSelectionBar - the batch actions of a list while something in it is
 * selected: "3 selected", a clear button, and the actions (`#default`: buttons,
 * the destructive one `tone="danger"`). It floats over the bottom of the page
 * (`TContentPage`'s `#selection` slot pins it there) and appears only while
 * `count` is above zero; the toolbar above the list stays as it is.
 */
import TIconButton from '../controls/TIconButton.vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'

defineProps<{ count: number }>()
const emit = defineEmits<{ clear: [] }>()
const t = useAiI18n()
</script>

<template>
  <Transition name="t-selection-bar">
    <div v-if="count > 0" class="t-selection-bar" role="toolbar" :aria-label="formatAiMessage(t.list.selected, { count })" data-selection-bar>
      <TIconButton icon="lucide:x" :label="t.list.clearSelection" data-selection-clear @click="emit('clear')" />
      <span class="t-selection-bar__count" aria-live="polite">{{ formatAiMessage(t.list.selected, { count }) }}</span>
      <div class="t-selection-bar__actions t-ai-scroll">
        <slot />
      </div>
    </div>
  </Transition>
</template>

<style scoped>
.t-selection-bar {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  width: fit-content;
  max-width: 100%;
  margin: 0 auto;
  padding: var(--tnzi-ai-pad-xs) var(--tnzi-ai-pad-sm) var(--tnzi-ai-pad-xs) var(--tnzi-ai-pad-xs);
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-surface-popover);
  box-shadow: var(--tnzi-ai-shadow-md);
}
.t-selection-bar__count {
  padding-right: var(--tnzi-ai-pad-sm);
  font-size: var(--tnzi-ai-font-size-sm);
  font-weight: var(--tnzi-ai-font-weight-control);
  white-space: nowrap;
}
.t-selection-bar__actions {
  position: relative;
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  overflow-x: auto;
}
.t-selection-bar-enter-active,
.t-selection-bar-leave-active {
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing-out), transform var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing-out);
}
.t-selection-bar-enter-from,
.t-selection-bar-leave-to {
  opacity: 0;
  transform: translateY(8px);
}
</style>
