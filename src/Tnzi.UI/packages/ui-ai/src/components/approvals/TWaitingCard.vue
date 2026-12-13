<script setup lang="ts">
/**
 * TWaitingCard - what an agent waits for in a conversation (`WaitingCardModel`): the event ("Waiting
 * for the build to finish"), what it concerns (`model.subject`, a link when it has `href` or `open`),
 * and the time left before the deadline wakes the agent or ends the wait, counted down live (the full
 * time on hover). Says `due` when the deadline comes while the card still says it waits, so the page
 * can fetch the outcome.
 *
 * `cancel` is the page's way to call the wait off: the Stop waiting button is busy while it runs, and a
 * failure shows in a toast (the card stays as it is). The page then hands the card its new status.
 * Once over (woken by the event or the deadline, cancelled, expired) the card shows one state line in
 * place of the countdown and has no button.
 */
import { computed, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import TButton from '../controls/TButton.vue'
import { useToast } from '../controls/toast'
import { useAiI18n, formatAiMessage } from '../../i18n/index'
import { useNow } from '../../headless/useNow'
import { secondsLeft } from '../../headless/approval-card'
import {
  isWaitOver,
  waitingCountdownText,
  waitingState,
  type WaitingCardLabels,
  type WaitingCardModel,
} from '../../headless/waiting-card'

const props = defineProps<{
  model: WaitingCardModel
  /** Calls the wait off; without it the card offers no way to. */
  cancel?: (() => Promise<void> | void) | null
}>()

const emit = defineEmits<{
  /** The deadline came while the card still says it waits. */
  due: []
}>()

const t = useAiI18n()
const toast = useToast()

const labels = computed<WaitingCardLabels>(() => {
  const words = t.value.waiting
  return {
    wakesIn: words.wakesIn,
    givesUpIn: words.givesUpIn,
    due: words.due,
    hours: words.hours,
    days: words.days,
    woken: words.woken,
    wokenAtDeadline: words.wokenAtDeadline,
    cancelled: words.cancelled,
    expired: words.expired,
  }
})

const over = computed(() => isWaitOver(props.model.status))
const counting = computed(() => !over.value && !!props.model.deadlineAt)
const now = useNow(() => counting.value)
const state = computed(() => waitingState(props.model.status, labels.value))
const countdown = computed(() => (over.value ? null : waitingCountdownText(props.model, now.value, labels.value)))
const deadlineTitle = computed(() => {
  const at = props.model.deadlineAt ? new Date(props.model.deadlineAt) : null
  return at && !Number.isNaN(at.getTime()) ? at.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) : undefined
})

const isDue = computed(() => counting.value && !Number.isNaN(Date.parse(props.model.deadlineAt!)) && secondsLeft(props.model.deadlineAt!, now.value) === 0)
watch(isDue, (due) => {
  if (due) emit('due')
}, { immediate: true })

const cancelling = ref(false)

async function onCancel(): Promise<void> {
  if (!props.cancel || cancelling.value) return
  cancelling.value = true
  try {
    await props.cancel()
  } catch (error) {
    const message = error instanceof Error && error.message ? error.message : t.value.chat.errorGeneric
    toast.error(formatAiMessage(t.value.waiting.cancelFailed, { message }))
  } finally {
    cancelling.value = false
  }
}

function openSubject(event: MouseEvent): void {
  const subject = props.model.subject
  if (!subject?.open) return
  if (subject.href && (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0)) return
  event.preventDefault()
  subject.open()
}
</script>

<template>
  <section
    class="t-waiting-card"
    :class="`is-${state.tone}`"
    role="group"
    :aria-label="model.event"
    :data-waiting="model.key"
    :data-waiting-status="model.status"
  >
    <Icon :icon="state.icon" class="t-waiting-card__icon" aria-hidden="true" />
    <div class="t-waiting-card__body">
      <p class="t-waiting-card__event">{{ model.event }}</p>
      <component
        :is="model.subject.href ? 'a' : model.subject.open ? 'button' : 'span'"
        v-if="model.subject?.label"
        :type="!model.subject.href && model.subject.open ? 'button' : undefined"
        :href="model.subject.href || undefined"
        class="t-waiting-card__subject"
        :class="{ 'is-link': !!(model.subject.href || model.subject.open) }"
        :title="model.subject.label"
        data-waiting-subject
        @click="openSubject"
      >{{ model.subject.label }}</component>
      <p v-if="state.text" class="t-waiting-card__state" role="status" data-waiting-state>{{ state.text }}</p>
      <p v-else-if="countdown" class="t-waiting-card__countdown" :title="deadlineTitle" aria-live="off" data-waiting-countdown>{{ countdown }}</p>
    </div>
    <TButton
      v-if="!over && cancel"
      class="t-waiting-card__cancel"
      size="sm"
      variant="secondary"
      :loading="cancelling"
      data-waiting-cancel
      @click="onCancel"
    >
      {{ t.waiting.cancel }}
    </TButton>
  </section>
</template>

<style scoped>
.t-waiting-card {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  gap: 8px 10px;
  width: 100%;
  min-width: 0;
  box-sizing: border-box;
  padding: 10px 12px;
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 1.5;
}
.t-waiting-card__icon {
  flex: none;
  margin-top: 2px;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-accent-text);
}
.t-waiting-card.is-done .t-waiting-card__icon { color: var(--tnzi-ai-success); }
.t-waiting-card.is-muted .t-waiting-card__icon { color: var(--tnzi-ai-text-tertiary); }
/* Takes what the button leaves; below about 10rem the button wraps under it. */
.t-waiting-card__body {
  display: flex;
  flex: 1 1 10rem;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.t-waiting-card__event {
  margin: 0;
  font-weight: 600;
  overflow-wrap: anywhere;
}
.t-waiting-card.is-muted .t-waiting-card__event { color: var(--tnzi-ai-text-secondary); }
.t-waiting-card__subject {
  max-width: 100%;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  text-align: left;
  text-decoration: none;
}
.t-waiting-card__subject.is-link { color: var(--tnzi-ai-accent-text); cursor: pointer; }
.t-waiting-card__subject.is-link:hover { text-decoration: underline; }
.t-waiting-card__subject:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; border-radius: var(--tnzi-ai-control-radius-tiny); }
.t-waiting-card__countdown,
.t-waiting-card__state {
  margin: 0;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
}
.t-waiting-card__countdown { font-variant-numeric: tabular-nums; }
.t-waiting-card__state { color: var(--tnzi-ai-text-secondary); }
.t-waiting-card__cancel {
  flex: none;
  max-width: 100%;
  margin-left: auto;
}
</style>
