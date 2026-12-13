<script setup lang="ts">
/**
 * TReplyQuoteBar - the message being replied to, in `TThreadComposer`'s `#notice` place: whose it
 * is and the start of its excerpt on one line. A click on it asks to show the original (`open`);
 * the cross drops the quote (`cancel`), as Escape in the box does in `TChatApp`.
 */
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'

defineProps<{
  author: string
  excerpt: string
}>()

const emit = defineEmits<{ open: []; cancel: [] }>()

const t = useAiI18n()
</script>

<template>
  <div class="t-reply-quote" data-reply-quote-bar>
    <button type="button" class="t-reply-quote__body" @click="emit('open')">
      <Icon icon="lucide:reply" class="t-reply-quote__icon" aria-hidden="true" />
      <span class="t-reply-quote__author">{{ formatAiMessage(t.chat.replyingTo, { author }) }}</span>
      <span class="t-reply-quote__excerpt">{{ excerpt }}</span>
    </button>
    <button
      type="button"
      class="t-reply-quote__x"
      :aria-label="t.chat.cancelReply"
      data-reply-cancel
      @click="emit('cancel')"
    >
      <Icon icon="lucide:x" />
    </button>
  </div>
</template>

<style scoped>
.t-reply-quote {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
  padding: 2px 4px 2px 10px;
  border-left: 2px solid var(--tnzi-ai-accent, var(--tnzi-ai-border));
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
}
.t-reply-quote__body {
  flex: 1;
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 2px 0;
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.t-reply-quote__icon { flex-shrink: 0; }
.t-reply-quote__author {
  flex-shrink: 0;
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
.t-reply-quote__excerpt {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-reply-quote__x {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: none;
  color: var(--tnzi-ai-text-tertiary);
  cursor: pointer;
}
.t-reply-quote__x:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
</style>
