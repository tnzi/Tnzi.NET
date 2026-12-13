<script setup lang="ts">
/**
 * TQueuedMessages - a conversation's queued messages (a `MessageQueue`), over the composer in its
 * sticky band so they stay in view while the answer scrolls. Each one shows its attachments and can
 * be edited in place, removed, or sent now. While the turn runs, "Send now" hands it to the agent
 * without stopping anything when the turn can take messages; when it cannot (or the message carries
 * files the agent opens with its tools) the button says "Stop and send", because that is what it
 * does. A message handed to the agent says so and has no actions (an edit open on it closes); once the
 * agent takes it in it is a message of the conversation and leaves the list (`MessageQueue.items` does
 * not hold it). What happens to the messages later (when they go, when the agent reads them) is behind
 * an info button, not a line on the card. A held
 * message says why it waits (the turn was stopped, failed or was interrupted, its turn was refused,
 * the agent did not take it) and goes through its own "Send now", or with the other held ones through
 * "Resume sending" in the title row (one turn, in the order written). The list goes away when nothing
 * is queued, so it folds itself once the messages went out.
 *
 * A waiting message (`Queued` or `Held`) has a toggle for how it goes while the turn runs: off, it
 * goes into the turn when the turn can take it; on (pressed, an hourglass), it waits for the turn to
 * end. Its tooltip names it; a message already handed over or going out has none (it can no longer change).
 *
 * `folded` starts it as one line with a Show button (a phone, while answer cards take the room);
 * the user can open it again.
 *
 * Keyboard: in the editor Enter saves (not while an input method composes) and Escape cancels;
 * focus goes back to the message's Edit button either way.
 */
import { computed, nextTick, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { AiChatErrorCodes, type QueuedMessageDto } from '@tnzi/core/services/ai'
import { isImeComposing } from '@tnzi/core/utils'
import { useAiI18n, formatAiMessage } from '../../i18n/index'
import TButton from '../controls/TButton.vue'
import TIconButton from '../controls/TIconButton.vue'
import TInfoTip from '../controls/TInfoTip.vue'
import { vTooltip } from '../../headless/tooltip'
import { vScrollHint } from '../../headless/scroll-hint'
import { deliveryOf, isChangeable, queuedLine, queuedText, type MessageQueue } from '../../headless/message-queue'

const props = withDefaults(
  defineProps<{
    queue: MessageQueue
    /** Start folded to its title line (opened again with Show). */
    folded?: boolean
  }>(),
  { folded: false },
)

const t = useAiI18n()

const editing = ref<string | null>(null)
const draft = ref('')
const saving = ref(false)
const editor = ref<HTMLTextAreaElement[] | null>(null)
const root = ref<HTMLElement | null>(null)
const open = ref(!props.folded)
watch(() => props.folded, (folded) => (open.value = !folded))

const items = computed(() => props.queue.items.value)
const running = computed(() => props.queue.running.value)
const waiting = computed(() => items.value.filter((m) => m.state !== 'Held').length)
/* What the info beside the title says while the turn runs: the agent reads them as it works, unless
   one of those waiting would have to stop the turn (it goes as the next turn, with the ones after it). */
const toAgent = computed(() =>
  items.value.every((m) => !isChangeable(m) || (m.sendNowStopsTurn === false && deliveryOf(m) === 'IntoTurn')),
)
const busy = (id: string) => props.queue.busy.value.has(id)

/* An edited message that left (it went out, or was removed elsewhere) or can no longer be changed (it is
   going out, or with the agent: saving would be refused) ends its editing. */
watch(items, (list) => {
  const edited = editing.value ? list.find((m) => m.id === editing.value) : undefined
  if (editing.value && (!edited || !isChangeable(edited))) cancelEdit(false)
})

function focusEditButton(id: string): void {
  void nextTick(() => {
    root.value?.querySelector<HTMLElement>(`[data-queued-id="${CSS.escape(id)}"] [data-queued-edit]`)?.focus()
  })
}

function startEdit(item: QueuedMessageDto): void {
  editing.value = item.id
  draft.value = item.text
  void nextTick(() => {
    const box = editor.value?.[0]
    if (!box) return
    box.focus()
    box.setSelectionRange(box.value.length, box.value.length)
  })
}

function cancelEdit(refocus = true): void {
  const id = editing.value
  editing.value = null
  draft.value = ''
  if (refocus && id) focusEditButton(id)
}

async function save(id: string): Promise<void> {
  const text = queuedText(draft.value)
  if (!text || saving.value) return
  saving.value = true
  try {
    if (await props.queue.edit(id, text)) cancelEdit()
  } finally {
    saving.value = false
  }
}

function onEditorKeydown(event: KeyboardEvent, id: string): void {
  if (event.key === 'Escape') {
    event.preventDefault()
    event.stopPropagation()
    cancelEdit()
    return
  }
  if (event.key === 'Enter' && !event.shiftKey && !isImeComposing(event)) {
    event.preventDefault()
    void save(id)
  }
}

/** Why a held message did not go: the product's words for the codes it knows, else the server's text, else nothing. */
function reason(item: QueuedMessageDto): string {
  switch (item.failureCode) {
    case AiChatErrorCodes.ModelNotAllowed:
      return t.value.queue.reasonModel
    case AiChatErrorCodes.EffortNotAllowed:
      return t.value.queue.reasonEffort
    case AiChatErrorCodes.ChatAgentNotAllowed:
      return t.value.queue.reasonAgent
    case AiChatErrorCodes.UsageLimitReached:
      return t.value.queue.reasonLimit
    case AiChatErrorCodes.QueuedMessageInterrupted:
      return t.value.queue.reasonInterrupted
    case AiChatErrorCodes.QueuedMessageNotTaken:
      return t.value.queue.reasonNotTaken
    default:
      return item.failure?.trim() ?? ''
  }
}

function lineText(item: QueuedMessageDto): string | null {
  switch (queuedLine(item)) {
    case 'sending':
      return t.value.queue.sending
    case 'next':
      return t.value.queue.next
    case 'handed':
      return t.value.queue.handed
    case 'stopped':
      return t.value.queue.stopped
    case 'turn-failed':
      return t.value.queue.turnFailed
    case 'failed': {
      const why = reason(item)
      return why ? formatAiMessage(t.value.queue.failed, { reason: why }) : t.value.queue.failedNoReason
    }
    default:
      return null
  }
}

/** Sending it now stops the turn going on: the server says so per message; one that does not say (an older server) does. */
function stopsTurn(item: QueuedMessageDto): boolean {
  return running.value && item.sendNowStopsTurn !== false
}

function sendLabel(item: QueuedMessageDto): string {
  if (!running.value) return t.value.queue.send
  return stopsTurn(item) ? t.value.queue.stopAndSend : t.value.queue.sendNow
}

function sendHint(item: QueuedMessageDto): string | undefined {
  if (!running.value) return undefined
  return stopsTurn(item) ? t.value.queue.stopAndSendHint : t.value.queue.sendNowHint
}

/* The toggle flips it between going into the running turn and waiting for the turn's end. */
function toggleDelivery(item: QueuedMessageDto): void {
  void props.queue.setDelivery(item.id, deliveryOf(item) === 'AfterTurn' ? 'IntoTurn' : 'AfterTurn')
}

function attachmentName(attachment: { fileName?: string | null; mediaType: string }): string {
  return attachment.fileName || attachment.mediaType
}
</script>

<template>
  <section
    v-if="items.length > 0"
    ref="root"
    class="t-queued-messages"
    :class="{ 'is-folded': !open }"
    role="region"
    :aria-label="t.queue.region"
    data-queued-messages
  >
    <header class="t-queued-messages__head">
      <Icon icon="lucide:list-ordered" class="t-queued-messages__head-icon" aria-hidden="true" />
      <strong>{{ formatAiMessage(t.queue.title, { count: waiting > 0 ? waiting : items.length }) }}</strong>
      <span v-if="open && running && waiting > 0" class="t-queued-messages__hint" data-queued-hint>
        <TInfoTip :text="toAgent ? t.queue.hintToAgent : t.queue.hint" :label="t.queue.about" side="top" align="start" />
      </span>
      <TButton
        v-if="queue.held.value > 0"
        variant="secondary"
        size="tiny"
        class="t-queued-messages__resume"
        icon="lucide:play"
        :loading="queue.resuming.value"
        data-queued-resume
        @click="queue.resume()"
      >
        {{ t.queue.resume }}
      </TButton>
      <button
        type="button"
        class="t-queued-messages__toggle"
        :aria-expanded="open"
        data-queued-toggle
        @click="open = !open"
      >
        {{ open ? t.queue.hide : t.queue.show }}
        <Icon :icon="open ? 'lucide:chevron-down' : 'lucide:chevron-up'" aria-hidden="true" />
      </button>
    </header>
    <ol v-show="open" v-scroll-hint class="t-queued-messages__list t-ai-scroll" aria-live="polite">
      <li
        v-for="item in items"
        :key="item.id"
        class="t-queued-messages__item"
        :class="{ 'is-held': item.state === 'Held', 'is-failed': queuedLine(item) === 'failed' || queuedLine(item) === 'turn-failed', 'is-with-agent': !isChangeable(item) }"
        data-queued-message
        :data-queued-id="item.id"
        :data-state="item.state"
      >
        <template v-if="editing === item.id">
          <textarea
            ref="editor"
            v-model="draft"
            class="t-queued-messages__editor"
            rows="2"
            :aria-label="t.queue.editLabel"
            data-queued-editor
            @keydown="onEditorKeydown($event, item.id)"
          />
          <div class="t-queued-messages__edit-actions">
            <TButton variant="ghost" data-queued-cancel @click="cancelEdit()">{{ t.queue.cancel }}</TButton>
            <TButton variant="primary" :loading="saving" :disabled="!queuedText(draft)" data-queued-save @click="save(item.id)">
              {{ t.queue.save }}
            </TButton>
          </div>
        </template>
        <template v-else>
          <div class="t-queued-messages__body">
            <p v-if="item.text" class="t-queued-messages__text">{{ item.text }}</p>
            <ul
              v-if="item.attachments?.length"
              class="t-queued-messages__files"
              :aria-label="t.queue.attachments"
              data-queued-attachments
            >
              <li v-for="file in item.attachments" :key="file.id" class="t-queued-messages__file">
                <Icon :icon="file.mediaType.startsWith('image/') ? 'lucide:image' : 'lucide:paperclip'" aria-hidden="true" />
                <span>{{ attachmentName(file) }}</span>
              </li>
            </ul>
            <!-- A div, not a p: the info tip's panel is a block inside it -->
            <div v-if="lineText(item)" class="t-queued-messages__line" data-queued-line>
              {{ lineText(item) }}
              <TInfoTip v-if="queuedLine(item) === 'handed'" :text="t.queue.handedInfo" side="top" align="start" />
            </div>
          </div>
          <div v-if="isChangeable(item)" class="t-queued-messages__actions">
            <TIconButton
              icon="lucide:hourglass"
              :label="t.queue.afterTurn"
              :active="deliveryOf(item) === 'AfterTurn'"
              :disabled="busy(item.id)"
              data-queued-delivery
              :data-delivery="deliveryOf(item)"
              @click="toggleDelivery(item)"
            />
            <TIconButton icon="lucide:pencil" :label="t.queue.edit" :disabled="busy(item.id)" data-queued-edit @click="startEdit(item)" />
            <TIconButton icon="lucide:x" :label="t.queue.remove" tone="danger" :disabled="busy(item.id)" data-queued-remove @click="queue.remove(item.id)" />
            <!-- The secondary (outlined) button in either theme: it is one action of the row, not the page's
                 main one, and it must not read as the composer's send button. -->
            <TButton
              variant="secondary"
              v-tooltip="sendHint(item) ? { text: sendHint(item)!, side: 'top' } : undefined"
              :icon="stopsTurn(item) ? 'lucide:square' : 'lucide:arrow-up'"
              :loading="busy(item.id)"
              :aria-description="sendHint(item)"
              :data-stops-turn="stopsTurn(item) || undefined"
              data-queued-send-now
              @click="queue.sendNow(item.id)"
            >
              {{ sendLabel(item) }}
            </TButton>
          </div>
        </template>
      </li>
    </ol>
  </section>
</template>

<style scoped>
.t-queued-messages {
  width: 100%;
  box-sizing: border-box;
  flex-shrink: 0;
  padding: 8px 10px;
  border: none;
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-text);
  text-align: left;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 1.5;
}
.t-queued-messages__head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
  padding: 2px 4px 6px;
  color: var(--tnzi-ai-text-secondary);
}
.t-queued-messages.is-folded .t-queued-messages__head {
  padding-bottom: 2px;
}
.t-queued-messages__head strong {
  color: var(--tnzi-ai-text);
  font-weight: 600;
}
.t-queued-messages__head-icon {
  flex-shrink: 0;
}
.t-queued-messages__toggle {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  margin-left: auto;
  padding: 2px 6px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  cursor: pointer;
}
.t-queued-messages__resume {
  margin-left: auto;
}
.t-queued-messages__resume + .t-queued-messages__toggle {
  margin-left: 0;
}
.t-queued-messages__toggle:hover {
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text);
}
.t-queued-messages__toggle:focus-visible {
  outline: none;
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-queued-messages__list {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 4px;
  margin: 0;
  padding: 0;
  list-style: none;
  /* Many queued messages scroll among themselves: the composer's band must never outgrow the screen. */
  max-height: 32dvh;
  overflow-y: auto;
  overscroll-behavior: contain;
}
/* No `dvh` (Safari before 15.4): the same bound in `vh`. A `vh` line before
   the `dvh` one would not do: CSS minifiers drop it as overridden. */
@supports not (height: 1dvh) {
  .t-queued-messages__list {
    max-height: 32vh;
  }
}
.t-queued-messages__list[data-more-below] {
  mask-image: linear-gradient(to bottom, #000 calc(100% - 28px), transparent);
}
.t-queued-messages__item {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 8px;
  padding: 6px 4px 6px 10px;
  border-radius: var(--tnzi-ai-control-radius-lg);
  background: var(--tnzi-ai-hover);
}
.t-queued-messages__body {
  flex: 1 1 200px;
  min-width: 0;
}
.t-queued-messages__text {
  display: -webkit-box;
  margin: 0;
  overflow: hidden;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
  -webkit-line-clamp: 3;
  line-clamp: 3;
  -webkit-box-orient: vertical;
}
.t-queued-messages__hint {
  display: inline-flex;
  margin-left: -4px;
}
.t-queued-messages__line {
  display: flex;
  align-items: center;
  gap: 2px;
  margin: 2px 0 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
}
.t-queued-messages__item.is-failed .t-queued-messages__line {
  color: var(--tnzi-ai-danger);
}
.t-queued-messages__files {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 10px;
  margin: 2px 0 0;
  padding: 0;
  list-style: none;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
}
.t-queued-messages__file {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-queued-messages__item.is-with-agent .t-queued-messages__line {
  color: var(--tnzi-ai-text-secondary);
}
.t-queued-messages__item.is-held .t-queued-messages__text {
  color: var(--tnzi-ai-text-secondary);
}
.t-queued-messages__actions {
  display: flex;
  flex: none;
  align-items: center;
  gap: 2px;
  margin-left: auto;
}
.t-queued-messages__actions :deep(.t-button) {
  margin-left: 4px;
}
.t-queued-messages__editor {
  flex: 1 1 100%;
  box-sizing: border-box;
  min-height: 56px;
  max-height: 160px;
  padding: 6px 8px;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-surface);
  color: inherit;
  font: inherit;
  /* 16px on a phone: smaller text makes iOS zoom the page on focus. */
  --tnzi-ai-field-font-size: var(--tnzi-ai-font-size-lg);
  font-size: var(--tnzi-ai-field-font-size, var(--tnzi-ai-chat-font-size-label));
  resize: vertical;
}
.t-queued-messages__editor:focus {
  border-color: var(--tnzi-ai-focus-border);
  outline: none;
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-queued-messages__edit-actions {
  display: flex;
  flex: 1 1 100%;
  justify-content: flex-end;
  gap: 6px;
}
@media (min-width: 600px) {
  .t-queued-messages__editor {
    font-size: var(--tnzi-ai-chat-font-size-label);
  }
}
</style>
