<script setup lang="ts">
/**
 * TThreadFindBar - the find-in-conversation bar: a field, "3 of 12", previous / next, close.
 *
 * Presentation only: `useThreadFind` searches, counts and moves. Enter goes to the next hit, Shift+Enter to the
 * previous one (not while an input method is composing), Esc closes. `incomplete` says the whole history could not
 * be searched, so a missing hit in older messages is not read as "not there".
 */
import { computed, nextTick, onMounted, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { isImeComposing } from '@tnzi/core/utils'
import { vTooltip } from '../../headless/tooltip'
import { formatAiMessage, useAiI18n } from '../../i18n/index'

const props = withDefaults(
  defineProps<{
    /** The text searched for (`v-model`). */
    modelValue: string
    /** The current hit, 1-based; 0 when there is none. */
    position?: number
    /** Hits in the conversation. */
    total?: number
    /** The whole history could not be searched. */
    incomplete?: boolean
    /** A search or a jump to an older message is going on. */
    busy?: boolean
  }>(),
  { position: 0, total: 0, incomplete: false, busy: false },
)

const emit = defineEmits<{
  'update:modelValue': [value: string]
  next: []
  previous: []
  close: []
}>()

const t = useAiI18n()
const input = ref<HTMLInputElement | null>(null)

const status = computed(() => {
  if (!props.modelValue.trim()) return ''
  if (props.total > 0) {
    return formatAiMessage(t.value.find.position, { current: props.position, total: props.total })
  }
  return props.busy ? '' : t.value.find.noResults
})

function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    event.preventDefault()
    emit('close')
    return
  }
  if (event.key !== 'Enter' || isImeComposing(event)) return
  event.preventDefault()
  if (event.shiftKey) emit('previous')
  else emit('next')
}

/** Focuses the field with its text selected, as reopening find does in a browser. */
function focus(): void {
  void nextTick(() => {
    input.value?.focus()
    input.value?.select()
  })
}

onMounted(focus)
defineExpose({ focus })
</script>

<template>
  <div class="t-thread-find" role="search" data-find-ignore @keydown="onKeydown">
    <div class="t-thread-find__row">
      <Icon icon="lucide:search" class="t-thread-find__icon" aria-hidden="true" />
      <input
        ref="input"
        class="t-thread-find__input"
        type="text"
        :value="modelValue"
        :placeholder="t.find.placeholder"
        :aria-label="t.find.placeholder"
        autocomplete="off"
        spellcheck="false"
        @input="emit('update:modelValue', ($event.target as HTMLInputElement).value)"
      >
      <span class="t-thread-find__status" role="status" aria-live="polite" data-find-status>{{ status }}</span>
      <button
        v-tooltip="t.find.previous"
        type="button"
        class="t-thread-find__button"
        :aria-label="t.find.previous"
        :disabled="total === 0"
        data-find-previous
        @click="emit('previous')"
      >
        <Icon icon="lucide:chevron-up" aria-hidden="true" />
      </button>
      <button
        v-tooltip="t.find.next"
        type="button"
        class="t-thread-find__button"
        :aria-label="t.find.next"
        :disabled="total === 0"
        data-find-next
        @click="emit('next')"
      >
        <Icon icon="lucide:chevron-down" aria-hidden="true" />
      </button>
      <button
        v-tooltip="t.find.close"
        type="button"
        class="t-thread-find__button"
        :aria-label="t.find.close"
        data-find-close
        @click="emit('close')"
      >
        <Icon icon="lucide:x" aria-hidden="true" />
      </button>
    </div>
    <p v-if="incomplete && modelValue.trim()" class="t-thread-find__notice" data-find-incomplete>
      {{ t.find.incomplete }}
    </p>
  </div>
</template>

<style scoped>
.t-thread-find {
  display: flex;
  flex-direction: column;
  gap: 2px;
  width: min(360px, calc(100% - 24px));
  padding: 4px 4px 4px 10px;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-surface-popover);
  box-shadow: var(--tnzi-ai-shadow-sm);
  color: var(--tnzi-ai-text);
}
.t-thread-find__row {
  display: flex;
  align-items: center;
  gap: 4px;
}
.t-thread-find__icon {
  flex: none;
  color: var(--tnzi-ai-text-secondary);
}
.t-thread-find__input {
  flex: 1;
  min-width: 0;
  border: none;
  outline: none;
  background: transparent;
  color: inherit;
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  padding: 4px 2px;
}
.t-thread-find__status {
  flex: none;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-secondary);
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}
.t-thread-find__button {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
}
.t-thread-find__button:hover:not(:disabled) {
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text);
}
.t-thread-find__button:disabled {
  color: var(--tnzi-ai-text-disabled);
  cursor: default;
}
.t-thread-find__button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 1px;
}
.t-thread-find__notice {
  margin: 0 0 2px 22px;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-warning-text);
}
</style>
