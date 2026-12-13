<script setup lang="ts">
/**
 * @experimental
 * TMessageActions - Action button row shown below an assistant message.
 *
 * Renders a row of small ghost buttons (28px, no fill until hovered, an icon
 * before the words) for what an answer offers to do next ("Create a
 * spreadsheet"). The first button is an icon-only square (typically copy).
 *
 * Three slots so consumers can wire any combination of buttons:
 *
 *   - `#default` - the entire button row (overrides the built-in
 *     copy + actions list)
 *   - `enableReply` - a Reply icon button after copy, emitting `reply`
 *   - `#actions` - additional buttons after copy and before any custom
 *     content; receives `(copy)` slot prop
 *
 * For the simple case use the `actions` prop with `[{ icon, label }]`
 * tuples; the component renders them automatically.
 */
import { ref, onBeforeUnmount } from 'vue'
import { Icon } from '@iconify/vue'
import { useAiI18n } from '../../i18n/index'

export interface MessageAction {
  /** Lucide icon id. */
  icon: string
  /** Display label. */
  label: string
  /** Optional `--primary` style variant for emphasis. */
  primary?: boolean
  /** Optional click handler. */
  onClick?: () => void
}

const props = withDefaults(
  defineProps<{
    /** Text to copy when the copy button is pressed. */
    content: string
    /** Custom action buttons. */
    actions?: readonly MessageAction[]
    /** Hide the built-in copy button. */
    hideCopy?: boolean
    /** Show the built-in Reply button after copy (`reply`): the host quotes the message in the next one. */
    enableReply?: boolean
  }>(),
  {
    actions: () => [],
    hideCopy: false,
    enableReply: false,
  },
)

const emit = defineEmits<{
  copy: [content: string]
  action: [action: MessageAction, index: number]
  /** Reply was pressed. */
  reply: []
}>()

const t = useAiI18n()
const copied = ref(false)

/* Cleared on unmount so the reset callback cannot fire against a torn-down
   component. */
let copyResetTimer: ReturnType<typeof setTimeout> | null = null
onBeforeUnmount(() => {
  if (copyResetTimer != null) clearTimeout(copyResetTimer)
})

async function handleCopy(): Promise<void> {
  try {
    await navigator.clipboard.writeText(props.content)
    copied.value = true
    if (copyResetTimer != null) clearTimeout(copyResetTimer)
    copyResetTimer = setTimeout(() => {
      copyResetTimer = null
      copied.value = false
    }, 1500)
  } catch {
    /* clipboard permission denied - silent */
  }
  emit('copy', props.content)
}

function handleAction(a: MessageAction, i: number): void {
  a.onClick?.()
  emit('action', a, i)
}
</script>

<template>
  <div class="t-message-actions">
    <button
      v-if="!hideCopy"
      type="button"
      class="t-message-actions__btn t-message-actions__btn--icon"
      :aria-label="copied ? t.chat.copied : t.chat.copy"
      @click="handleCopy"
    >
      <Icon :icon="copied ? 'lucide:check' : 'lucide:copy'" />
    </button>

    <button
      v-if="enableReply"
      type="button"
      class="t-message-actions__btn t-message-actions__btn--icon"
      :aria-label="t.chat.reply"
      data-message-reply
      @click="emit('reply')"
    >
      <Icon icon="lucide:reply" />
    </button>

    <button
      v-for="(a, i) in actions"
      :key="i"
      type="button"
      class="t-message-actions__btn"
      :class="{ 't-message-actions__btn--primary': a.primary }"
      @click="handleAction(a, i)"
    >
      <Icon :icon="a.icon" />
      <span>{{ a.label }}</span>
    </button>

    <slot />
  </div>
</template>

<style scoped>
/* The actions an answer offers ("Create a spreadsheet"): small ghost buttons,
   28px (the sm tier), 8px corners, no fill and no border until hovered, an
   icon before the words. */
.t-message-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  margin-top: 8px;
}
.t-message-actions__btn {
  display: inline-flex;
  align-items: center;
  gap: var(--tnzi-ai-control-gap-sm);
  height: var(--tnzi-ai-height-sm);
  padding: 0 var(--tnzi-ai-control-padding-x-sm);
  border: none;
  background: transparent;
  color: var(--tnzi-ai-text);
  border-radius: var(--tnzi-ai-control-radius-sm);
  font-family: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  font-weight: var(--tnzi-ai-font-weight-control);
  cursor: pointer;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-message-actions__btn:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-message-actions__btn:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-message-actions__btn .iconify {
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-message-actions__btn--icon {
  width: var(--tnzi-ai-height-sm);
  padding: 0;
  justify-content: center;
}
.t-message-actions__btn--primary .iconify {
  color: var(--tnzi-ai-accent-text);
}
</style>
