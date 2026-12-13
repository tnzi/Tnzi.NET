<script setup lang="ts">
/**
 * TResolutionReceipt - what stays in the conversation once a card the agent waited on is resolved
 * (`ResolutionReceiptModel`): one line of what was decided ("You allowed Bash: npm test"), a
 * question's answers question by question, a plan folded under its line, and where and when it was
 * answered. Always in view: it is not a step of the tool run it sits in. Takes every word from its
 * model and props.
 */
import { Icon } from '@iconify/vue'
import TStreamMarkdown from '../streaming/TStreamMarkdown.vue'
import type { ResolutionReceiptModel } from '../../headless/resolution-receipt'

defineProps<{
  receipt: ResolutionReceiptModel
  /** The summary of the folded plan. */
  planLabel: string
}>()
</script>

<template>
  <div
    class="t-resolution-receipt"
    :class="`is-${receipt.tone}`"
    role="note"
    :data-receipt="receipt.kind"
    :data-receipt-tone="receipt.tone"
  >
    <p class="t-resolution-receipt__line">
      <Icon :icon="receipt.icon" class="t-resolution-receipt__icon" aria-hidden="true" />
      <span class="t-resolution-receipt__text">{{ receipt.text }}</span>
    </p>
    <dl v-if="receipt.answers.length" class="t-resolution-receipt__answers">
      <div v-for="(item, index) in receipt.answers" :key="index" class="t-resolution-receipt__answer" data-receipt-answer>
        <dt>{{ item.question }}</dt>
        <dd>{{ item.answer }}</dd>
      </div>
    </dl>
    <details v-if="receipt.plan" class="t-resolution-receipt__plan" data-receipt-plan>
      <summary>{{ planLabel }}</summary>
      <TStreamMarkdown class="t-resolution-receipt__plan-body" :content="receipt.plan" />
    </details>
    <p v-if="receipt.footer" class="t-resolution-receipt__footer" data-receipt-footer>{{ receipt.footer }}</p>
  </div>
</template>

<style scoped>
.t-resolution-receipt {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
  max-width: 100%;
  padding: 8px 12px;
  border: 1px solid var(--tnzi-ai-border);
  border-left-width: 3px;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-surface);
  font-size: var(--tnzi-ai-chat-font-size-label);
  color: var(--tnzi-ai-text);
}
.t-resolution-receipt.is-allow {
  border-left-color: var(--tnzi-ai-success);
}
.t-resolution-receipt.is-deny {
  border-left-color: var(--tnzi-ai-danger);
}
.t-resolution-receipt.is-muted {
  color: var(--tnzi-ai-text-secondary);
}
.t-resolution-receipt__line {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  margin: 0;
}
.t-resolution-receipt__icon {
  flex-shrink: 0;
  margin-top: 2px;
  color: var(--tnzi-ai-text-tertiary);
}
.t-resolution-receipt__text {
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-resolution-receipt__answers {
  display: flex;
  flex-direction: column;
  gap: 4px;
  margin: 0 0 0 22px;
}
.t-resolution-receipt__answer dt {
  color: var(--tnzi-ai-text-secondary);
  overflow-wrap: anywhere;
}
.t-resolution-receipt__answer dd {
  margin: 0;
  font-weight: 500;
  overflow-wrap: anywhere;
}
.t-resolution-receipt__plan {
  margin-left: 22px;
}
.t-resolution-receipt__plan summary {
  cursor: pointer;
  color: var(--tnzi-ai-text-secondary);
}
.t-resolution-receipt__plan-body {
  margin-top: 6px;
}
.t-resolution-receipt__footer {
  margin: 0 0 0 22px;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
}
</style>
