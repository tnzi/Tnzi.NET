<script setup lang="ts">
/**
 * TChatMessage - Single message bubble
 *
 * Renders a user or assistant message with support for reasoning,
 * tool calls, attachments, actions, and feedback.
 */

import { computed } from 'vue';
import { Icon } from '@iconify/vue';
import { TAvatar } from '@tnzi/ui/components';
import { useAiI18n } from '../../i18n/index';
import { handoffLine, type ChatMessage } from '../../headless/useChat';
import { useReasoningActivity } from '../../headless/useReasoningActivity';
import type { FeedbackValue } from './TMessageFeedback.vue';
import TMessageResponse from './TMessageResponse.vue';
import TMessageAttachments from './TMessageAttachments.vue';
import TMessageActions, { type MessageAction } from './TMessageActions.vue';
import TMessageFeedback from './TMessageFeedback.vue';
import TReasoning from '../reasoning/TReasoning.vue';
import TToolRun from '../reasoning/TToolRun.vue';

const props = withDefaults(defineProps<{
  message: ChatMessage;
  showFeedback?: boolean;
  showBranch?: boolean;
  showActions?: boolean;
  /**
   * A record to read: no Retry on a failed answer (its failure line stays), no actions and no
   * feedback, whatever `showActions` and `showFeedback` say. The `actions` slot is not rendered.
   */
  readonly?: boolean;
  /** A Reply button in the answer's actions (`reply`). */
  enableReply?: boolean;
}>(), {
  enableReply: false,
  showFeedback: false,
  showBranch: false,
  showActions: true,
  readonly: false,
});

const emit = defineEmits<{
  copy: [messageId: string];
  regenerate: [messageId: string];
  edit: [messageId: string];
  feedback: [messageId: string, type: FeedbackValue, reason?: string];
  reply: [messageId: string];
}>();

const t = useAiI18n();
/* The turn moved to another CLI: a quiet line above its answer (`message.handoff`). */
const handoffText = computed(() => (props.message.role === 'assistant' ? handoffLine(props.message.handoff, t.value.chat.handoffFallback) : ''));
/* Lines the application left before this message (`message.notices`). */
const noticeLines = computed(() => (props.message.notices ?? []).map((n) => n.text?.trim()).filter((text): text is string => !!text));

// Assistant action pills rendered through the canonical TMessageActions.
// Copy is TMessageActions' built-in icon button; regenerate is a labeled pill.
const messageActions = computed<MessageAction[]>(() => [
  {
    icon: 'lucide:refresh-cw',
    label: t.value.chat.retry,
    onClick: () => emit('regenerate', props.message.id),
  },
]);

const isUser = computed(() => props.message.role === 'user');
const isAssistant = computed(() => props.message.role === 'assistant');
const isStreaming = computed(() => props.message.isStreaming ?? false);

const hasReasoning = computed(() => !!props.message.reasoning);
/* The thinking block runs while thinking is what arrives, not for the whole turn. */
const { isReasoning } = useReasoningActivity(() => props.message);
const hasToolCalls = computed(
  () => !!props.message.toolCalls && props.message.toolCalls.length > 0,
);
const hasAttachments = computed(
  () => !!props.message.attachments && props.message.attachments.length > 0,
);

/* The rating the message already carries: loaded with the thread's history,
   or written by the consumer when a click lands. Passing it is what lets the
   pressed thumb show and a second click on it revoke the rating. */
const feedbackValue = computed<FeedbackValue>(() => {
  const rating = props.message.feedbackRating;
  if (rating === true) return 'positive';
  if (rating === false) return 'negative';
  return null;
});
</script>

<template>
  <div
    class="t-chat-message"
    :class="{ 't-chat-message--user': isUser, 't-chat-message--assistant': isAssistant }"
  >
    <!-- Avatar -->
    <div class="shrink-0">
      <slot name="avatar">
        <TAvatar
          :icon="isUser ? 'lucide:user' : 'lucide:bot'"
          prefer-icon
          :size="32"
          :color="isUser ? 'var(--tnzi-primary)' : 'var(--tnzi-ai-border)'"
          :text-color="isUser ? 'var(--tnzi-on-primary, #fff)' : 'var(--tnzi-ai-text-secondary)'"
        />
      </slot>
    </div>

    <!-- Content -->
    <div
      class="t-chat-message__content"
      :class="{ 't-chat-message__content--user': isUser }"
    >
      <div v-for="(line, i) in noticeLines" :key="`notice-${i}`" class="t-chat-message__handoff" role="note" data-notice>{{ line }}</div>
      <div v-if="handoffText" class="t-chat-message__handoff" role="note" data-handoff>{{ handoffText }}</div>

      <!-- Agent name -->
      <span
        v-if="isAssistant && message.agentName"
        class="t-chat-message__agent-name"
      >
        {{ message.agentName }}
      </span>

      <!-- Reasoning (before content, assistant only) -->
      <TReasoning
        v-if="isAssistant && hasReasoning"
        :content="message.reasoning!"
        :is-streaming="isReasoning"
        class="w-full"
      />

      <!-- Tool calls (assistant only): one run, as in the thread layout, with the
           same per-tool renderers; only where it sits differs (above the bubble). -->
      <TToolRun
        v-if="isAssistant && hasToolCalls"
        class="w-full"
        :tool-calls="message.toolCalls!"
        :streaming="isStreaming"
        :active="isStreaming && !message.content"
      />

      <!-- Attachments -->
      <TMessageAttachments
        v-if="hasAttachments"
        :attachments="message.attachments!"
      />

      <!-- The platform's prompt that continued an interrupted answer: a notice, not the user's words -->
      <div v-if="isUser && message.status === 'continuation'" class="t-chat-message__stopped" role="note" data-continuation>
        {{ t.chat.continuationNotice }}
      </div>

      <!-- Message bubble -->
      <div
        v-else-if="message.content"
        class="t-chat-message__bubble"
        :class="{ 't-chat-message__bubble--user': isUser, 't-chat-message__bubble--assistant': isAssistant }"
      >
        <!-- User: plain text -->
        <p v-if="isUser" class="whitespace-pre-wrap text-chat-body">
          {{ message.content }}
        </p>

        <!-- Assistant: rendered markdown -->
        <TMessageResponse
          v-else
          :content="message.content"
          :streaming="isStreaming"
        />
      </div>

      <!-- Failure: the row keeps whatever text arrived, and says what went
           wrong under it. Without this block an errored turn rendered as an
           assistant that had nothing to say. -->
      <div
        v-if="isAssistant && message.status === 'error'"
        class="t-chat-message__error"
        role="alert"
      >
        <Icon icon="lucide:circle-alert" class="t-chat-message__error-icon" />
        <span>{{ message.error || t.chat.errorGeneric }}</span>
        <button
          v-if="!readonly"
          type="button"
          class="t-chat-message__error-retry"
          @click="emit('regenerate', message.id)"
        >
          <Icon icon="lucide:rotate-ccw" />
          {{ t.common.retry }}
        </button>
      </div>
      <div
        v-else-if="isAssistant && message.status === 'stopped'"
        class="t-chat-message__stopped"
      >
        <span class="t-chat-message__stopped-mark" aria-hidden="true" />
        {{ t.chat.generationStopped }}
      </div>
      <div
        v-else-if="isAssistant && message.status === 'interrupted'"
        class="t-chat-message__stopped"
        role="status"
        data-interrupted
      >
        {{ message.interruption?.cause === 'service_restart'
          ? t.chat.interruptedByRestart
          : message.interruption?.cause === 'process_exited' ? t.chat.interruptedByProcessExit : t.chat.interrupted }}
      </div>

      <!-- Actions (assistant only, not while streaming) -->
      <div
        v-if="isAssistant && !isStreaming && !readonly"
        class="flex items-center gap-2"
      >
        <slot name="actions">
          <TMessageActions
            v-if="showActions"
            :content="message.content ?? ''"
            :actions="messageActions"
            :enable-reply="enableReply"
            @reply="emit('reply', message.id)"
            @copy="emit('copy', message.id)"
          />
          <TMessageFeedback
            v-if="showFeedback"
            :value="feedbackValue"
            @feedback="(type, reason) => emit('feedback', message.id, type, reason)"
          />
        </slot>
      </div>

      <!-- Footer slot -->
      <slot name="footer" />
    </div>
  </div>
</template>

<style scoped>
.t-chat-message {
  display: flex;
  gap: 12px;
  flex-direction: row;
}
.t-chat-message--user {
  flex-direction: row-reverse;
}
.t-chat-message__content {
  display: flex;
  max-width: 80%;
  flex-direction: column;
  gap: 8px;
  align-items: flex-start;
}
.t-chat-message__content--user {
  align-items: flex-end;
}
.t-chat-message__agent-name {
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-weight: 500;
  color: var(--tnzi-ai-text-secondary);
}
.t-chat-message__bubble {
  border-radius: var(--tnzi-ai-radius-surface);
  padding: 10px 16px;
}
.t-chat-message__bubble--user {
  background-color: var(--tnzi-ai-chat-user-bg);
  color: var(--tnzi-ai-chat-user-text);
}
.t-chat-message__bubble--assistant {
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-chat-assistant-text);
  border: none;
}
.t-chat-message__error {
  display: flex;
  align-items: center;
  gap: 8px;
  max-width: 100%;
  padding: 10px 14px;
  border: 1px solid color-mix(in srgb, var(--tnzi-ai-danger) 28%, transparent);
  background: color-mix(in srgb, var(--tnzi-ai-danger) 6%, var(--tnzi-ai-surface));
  border-radius: var(--tnzi-ai-control-radius-lg);
  color: var(--tnzi-ai-danger);
  font-size: var(--tnzi-ai-chat-font-size-label);
}
.t-chat-message__error-icon {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
.t-chat-message__error-retry {
  margin-left: auto;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border: none;
  background: none;
  color: var(--tnzi-ai-danger);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  cursor: pointer;
  padding: 2px 6px;
  border-radius: var(--tnzi-ai-control-radius-tiny);
}
.t-chat-message__error-retry:hover {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 10%, transparent);
}
.t-chat-message__handoff {
  align-self: stretch;
  min-width: 0;
  overflow-wrap: anywhere;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
}
.t-chat-message__stopped {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
  user-select: none;
}
.t-chat-message__stopped-mark {
  width: 9px;
  height: 9px;
  border-radius: calc(var(--tnzi-ai-radius-inner) / 2);
  background: currentColor;
  flex-shrink: 0;
}
</style>
