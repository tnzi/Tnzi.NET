<script setup lang="ts">
/**
 * @experimental
 * TThreadMessage - one turn in a Manus-style thread.
 *
 * The package ships **two** message renderers because they are two different
 * layouts, not two skins:
 *
 *   - `TChatMessage` - classic transcript. Avatar on both sides, bubble on
 *     both sides. Reads as a conversation between two parties.
 *   - `TThreadMessage` (this one) - Manus/agent layout. The user gets a right
 *     aligned bubble with no avatar; the assistant gets a left byline row
 *     (optional: `showAgentByline`) and **no bubble at all**, so its answer
 *     reads as document body rather than as chat. That asymmetry is the whole
 *     point: it gives long agent output the full column width.
 *
 * The action row under an answer (copy, regenerate, ratings) shows while the
 * turn is hovered or something in it has keyboard focus; on a device without
 * hover it is always shown.
 *
 * Extracted from TChatApp, which rendered it inline. Anyone building a custom
 * shell can now get the same thread visuals without adopting the whole
 * TChatApp.
 *
 * State stays outside: `copied` is a prop and the clipboard write happens in
 * the consumer, so a thread of N messages keeps one reset timer instead of N.
 */
import { Icon } from '@iconify/vue'
import TMessageResponse from './TMessageResponse.vue'
import TMessageAttachments from './TMessageAttachments.vue'
import TReasoningStage from '../reasoning/TReasoningStage.vue'
import TToolRun from '../reasoning/TToolRun.vue'
import { replyToolCalls } from '../../headless/cli-tasks'
import { provideMessageToolCalls } from '../reasoning/sub-agent-view'
import { computed, nextTick, ref, useSlots } from 'vue'
import TRelativeTime from '../controls/TRelativeTime.vue'
import { vTooltip } from '../../headless/tooltip'
import { readableText, useReadAloud } from '../../headless/read-aloud'
import { useAiI18n } from '../../i18n/index'
import { formatCompactNumber } from '../../utils/format'
import TUsageLimitNotice from './TUsageLimitNotice.vue'
import { USAGE_LIMIT_REACHED_ERROR_CODE } from '../../headless/usage-limits'
import { isImeComposing } from '@tnzi/core/utils'
import { useAutoGrowTextarea } from '../../headless/useAutoGrowTextarea'
import { useReasoningActivity } from '../../headless/useReasoningActivity'
import type { ChatMessage } from '../../headless/useChat'
import { replyParts, segmentReply, type ReplyPart, type SegmentedReply } from './reply-segments'

const props = withDefaults(
  defineProps<{
    message: ChatMessage
    /** Shown when the message carries no `agentName` of its own. Defaults to
     *  the current locale's. */
    agentName?: string
    /** Small tag after the agent name (e.g. "Pro", "Lite"). */
    agentLabel?: string
    /**
     * The agent's mark at the start of the byline: an Iconify icon name, drawn
     * in the byline's tile. The `agent-mark` slot replaces the tile instead.
     */
    agentIcon?: string
    /**
     * The mark while this answer is still being written (an animated variant of
     * `agentIcon`, say). Unset, the mark does not change while streaming. With
     * the byline off it is also the "still writing" mark, in place of the
     * pulsing dot.
     */
    agentStreamingIcon?: string
    /**
     * The row above the answer: the agent's mark, name and label (or the `role`
     * slot). Off, the answer starts with its text; a reply with no text yet shows
     * a "still writing" mark where it will appear (a pulsing dot, or the
     * streaming mark when one is given), and the caret at the end of the text
     * takes over once words arrive.
     */
    showAgentByline?: boolean
    /** Renders the copy button in its confirmed state. */
    copied?: boolean
    /** Render the action row under assistant turns. */
    showActions?: boolean
    /** Render the tool-call cards the turn reports (`message.toolCalls`). */
    showToolCalls?: boolean
    /** Render the token line under the answer (`message.usage`). */
    showUsage?: boolean
    /**
     * Offer to edit this user message (inline). The edit is emitted; the consumer sends it
     * (`useChatThreads().editMessage`).
     */
    enableEdit?: boolean
    /**
     * The edit action is unavailable for now (a reply is streaming). Its row keeps its
     * place: taking it away moved every message below it, and the whole transcript
     * jumped when a reply started and again when it ended.
     */
    editDisabled?: boolean
    /**
     * A record to read, not a conversation to act in: no Retry on a failed answer (its failure
     * line still says that and why it failed), no action row (copy, regenerate, ratings, the
     * `actions` slot) and no edit of a user message, whatever `showActions` and `enableEdit` say.
     */
    readonly?: boolean
    /**
     * The last answer of the conversation: its action row stays in view. The
     * rows of earlier messages show on hover (a tap on a touch screen).
     */
    last?: boolean
    /** A retry under a user message (asks for its answer again: `retry`). */
    enableRetry?: boolean
    /** The relative time in the action row ("5 days ago", the full time on hover). */
    showTime?: boolean
    /** The language of the message, for read aloud. */
    lang?: string
  }>(),
  {
    agentLabel: '',
    agentIcon: 'lucide:sparkles',
    agentStreamingIcon: undefined,
    showAgentByline: true,
    copied: false,
    showActions: true,
    showToolCalls: true,
    showUsage: false,
    enableEdit: false,
    editDisabled: false,
    readonly: false,
    last: false,
    enableRetry: false,
    showTime: true,
    lang: undefined,
  },
)

const emit = defineEmits<{
  copy: [messageId: string]
  regenerate: [messageId: string]
  feedback: [messageId: string, type: 'positive' | 'negative']
  /** The user edited this message: the new text, to send in its place. */
  edit: [messageId: string, content: string]
  /** Retry under a user message: answer it again. */
  retry: [messageId: string]
}>()

/* Read aloud: a button only when the app gave the conversation a voice. */
const readAloud = useReadAloud()
const speaking = computed(() => readAloud?.speakingId.value === props.message.id)
function toggleReadAloud(): void {
  readAloud?.toggle(props.message.id, readableText(props.message.content), props.lang)
}

/* With no hover (a touch screen) a tap on the message shows its action row;
   a tap on the row itself does not hide it again. */
const revealed = ref(false)
function onMessageTap(event: MouseEvent): void {
  if (typeof window === 'undefined' || !window.matchMedia?.('(hover: none)').matches) return
  if ((event.target as Element | null)?.closest('.t-thread-message__actions, a, button, textarea')) return
  revealed.value = !revealed.value
}

const t = useAiI18n()

const displayAgentName = computed(
  () => props.message.agentName || props.agentName || t.value.chat.agentName,
)

const isStreaming = computed(() => props.message.isStreaming ?? false)

/* The run only waits on background tasks (status 'waiting'): its answer is done and the
   conversation is free, so this says quietly what still runs (the tasks the server
   reported, by what they do), with no working mark and no actions. */
const waiting = computed(() => props.message.status === 'waiting')
const waitingTasks = computed(() =>
  (props.message.backgroundTasks ?? []).map((task) => task.description || task.id).join(', '),
)

/* The thinking block runs while thinking is what arrives, not for the whole turn. */
const { isReasoning } = useReasoningActivity(() => props.message)

/* The byline's mark: the streaming variant while the answer is being written,
   when there is one. */
const markIcon = computed(() =>
  isStreaming.value && props.agentStreamingIcon ? props.agentStreamingIcon : props.agentIcon,
)

/* The rating the message carries (from the thread's history, or written by the
   consumer when a click lands), so the pressed thumb shows. */
const ratedPositive = computed(() => props.message.feedbackRating === true)
const ratedNegative = computed(() => props.message.feedbackRating === false)

/* The answer and its tool cards in reading order: a card that says where in the
   text it happened (external CLI agents) sits there; one that does not leads.
   Calls a sub-agent made are not the reply's: they are in the sub-agent's own view. */
/* A sub-agent's own calls are found among the message's (its step, opened in place, shows them). */
provideMessageToolCalls(computed(() => props.message.toolCalls ?? []))

const reply = computed<SegmentedReply>(() =>
  props.showToolCalls
    ? segmentReply(props.message.content, replyToolCalls(props.message.toolCalls))
    : { lead: [], segments: [{ text: props.message.content, toolCalls: [] }] },
)

/* The reply as text and runs of tool calls: calls made back to back, with no text
   between them, read as one line (`TToolRun`). */
const parts = computed<ReplyPart[]>(() => replyParts(reply.value))

/* The run still going: the answer streams and nothing has been written after it
   (the text after it is still blank). */
const activeRunIndex = computed(() => {
  if (!props.message.isStreaming) return -1
  const list = parts.value
  const tail = list[list.length - 1]
  const before = list[list.length - 2]
  return tail?.kind === 'text' && !tail.text.trim() && before?.kind === 'run' ? list.length - 2 : -1
})

/* The last piece of text still renders while the answer streams (its caret), and
   for an answer with no text that did not fail (as before the cards moved in). */
const showFinalResponse = computed(
  () =>
    (props.message.isStreaming ?? false)
    || (!props.message.content && props.message.status !== 'error' && props.message.status !== 'usage_limit'
        && props.message.status !== 'compacted'),
)

/* With the byline off nothing else says "still writing" before the first words
   (the caret lives at the end of the text) or while the agent works between two
   pieces of text (a tool card is the last thing on screen). */
const showPendingMark = computed(() => {
  if (props.showAgentByline || !props.message.isStreaming) return false
  const last = reply.value.segments[reply.value.segments.length - 1]
  return !last || !last.text.trim()
})

/* That mark is the product's own working mark when it gave one (the
   `agent-mark` slot, else `agentStreamingIcon`), otherwise the pulsing dot.
   `agentIcon` alone does not count: it is the idle mark, and a still one would
   not say "working". */
const slots = useSlots()
const pendingUsesMark = computed(() => Boolean(slots['agent-mark'] || props.agentStreamingIcon))

/* While a run of tool calls is the last thing on screen, the mark moves onto the
   start of the run's line instead of sitting under it: one sign of work, never two. */
const markInRun = computed(() => showPendingMark.value && activeRunIndex.value >= 0)

/* The usage-limit outcome: whose limit it was (this deployment's limit for the
   user, or the external CLI's own account), and when it resets. */
const usageLimitScope = computed<'user' | 'account'>(() =>
  props.message.errorCode === USAGE_LIMIT_REACHED_ERROR_CODE ? 'user' : 'account',
)

/* Inline edit of a user message. */
const editing = ref(false)
const draft = ref('')
const editor = ref<HTMLTextAreaElement | null>(null)

/* The field grows with the text, so the whole message is in view while it is
   edited; past this it scrolls. */
const EDITOR_MAX_HEIGHT = 480
const resizeEditor = useAutoGrowTextarea(editor, draft, EDITOR_MAX_HEIGHT)

function startEdit(): void {
  draft.value = props.message.content
  editing.value = true
  void nextTick(() => {
    resizeEditor()
    const el = editor.value
    if (!el) return
    el.focus()
    el.setSelectionRange(el.value.length, el.value.length)
  })
}

function cancelEdit(): void {
  editing.value = false
}

function submitEdit(): void {
  const content = draft.value.trim()
  if (!content) return
  editing.value = false
  if (content !== props.message.content.trim()) emit('edit', props.message.id, content)
}

function onEditKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    event.preventDefault()
    cancelEdit()
  } else if (event.key === 'Enter' && !event.shiftKey && !isImeComposing(event)) {
    event.preventDefault()
    submitEdit()
  }
}
</script>

<template>
  <div
    class="t-thread-message"
    :class="[`t-thread-message--${message.role}`, { 't-thread-message--waiting': waiting, 'is-last': last, 'is-revealed': revealed }]"
    @click="onMessageTap"
    :aria-busy="message.role !== 'user' && message.isStreaming ? 'true' : undefined"
  >
    <template v-if="message.role === 'user'">
      <TMessageAttachments
        v-if="message.attachments?.length"
        :attachments="message.attachments"
        class="t-thread-message__attachments"
      />
      <!-- The app's own content for this message (cards for items it carries in
           `metadata`), between the attachments and the bubble. Shown while the
           text is being edited too: it is not part of the text. -->
      <div v-if="$slots['user-content']" class="t-thread-message__user-content">
        <slot name="user-content" :message="message" />
      </div>
      <div v-if="editing" class="t-thread-message__editor">
        <textarea
          ref="editor"
          v-model="draft"
          class="t-thread-message__editor-input"
          rows="1"
          :aria-label="t.chat.editMessage"
          @keydown="onEditKeydown"
        />
        <div class="t-thread-message__editor-actions">
          <button type="button" class="t-thread-message__editor-btn" @click="cancelEdit">
            {{ t.chat.cancelEdit }}
          </button>
          <button
            type="button"
            class="t-thread-message__editor-btn t-thread-message__editor-btn--primary"
            :disabled="!draft.trim()"
            @click="submitEdit"
          >
            {{ t.chat.saveEdit }}
          </button>
        </div>
      </div>
      <template v-else>
        <div v-if="message.content" class="t-thread-message__bubble t-thread-message__bubble--user">
          {{ message.content }}
        </div>
        <div
          v-if="!readonly && (showActions || enableEdit)"
          class="t-thread-message__actions t-thread-message__actions--user"
        >
          <TRelativeTime v-if="showTime && message.createdAt" class="t-thread-message__time" :time="message.createdAt" focusable />
          <button
            v-if="enableRetry"
            v-tooltip="t.common.retry"
            type="button"
            class="t-thread-message__action"
            :aria-label="t.common.retry"
            :disabled="editDisabled"
            data-message-retry
            @click="emit('retry', message.id)"
          >
            <Icon icon="lucide:rotate-ccw" />
          </button>
          <button
            v-if="enableEdit"
            v-tooltip="t.chat.editMessage"
            type="button"
            class="t-thread-message__action"
            :aria-label="t.chat.editMessage"
            :disabled="editDisabled"
            data-message-edit
            @click="startEdit"
          >
            <Icon icon="lucide:pencil" />
          </button>
          <button
            v-if="showActions"
            v-tooltip="copied ? t.chat.copied : t.chat.copy"
            type="button"
            class="t-thread-message__action"
            :aria-label="copied ? t.chat.copied : t.chat.copy"
            data-message-copy
            @click="emit('copy', message.id)"
          >
            <Icon :icon="copied ? 'lucide:check' : 'lucide:copy'" />
          </button>
        </div>
      </template>
    </template>

    <template v-else>
      <slot v-if="showAgentByline" name="role" :message="message">
        <div class="t-thread-message__role">
          <slot name="agent-mark" :message="message" :streaming="isStreaming" placement="byline">
            <span class="t-thread-message__brand" aria-hidden="true">
              <Icon :icon="markIcon" />
            </span>
          </slot>
          <strong>{{ displayAgentName }}</strong>
          <span v-if="agentLabel" class="t-thread-message__tag">{{ agentLabel }}</span>
          <span
            v-if="message.isStreaming"
            class="t-thread-message__streaming"
            :aria-label="t.chat.streaming"
          >●</span>
        </div>
      </slot>

      <TReasoningStage
        v-if="message.reasoning"
        :status="isReasoning ? 'running' : 'done'"
      >
        {{ message.reasoning }}
      </TReasoningStage>

      <!-- The answer in reading order: text, and the tool calls made between its
           pieces, each run of them one line where the agent made them (calls that
           do not say where, from built-in agents, lead). Whatever text arrived stays
           visible; a failure is said UNDER it rather than replacing it, so a stream
           that died halfway keeps its half. -->
      <template v-for="(part, p) in parts" :key="p">
        <TMessageResponse
          v-if="part.kind === 'text' && (part.text.trim() || (part.last && showFinalResponse && !showPendingMark))"
          class="t-thread-message__body"
          :content="part.text"
          :streaming="part.kind === 'text' && part.last && (message.isStreaming ?? false)"
        />
        <TToolRun
          v-else-if="part.kind === 'run'"
          class="t-thread-message__tools"
          :tool-calls="part.toolCalls"
          :streaming="message.isStreaming ?? false"
          :active="p === activeRunIndex"
        >
          <template v-if="markInRun && p === activeRunIndex" #mark>
            <span
              v-if="pendingUsesMark"
              class="t-thread-message__run-mark"
              role="status"
              :aria-label="t.chat.generating"
            >
              <slot name="agent-mark" :message="message" :streaming="isStreaming" placement="pending" :in-run="true">
                <Icon :icon="agentStreamingIcon ?? ''" aria-hidden="true" />
              </slot>
            </span>
            <span
              v-else
              class="t-thread-message__pending t-thread-message__pending--in-run"
              role="status"
              :aria-label="t.chat.generating"
            />
          </template>
        </TToolRun>
      </template>
      <span
        v-if="showPendingMark && !markInRun && pendingUsesMark"
        class="t-thread-message__pending-mark"
        role="status"
        :aria-label="t.chat.generating"
      >
        <slot name="agent-mark" :message="message" :streaming="isStreaming" placement="pending">
          <Icon :icon="agentStreamingIcon ?? ''" aria-hidden="true" />
        </slot>
      </span>
      <span
        v-else-if="showPendingMark && !markInRun"
        class="t-thread-message__pending"
        role="status"
        :aria-label="t.chat.generating"
      />
      <div v-if="waiting" class="t-thread-message__waiting" role="status">
        <Icon icon="lucide:activity" class="t-thread-message__waiting-icon" aria-hidden="true" />
        <span>{{ t.chat.waitingForBackgroundTasks }}</span>
        <span v-if="waitingTasks" class="t-thread-message__waiting-tasks">{{ waitingTasks }}</span>
      </div>
      <div v-if="message.status === 'error'" class="t-thread-message__error" role="alert">
        <Icon icon="lucide:circle-alert" class="t-thread-message__error-icon" />
        <span>{{ message.error || t.chat.errorGeneric }}</span>
        <button
          v-if="!readonly"
          type="button"
          class="t-thread-message__error-retry"
          @click="emit('regenerate', message.id)"
        >
          <Icon icon="lucide:rotate-ccw" />
          {{ t.common.retry }}
        </button>
      </div>
      <TUsageLimitNotice
        v-else-if="message.status === 'usage_limit'"
        variant="inline"
        :scope="usageLimitScope"
        :window="message.usageLimitWindow ?? null"
        :resets-at="message.usageLimitResetsAt ?? null"
      />
      <div v-else-if="message.status === 'stopped'" class="t-thread-message__stopped">
        <span class="t-thread-message__stopped-mark" aria-hidden="true" />
        {{ t.chat.generationStopped }}
      </div>
      <!-- A /compact turn has no answer of its own: one quiet line says what happened, with no copy, rating or regenerate. -->
      <div v-else-if="message.status === 'compacted'" class="t-thread-message__stopped" role="status">
        {{ t.chat.conversationCompacted }}
      </div>

      <div v-if="showUsage && message.usage && !message.isStreaming" class="t-thread-message__usage">
        <span>{{ t.token.input }} {{ formatCompactNumber(message.usage.inputTokens) }}</span>
        <span aria-hidden="true">·</span>
        <span>{{ t.token.output }} {{ formatCompactNumber(message.usage.outputTokens) }}</span>
      </div>

      <div
        v-if="showActions && !readonly && !message.isStreaming && !waiting && message.status !== 'compacted'"
        class="t-thread-message__actions"
      >
        <slot name="actions" :message="message" :copied="copied">
          <button
            v-tooltip="copied ? t.chat.copied : t.chat.copy"
            type="button"
            class="t-thread-message__action"
            :aria-label="copied ? t.chat.copied : t.chat.copy"
            data-message-copy
            @click="emit('copy', message.id)"
          >
            <Icon :icon="copied ? 'lucide:check' : 'lucide:copy'" />
          </button>
          <button
            v-if="readAloud && message.content"
            v-tooltip="speaking ? t.chat.stopReading : t.chat.readAloud"
            type="button"
            class="t-thread-message__action"
            :class="{ 'is-active': speaking }"
            :aria-label="speaking ? t.chat.stopReading : t.chat.readAloud"
            :aria-pressed="speaking"
            data-message-read-aloud
            @click="toggleReadAloud"
          >
            <Icon :icon="speaking ? 'lucide:square' : 'lucide:volume-2'" />
          </button>
          <button
            v-tooltip="t.chat.like"
            type="button"
            class="t-thread-message__action"
            :class="{ 'is-active': ratedPositive }"
            :aria-label="t.chat.like"
            :aria-pressed="ratedPositive"
            @click="emit('feedback', message.id, 'positive')"
          >
            <Icon icon="lucide:thumbs-up" />
          </button>
          <button
            v-tooltip="t.chat.dislike"
            type="button"
            class="t-thread-message__action"
            :class="{ 'is-active': ratedNegative }"
            :aria-label="t.chat.dislike"
            :aria-pressed="ratedNegative"
            @click="emit('feedback', message.id, 'negative')"
          >
            <Icon icon="lucide:thumbs-down" />
          </button>
          <button
            v-tooltip="t.chat.regenerate"
            type="button"
            class="t-thread-message__action"
            :aria-label="t.chat.regenerate"
            @click="emit('regenerate', message.id)"
          >
            <Icon icon="lucide:refresh-ccw" />
          </button>
        </slot>
        <TRelativeTime v-if="showTime && message.createdAt" class="t-thread-message__time" :time="message.createdAt" focusable />
      </div>

      <slot name="after" :message="message" />
    </template>
  </div>
</template>

<style scoped>
.t-thread-message {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.t-thread-message--user { align-items: flex-end; }
.t-thread-message__editor {
  display: flex;
  flex-direction: column;
  gap: 8px;
  /* The whole reading column, not the bubble's width: the text being edited
     wraps as little as it can. */
  align-self: stretch;
  width: 100%;
}
.t-thread-message__editor-input {
  display: block;
  box-sizing: border-box;
  width: 100%;
  resize: none;
  padding: 12px 16px;
  border-radius: var(--tnzi-ai-radius-surface);
  border: 1px solid var(--tnzi-ai-border-strong);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-field-font-size, 15px);
  line-height: 1.6;
  outline: none;
  transition: border-color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease),
    box-shadow var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-thread-message__editor-input:focus {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-thread-message__editor-actions { display: flex; justify-content: flex-end; gap: 8px; }
.t-thread-message__editor-btn {
  padding: 6px 14px;
  border-radius: var(--tnzi-ai-radius-pill);
  border: none;
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-font-size-sm);
  cursor: pointer;
}
.t-thread-message__editor-btn--primary {
  border-color: transparent;
  background: var(--tnzi-ai-fill-primary);
  color: var(--tnzi-ai-on-fill-primary);
}
.t-thread-message__editor-btn:disabled { opacity: 0.5; cursor: default; }
.t-thread-message__attachments { max-width: 75%; justify-content: flex-end; }
/* `#user-content`: the bubble's width at most, right-aligned like it; a slot
   whose content rendered nothing takes no room (no gap). */
.t-thread-message__user-content {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 8px;
  max-width: 75%;
  min-width: 0;
}
.t-thread-message__user-content:not(:has(> *)) { display: none; }
/* The user's words: a grey wash (ink at 5%, white at 5% in the dark), no
   border, right-aligned, at most 85% of the column. The `Message` theme block
   sets its corner, padding and width. */
.t-thread-message__bubble--user {
  box-sizing: border-box;
  padding: var(--tnzi-ai-message-bubble-padding, 12px 16px);
  background: var(--tnzi-ai-fill-bubble);
  border-radius: var(--tnzi-ai-message-bubble-radius, var(--tnzi-ai-radius-surface));
  max-width: var(--tnzi-ai-message-bubble-max-width, 85%);
  font-family: var(--tnzi-ai-font-prose);
  font-size: var(--tnzi-ai-type-prose-size);
  line-height: var(--tnzi-ai-type-prose-line-height);
  color: var(--tnzi-ai-text);
  white-space: pre-wrap;
  word-break: break-word;
}
.t-thread-message__role {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: var(--tnzi-ai-font-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-thread-message__role strong {
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
.t-thread-message__brand {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: var(--tnzi-ai-text);
  color: var(--tnzi-ai-bg);
  font-size: var(--tnzi-ai-font-size-sm);
  flex-shrink: 0;
}
.t-thread-message__tag {
  font-size: var(--tnzi-ai-font-size-2xs);
  padding: 1px 6px;
  border: none;
  background: var(--tnzi-ai-fill-secondary);
  border-radius: var(--tnzi-ai-radius-inner);
  color: var(--tnzi-ai-text-tertiary);
  font-weight: 500;
  letter-spacing: 0.02em;
}
.t-thread-message__streaming {
  color: var(--tnzi-ai-accent-text);
  animation: t-thread-message-pulse 1s infinite;
}
@keyframes t-thread-message-pulse {
  0%, 100% { opacity: 1; }
  50% { opacity: 0.3; }
}
/* The answer: no bubble, the prose face at 15/21 (the `prose` text style). */
.t-thread-message__body {
  font-family: var(--tnzi-ai-font-prose);
  font-size: var(--tnzi-ai-type-prose-size);
  line-height: var(--tnzi-ai-type-prose-line-height);
  font-weight: var(--tnzi-ai-font-weight-regular);
  word-break: break-word;
  color: var(--tnzi-ai-text);
}
/* An answer that opens with a heading starts flush with the turn, like one that
   opens with a paragraph: without a byline above it, the heading's top margin
   was a gap with nothing to separate. */
.t-thread-message__body > :deep(:first-child) { margin-top: 0; }
/* The markdown takes the answer's prose size and line height (its own default
   is the smaller size it has elsewhere, in panels and previews). */
.t-thread-message__body :deep(.t-stream-markdown) {
  font-size: inherit;
  line-height: inherit;
}
/* The "still writing" mark when there is no byline: the same dot, colour and
   pulse as the caret the markdown puts at the end of the text, so the signal
   does not change shape when the first words arrive. */
.t-thread-message__pending {
  width: 8px;
  height: 8px;
  margin: 7px 0;
  border-radius: 50%;
  background: var(--tnzi-ai-node-active, var(--tnzi-ai-accent));
  animation: t-thread-message-pulse 1s ease-in-out infinite;
}
/* The same signal in the product's own mark: one line of the answer tall (the
   prose line height), so the first words take its place without
   the turn changing height. No pulse: the mark is expected to carry its own
   motion (an animated SVG), and pulsing it as well would be two animations. */
.t-thread-message__pending-mark {
  display: inline-flex;
  align-items: center;
  align-self: flex-start;
  height: var(--tnzi-ai-type-prose-line-height);
  font-size: var(--tnzi-ai-font-size-xl);
  line-height: 1;
  color: var(--tnzi-ai-text);
}
/* A run of tool calls sits between the pieces of text it was made between; its
   line is 32px tall, so the turn's 8px gap is enough on either side. */
.t-thread-message__tools { margin: -4px 0; }
/* The working mark at the start of a run's line: one line of the run (20px), the
   product's mark scaled to it. */
.t-thread-message__run-mark {
  display: inline-flex;
  align-items: center;
  height: 20px;
  font-size: var(--tnzi-ai-font-size-lg);
  line-height: 1;
  color: var(--tnzi-ai-text);
}
.t-thread-message__pending--in-run { margin: 0 4px; }
.t-thread-message__usage {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-tertiary);
  user-select: none;
}
.t-thread-message__error {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 10px 14px;
  border: 1px solid color-mix(in srgb, var(--tnzi-ai-danger) 28%, transparent);
  background: color-mix(in srgb, var(--tnzi-ai-danger) 6%, var(--tnzi-ai-surface));
  border-radius: var(--tnzi-ai-control-radius-lg);
  color: var(--tnzi-ai-danger);
  font-size: var(--tnzi-ai-font-size-md);
}
.t-thread-message__error-icon {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
.t-thread-message__error-retry {
  margin-left: auto;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border: none;
  background: none;
  color: var(--tnzi-ai-danger);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  cursor: pointer;
  padding: 2px 6px;
  border-radius: var(--tnzi-ai-control-radius-tiny);
}
.t-thread-message__error-retry:hover {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 10%, transparent);
}
.t-thread-message__waiting {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 6px;
  font-size: var(--tnzi-ai-font-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-thread-message__waiting-icon {
  width: 13px;
  height: 13px;
  flex-shrink: 0;
}
.t-thread-message__waiting-tasks {
  color: var(--tnzi-ai-text-tertiary);
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-thread-message__stopped {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 6px;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-tertiary);
  user-select: none;
}
.t-thread-message__stopped-mark {
  width: 9px;
  height: 9px;
  border-radius: calc(var(--tnzi-ai-radius-inner) / 2);
  background: currentColor;
  flex-shrink: 0;
}

/* The action row under a message: 24px icon buttons that only change colour
   on hover (no fill), each named by a tooltip, and the relative time.
   Under the last answer it stays; under the others it fades in 100ms after
   the pointer comes over the message (120ms) and goes at once when it leaves
   (60ms), and shows while something in the message has keyboard focus. With
   no hover (a touch screen) a tap on the message shows it. Its room is kept
   either way, so showing it moves nothing. */
.t-thread-message__actions {
  display: flex;
  align-items: center;
  gap: 2px;
  min-height: var(--tnzi-ai-message-action-size, 24px);
  margin-top: -4px;
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-instant) var(--tnzi-ai-easing-out);
}
.t-thread-message__actions--user {
  justify-content: flex-end;
}
.t-thread-message:hover .t-thread-message__actions,
.t-thread-message:has(:focus-visible) .t-thread-message__actions,
.t-thread-message.is-last .t-thread-message__actions,
.t-thread-message.is-revealed .t-thread-message__actions {
  opacity: 1;
}
.t-thread-message:hover .t-thread-message__actions {
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing-snap) 100ms;
}
/* No hover: the last answer's row, and a tapped message's. */
@media (hover: none) {
  .t-thread-message:hover .t-thread-message__actions { opacity: 0; }
  .t-thread-message.is-last .t-thread-message__actions,
  .t-thread-message.is-revealed .t-thread-message__actions { opacity: 1; }
}
.t-thread-message__action {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  width: var(--tnzi-ai-message-action-size, 24px);
  height: var(--tnzi-ai-message-action-size, 24px);
  padding: 0;
  border: none;
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  border-radius: var(--tnzi-ai-message-action-radius, var(--tnzi-ai-control-radius-tiny));
  font-family: inherit;
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: var(--tnzi-ai-font-weight-control);
  cursor: pointer;
  transition: color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-thread-message__action:hover:not(:disabled) {
  color: var(--tnzi-ai-text);
}
.t-thread-message__action:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-thread-message__action:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 1px;
}
/* A pressed rating, or the message being read, is said by its colour alone. */
.t-thread-message__action.is-active { color: var(--tnzi-ai-accent-text); }
.t-thread-message__action > .iconify {
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: inherit;
}
.t-thread-message__action--with-label {
  width: auto;
  padding: 0 8px;
}
/* "5 days ago": the full date and time is its tooltip. */
.t-thread-message__time {
  padding: 0 4px;
  font-size: var(--tnzi-ai-font-size-2xs);
  color: var(--tnzi-ai-text-tertiary);
}
</style>
