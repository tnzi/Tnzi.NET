<script setup lang="ts">
/**
 * TQuestionCard - the agent's questions on one card (`QuestionCardModel`), one question in view at
 * a time: its short label, its options (one, or several when it says so) and room for the user's
 * own answer, then submit once every question has an answer, or decline. Built on `TApprovalCard`,
 * so it looks, counts down and leaves like the other cards; takes every word from its props.
 *
 * Answered from the keyboard (`question-keys.ts`): 1 to 9 pick, a single choice moves on to the
 * next question after `QUESTION_ADVANCE_MS`, ←/→ change question, ↑/↓ go round the options and the
 * "Other" box, Enter on the last question sends, Escape folds the card to one line. With `autofocus`
 * the card takes the focus when it appears (the card, not an answer), unless the user is in another
 * field outside the composer. Its picks and the question in view are kept per card key while the
 * page lives (`questionCardMemory`). With `attach`, the "Other" answer can carry files: `attach`
 * turns them into the paths the agent reads, which go into the answer.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import type { CliQuestion } from '@tnzi/core/services/ai'
import TApprovalCard from './TApprovalCard.vue'
import { useToast } from '../controls/toast'
import type { ApprovalCardModel } from '../../headless/approval-card'
import {
  ANSWER_MAX_LENGTH,
  EMPTY_PICK,
  isAnswered,
  pickOption,
  pickOwn,
  questionAnswers,
  type QuestionCardModel,
  type QuestionPick,
} from '../../headless/interaction-card'
import {
  QUESTION_ADVANCE_MS,
  QUESTION_ARM_MS,
  cycle,
  isEditableTarget,
  questionCardMemory,
  questionKeyAction,
} from '../../headless/question-keys'

export interface QuestionCardLabels {
  submit: string
  decline: string
  /** The choice of writing one's own answer ("Other"). */
  own: string
  ownPlaceholder: string
  /** Said by a question that takes several options. */
  multiple: string
  /** `{index}` of `{count}`. */
  step?: string
  previous?: string
  next?: string
  /** Read out with the card: how to answer from the keyboard. */
  keys?: string
  /** The folded card's line; `{title}` is the card's title. */
  waitingFor?: string
  attachFiles?: string
}

const props = defineProps<{
  card: QuestionCardModel
  labels: QuestionCardLabels
  busy?: boolean
  expiresText: (time: string) => string
  /** Take the focus when the card appears. */
  autofocus?: boolean
  /** Files for the "Other" answer, as the paths the agent reads them at; without it no files. */
  attach?: ((files: File[]) => Promise<string[]>) | null
}>()

const emit = defineEmits<{
  submit: [answers: Record<string, string[]>]
  decline: []
  expired: []
  /** Folded or opened again (Escape, or the folded line clicked). */
  fold: [folded: boolean]
}>()

const SUBMIT = 'submit'
const DECLINE = 'decline'

const fresh = () => ({ picks: props.card.questions.map(() => EMPTY_PICK) as readonly QuestionPick[], index: 0, folded: false })
const remembered = () => questionCardMemory.get(props.card.key) ?? fresh()

const picks = ref<readonly QuestionPick[]>(remembered().picks)
const index = ref(remembered().index)
const folded = ref(remembered().folded)

function remember(): void {
  questionCardMemory.set(props.card.key, { picks: picks.value, index: index.value, folded: folded.value })
}

watch(
  () => props.card.key,
  () => {
    const state = remembered()
    picks.value = state.picks
    index.value = state.index
    folded.value = state.folded
  },
)

const count = computed(() => props.card.questions.length)
const current = computed(() => Math.min(Math.max(index.value, 0), Math.max(count.value - 1, 0)))
const answers = computed(() => questionAnswers(props.card.questions, picks.value))

const shell = computed<ApprovalCardModel>(() => ({
  key: props.card.key,
  icon: props.card.icon,
  title: props.card.title,
  source: props.card.source,
  fields: [],
  choices: [
    { id: SUBMIT, label: props.labels.submit, tone: 'allow', primary: true, disabled: answers.value === null },
    { id: DECLINE, label: props.labels.decline, tone: 'deny' },
  ],
  expiresAt: props.card.expiresAt,
}))

const fill = (template: string, values: Record<string, string | number>) =>
  template.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? String(values[key]) : match))

function update(at: number, next: QuestionPick): void {
  picks.value = picks.value.map((pick, i) => (i === at ? next : pick))
  remember()
}

function goTo(at: number): void {
  index.value = Math.min(Math.max(at, 0), count.value - 1)
  remember()
}

function forget(): void {
  questionCardMemory.delete(props.card.key)
}

function submit(): void {
  if (!answers.value) {
    // Enter with a question left open goes to that question.
    const open = props.card.questions.findIndex((q, i) => !isAnswered(q, pickAt(i)))
    if (open >= 0) goTo(open)
    return
  }
  const given = answers.value
  forget()
  emit('submit', given)
}

function choose(id: string): void {
  if (id === DECLINE) {
    forget()
    emit('decline')
    return
  }
  submit()
}

const pickAt = (at: number): QuestionPick => picks.value[at] ?? EMPTY_PICK
const name = (at: number) => `${props.card.key}:q${at}`
const answered = (question: CliQuestion, at: number) => isAnswered(question, pickAt(at))

// ---------------------------------------------------------------- keyboard and focus

const cardRef = ref<{ $el: HTMLElement } | null>(null)
const root = computed<HTMLElement | null>(() => cardRef.value?.$el ?? null)
let armedAt = Date.now() + QUESTION_ARM_MS
let advance: ReturnType<typeof setTimeout> | null = null

function cancelAdvance(): void {
  if (advance !== null) clearTimeout(advance)
  advance = null
}

function choosePick(at: number, label: string): void {
  const question = props.card.questions[at]
  if (!question) return
  update(at, pickOption(question, pickAt(at), label))
  cancelAdvance()
  // A single choice moves on; several choices, and the last question, wait for the user.
  if (!question.multiSelect && at < count.value - 1) {
    advance = setTimeout(() => {
      advance = null
      if (current.value === at) goTo(at + 1)
    }, QUESTION_ADVANCE_MS)
  }
}

/** The places ↑/↓ go round in the question in view: its options, then the "Other" box (or its choice). */
function stops(): HTMLElement[] {
  const fieldset = root.value?.querySelector<HTMLElement>(`[data-question="${current.value}"]`)
  if (!fieldset) return []
  const options = Array.from(fieldset.querySelectorAll<HTMLElement>('input[data-option]'))
  const own = fieldset.querySelector<HTMLElement>('[data-own-answer]') ?? fieldset.querySelector<HTMLElement>('input[data-option-own]')
  return own ? [...options, own] : options
}

function moveFocus(delta: -1 | 1): void {
  const list = stops()
  if (!list.length) return
  const at = list.indexOf(document.activeElement as HTMLElement)
  const next = at === -1 ? (delta > 0 ? 0 : list.length - 1) : cycle(at, delta, list.length)
  list[next]?.focus()
}

function focusCard(): void {
  root.value?.focus({ preventScroll: true })
}

function setFolded(value: boolean): void {
  folded.value = value
  remember()
  emit('fold', value)
  if (!value) void nextTick(focusCard)
}

function onKeydown(event: KeyboardEvent): void {
  if (props.busy || folded.value) return
  const target = event.target as HTMLElement | null
  // Enter and Space on a button of the card (Skip, the steps) are that button's own.
  if (target?.tagName === 'BUTTON' && (event.key === 'Enter' || event.key === ' ')) return
  const ownBox = !!target?.matches?.('[data-own-answer]')
  const box = ownBox ? (target as HTMLTextAreaElement) : null
  const question = props.card.questions[current.value]
  const action = questionKeyAction(
    event,
    {
      ownBox,
      editable: !ownBox && isEditableTarget(target),
      atStart: !!box && box.selectionStart === 0 && box.selectionEnd === 0,
      atEnd: !!box && box.selectionStart === box.value.length && box.selectionEnd === box.value.length,
    },
    { options: question?.options.length ?? 0, last: current.value === count.value - 1, armed: Date.now() >= armedAt },
  )
  if (!action) return
  event.preventDefault()
  event.stopPropagation()
  switch (action.type) {
    case 'pick': {
      const option = question?.options[action.option]
      if (option) choosePick(current.value, option.label)
      return
    }
    case 'question':
      cancelAdvance()
      goTo(current.value + action.delta)
      if (ownBox) focusCard()
      return
    case 'focus':
      moveFocus(action.delta)
      return
    case 'submit':
      submit()
      return
    case 'fold':
      setFolded(true)
      return
  }
}

/** Whether taking the focus would pull it out of a field the user is in (outside the composer the card replaces). */
function userIsElsewhere(): boolean {
  const active = document.activeElement as HTMLElement | null
  if (!active || active === document.body) return false
  if (active.closest('.t-thread-composer, .t-thread-composer-wrap')) return false
  return isEditableTarget(active)
}

onMounted(() => {
  armedAt = Date.now() + QUESTION_ARM_MS
  if (props.autofocus && !folded.value && !userIsElsewhere()) void nextTick(focusCard)
})

onBeforeUnmount(cancelAdvance)

// ---------------------------------------------------------------- files with the own answer

const toast = useToast()
const fileInput = ref<HTMLInputElement | null>(null)
const attaching = ref(false)

async function onFiles(at: number, event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const files = Array.from(input.files ?? [])
  input.value = ''
  if (!files.length || !props.attach) return
  attaching.value = true
  try {
    const paths = await props.attach(files)
    const pick = pickAt(at)
    const text = [pick.text.trim(), ...paths].filter(Boolean).join('\n')
    const question = props.card.questions[at]
    const withOwn = question && !pick.own ? pickOwn(question, pick, true) : pick
    update(at, { ...withOwn, own: true, text })
  } catch (error) {
    // The answer stays as it was; the page says why the files did not go.
    toast.error(error instanceof Error && error.message ? error.message : String(error))
  } finally {
    attaching.value = false
  }
}
</script>

<template>
  <button
    v-if="folded"
    type="button"
    class="t-question-card__folded"
    :data-question-folded="card.key"
    @click="setFolded(false)"
  >
    <Icon :icon="card.icon ?? 'lucide:message-circle-question'" aria-hidden="true" />
    <span class="t-question-card__folded-text">{{ fill(labels.waitingFor ?? '{title}', { title: card.title }) }}</span>
    <Icon icon="lucide:chevron-up" aria-hidden="true" />
  </button>
  <!-- The card itself takes the focus and the keys: it stays a direct child of the band. -->
  <TApprovalCard
    v-else
    ref="cardRef"
    class="t-question-card__root"
    tabindex="-1"
    :aria-describedby="labels.keys ? `${card.key}:keys` : undefined"
    :data-question-card="card.key"
    :card="shell"
    :busy="busy"
    :expires-text="expiresText"
    @keydown="onKeydown"
    @choose="choose"
    @expired="emit('expired')"
  >
      <div class="t-question-card t-ai-scroll" data-questions>
        <span v-if="labels.keys" :id="`${card.key}:keys`" class="t-question-card__sr-only">{{ labels.keys }}</span>
        <div v-if="count > 1" class="t-question-card__steps" data-question-steps>
          <button
            type="button"
            class="t-question-card__step-btn"
            :disabled="current === 0"
            :aria-label="labels.previous"
            data-question-previous
            @click="goTo(current - 1)"
          >
            <Icon icon="lucide:chevron-left" aria-hidden="true" />
          </button>
          <span class="t-question-card__step" aria-live="polite">{{ fill(labels.step ?? '{index}/{count}', { index: current + 1, count }) }}</span>
          <button
            type="button"
            class="t-question-card__step-btn"
            :disabled="current === count - 1"
            :aria-label="labels.next"
            data-question-next
            @click="goTo(current + 1)"
          >
            <Icon icon="lucide:chevron-right" aria-hidden="true" />
          </button>
        </div>
        <fieldset
          v-for="(question, at) in card.questions"
          v-show="at === current"
          :key="at"
          class="t-question-card__question"
          :disabled="busy"
          :data-question="at"
          :data-answered="answered(question, at) ? '' : undefined"
        >
          <legend class="t-question-card__legend">
            <span v-if="question.header" class="t-question-card__header">{{ question.header }}</span>
            <span class="t-question-card__text">{{ question.question }}</span>
            <span v-if="question.multiSelect" class="t-question-card__multiple">{{ labels.multiple }}</span>
          </legend>
          <label v-for="(option, n) in question.options" :key="option.label" class="t-question-card__option">
            <input
              :type="question.multiSelect ? 'checkbox' : 'radio'"
              :name="name(at)"
              :checked="pickAt(at).selected.includes(option.label)"
              :data-option="option.label"
              @change="choosePick(at, option.label)"
            />
            <span v-if="n < 9" class="t-question-card__key" aria-hidden="true">{{ n + 1 }}</span>
            <span class="t-question-card__option-body">
              <span class="t-question-card__label">{{ option.label }}</span>
              <span v-if="option.description" class="t-question-card__description">{{ option.description }}</span>
            </span>
          </label>
          <label class="t-question-card__option">
            <input
              :type="question.multiSelect ? 'checkbox' : 'radio'"
              :name="name(at)"
              :checked="pickAt(at).own"
              data-option-own
              @change="update(at, pickOwn(question, pickAt(at), question.multiSelect ? !pickAt(at).own : true))"
            />
            <span class="t-question-card__option-body">
              <span class="t-question-card__label">{{ labels.own }}</span>
            </span>
          </label>
          <div v-if="pickAt(at).own" class="t-question-card__own-row">
            <textarea
              class="t-input t-question-card__own"
              rows="2"
              :maxlength="ANSWER_MAX_LENGTH"
              :placeholder="labels.ownPlaceholder"
              :value="pickAt(at).text"
              :aria-label="labels.own"
              data-own-answer
              @input="update(at, { ...pickAt(at), text: ($event.target as HTMLTextAreaElement).value })"
            />
            <template v-if="attach">
              <button
                type="button"
                class="t-question-card__attach"
                :disabled="attaching || busy"
                :aria-label="labels.attachFiles"
                :title="labels.attachFiles"
                data-own-attach
                @click="fileInput?.click()"
              >
                <Icon icon="lucide:paperclip" aria-hidden="true" />
              </button>
              <input ref="fileInput" type="file" multiple hidden @change="onFiles(at, $event)" />
            </template>
          </div>
        </fieldset>
      </div>
  </TApprovalCard>
</template>

<style scoped>
.t-question-card__root {
  outline: none;
}
.t-question-card__root:focus-visible {
  box-shadow: 0 0 0 2px var(--tnzi-ai-accent-soft);
}
.t-question-card__sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
  white-space: nowrap;
}
.t-question-card__folded {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  min-width: 0;
  padding: 8px 12px;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.t-question-card__folded-text {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-question-card__steps {
  display: flex;
  align-items: center;
  gap: 4px;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
}
.t-question-card__step-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 24px;
  height: 24px;
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: inherit;
  cursor: pointer;
}
.t-question-card__step-btn:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-question-card__key {
  flex-shrink: 0;
  min-width: 16px;
  margin-top: 1px;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
  text-align: center;
}
.t-question-card__own-row {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  min-width: 0;
}
.t-question-card__own-row .t-question-card__own {
  flex: 1;
  min-width: 0;
}
.t-question-card__attach {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 32px;
  height: 32px;
  flex-shrink: 0;
  padding: 0;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
}
.t-question-card {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 12px;
  margin-top: 10px;
  /* Gives way, down to about three lines, when the card would outgrow its ceiling (TApprovalCard). */
  flex-shrink: 1;
  min-height: 72px;
  overflow-y: auto;
  overscroll-behavior: contain;
}
/* More below: the last lines fade out, so cut-off questions read as "scroll for more". */
.t-question-card[data-more-below] {
  mask-image: linear-gradient(to bottom, #000 calc(100% - 32px), transparent);
}
.t-question-card__question {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  margin: 0;
  padding: 0;
  border: none;
}
.t-question-card__legend {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 4px 8px;
  margin-bottom: 4px;
  padding: 0;
}
.t-question-card__header {
  padding: 0 6px;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: var(--tnzi-ai-accent-soft);
  color: var(--tnzi-ai-accent-text);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-weight: 500;
  line-height: 20px;
}
.t-question-card__text {
  font-weight: 500;
  overflow-wrap: anywhere;
}
.t-question-card__multiple {
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
}
.t-question-card__option {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  padding: 6px 8px;
  border-radius: var(--tnzi-ai-radius-control);
  cursor: pointer;
}
.t-question-card__option:hover {
  background: var(--tnzi-ai-hover);
}
.t-question-card__option input {
  flex-shrink: 0;
  margin: 3px 0 0;
  accent-color: var(--tnzi-ai-accent);
}
.t-question-card__option-body {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.t-question-card__label {
  overflow-wrap: anywhere;
}
.t-question-card__description {
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-tertiary);
  overflow-wrap: anywhere;
}
.t-question-card__own {
  margin: 2px 0 0;
}
fieldset:disabled .t-question-card__option {
  cursor: default;
  opacity: var(--tnzi-ai-disabled-opacity);
}
@media (max-width: 480px) {
  .t-question-card__option {
    padding: 8px;
  }
}
</style>
