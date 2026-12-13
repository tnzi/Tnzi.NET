<script setup lang="ts">
/**
 * @experimental
 * TTaskPanel - one task of the conversation in its own view, beside the main one: a sub-agent the agent dispatched or a
 * command it runs in the background. Both read the same way, most important first:
 *
 * 1. The header: Back (to the task this one was opened from), the task's name, its state and Stop.
 * 2. What it is doing now (while it runs), with one quiet line under it: its kind, a sub-agent's type and model, how
 *    many tool calls it made and how long it has run.
 * 3. What it produced: a sub-agent's report (markdown), or a command's command line, exit code and the CLI's note on
 *    how it ended.
 * 4. Its steps (a sub-agent): one line per tool call, the text it wrote between them as short paragraphs, a sub-agent
 *    it dispatched in turn as a row that opens that one's view. Folded to the latest ones when there are many.
 * 5. The instructions it was given, folded to a few lines.
 *
 * Which task: the one the provided `SubAgentView` has open, looked up in `messages`; or the one given as `toolCall`
 * (with its message's `toolCalls`). Where to put it is the product's choice (`TChatApp`'s side panel via
 * `subAgentAside`, a drawer, a page); `embedded` drops the header and the meta line for a view inside a run.
 *
 * A running task has a Stop button when the conversation can stop a single task (`useChatThreads().stopTask`, through
 * the view). A sub-agent another sub-agent dispatched shows no steps: the CLI does not stream them. The CLI does not
 * stream a background command's output either: the panel shows how it ended once it has.
 *
 * Shown from the view (no `toolCall`, not `embedded`), Escape steps out one level, as Back does: to the sub-agent this
 * one was opened from, else the view closes. Not while focus is in a field, a menu or a dialog (they own Escape), nor
 * while an input method composes; the Escape it takes reaches no other handler. Where the view says so (`backLayer`),
 * a phone's back does the same. Leaving a level puts focus back on what opened it, without scrolling.
 */
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ChatMessage, ToolCallInfo } from '../../headless/useChat'
import {
  findToolCall,
  formatTaskDuration,
  taskActivity,
  taskCommand,
  taskElapsedMs,
  taskExitCode,
  taskKind,
  taskStatus,
  taskTimeline,
  taskTitle,
  taskToolCount,
} from '../../headless/cli-tasks'
import { useNow } from '../../headless/useNow'
import TMessageResponse from '../chat/TMessageResponse.vue'
import TShimmer from '../streaming/TShimmer.vue'
import TStreamLoader from '../streaming/TStreamLoader.vue'
import TSubAgentStep from './TSubAgentStep.vue'
import TToolCall from './TToolCall.vue'
import { useBackLayer } from '../../headless/back-layers'
import { isTaskViewEscape, leaveTaskView, provideMessageToolCalls, useSubAgentView } from './sub-agent-view'

const props = withDefaults(
  defineProps<{
    /** The conversation's messages, where the open task is looked up. */
    messages?: readonly ChatMessage[]
    /** The task to show (the call that started it), instead of the one the view has open. */
    toolCall?: ToolCallInfo | null
    /** The tool calls of `toolCall`'s message (a sub-agent's own calls are among them). */
    toolCalls?: readonly ToolCallInfo[]
    /** Inside a run: no header and no meta line (the row above says what it is). */
    embedded?: boolean
  }>(),
  { messages: () => [], toolCall: null, toolCalls: undefined, embedded: false },
)

const emit = defineEmits<{
  /** The close button was used (the view is closed too). */
  close: []
}>()

const t = useAiI18n()
const view = useSubAgentView()

const found = computed(() => {
  if (props.toolCall) return { toolCall: props.toolCall, calls: props.toolCalls ?? [] }
  const id = view?.current.value
  const hit = id ? findToolCall(props.messages, id) : null
  return hit ? { toolCall: hit.toolCall, calls: hit.message.toolCalls ?? [] } : null
})
const call = computed(() => found.value?.toolCall ?? null)
const calls = computed<readonly ToolCallInfo[]>(() => found.value?.calls ?? [])
provideMessageToolCalls(calls)

const detail = computed(() => call.value?.task ?? null)
const kind = computed(() => (call.value ? taskKind(call.value) : 'agent'))
const isAgent = computed(() => kind.value === 'agent')
const status = computed(() => taskStatus(detail.value))
const running = computed(() => !!call.value && status.value === 'running')
const kindLabel = computed(() => (isAgent.value ? t.value.tasks.agent : t.value.tasks.command))
const title = computed(() => (call.value ? taskTitle(call.value) : '') || kindLabel.value)

const now = useNow(() => running.value)
const duration = computed(() => formatTaskDuration(taskElapsedMs(detail.value, now.value)))
const toolCount = computed(() => (call.value && isAgent.value ? taskToolCount(call.value, calls.value) : 0))

/* One quiet line of facts instead of a row of chips: the kind, the type and model, the work done, the time. */
const meta = computed(() => {
  const type = detail.value?.agentType?.trim()
  const parts = [
    kindLabel.value,
    isAgent.value && type && type !== title.value ? type : '',
    isAgent.value ? detail.value?.model?.trim() ?? '' : '',
    isAgent.value && toolCount.value > 0
      ? toolCount.value === 1 ? t.value.tasks.oneTool : formatAiMessage(t.value.tasks.tools, { count: toolCount.value })
      : '',
    duration.value,
  ]
  return parts.filter(Boolean).join(' · ')
})

const nowText = computed(() => {
  if (!call.value) return ''
  if (isAgent.value) return taskActivity(call.value) || t.value.tasks.working
  return t.value.tasks.runningInBackground
})

/* What it produced. */
const result = computed(() => detail.value?.result?.trim() ?? '')
const command = computed(() => (call.value ? taskCommand(call.value) : ''))
const exitCode = computed(() => taskExitCode(detail.value))

/* Its steps, one line per call, the latest ones when there are many. */
const STEPS_SHOWN = 8
const timeline = computed(() => (call.value && isAgent.value ? taskTimeline(call.value, calls.value) : []))
const nested = computed(() => !!call.value?.parentId)
const stepsOpen = ref(true)
const allSteps = ref(false)
const hiddenSteps = computed(() => (allSteps.value ? 0 : Math.max(0, timeline.value.length - STEPS_SHOWN)))
const shownSteps = computed(() => timeline.value.slice(hiddenSteps.value))
const toolSteps = computed(() => timeline.value.filter((step) => step.kind !== 'text').length)

/* The instructions are folded to a few lines when they are long. */
const PROMPT_FOLD_CHARS = 200
const prompt = computed(() => detail.value?.prompt?.trim() ?? '')
const promptLong = computed(() => prompt.value.length > PROMPT_FOLD_CHARS || prompt.value.split('\n').length > 3)
const promptOpen = ref(false)
watch(() => call.value?.id, () => {
  promptOpen.value = false
  allSteps.value = false
})

const taskId = computed(() => detail.value?.taskId ?? null)
const canStop = computed(() => running.value && !!taskId.value && !!view?.stopTask.value)
const stopping = computed(() => !!taskId.value && !!view?.stopping.value.has(taskId.value))
watch(running, (isRunning) => {
  if (!isRunning && taskId.value) view?.settled(taskId.value)
})

function stop(): void {
  if (taskId.value) void view?.stop(taskId.value)
}

const root = ref<HTMLElement | null>(null)

/* The view's levels are this panel's to step through only when it shows what the view has open. */
const stepsThroughView = computed(() => !props.embedded && !props.toolCall && !!view?.current.value && !!call.value)

function leave(how: 'back' | 'close'): void {
  if (!view) return
  /* Looked up before leaving: the panel may be gone once the side panel has turned back. */
  const near = root.value?.closest('aside') ?? root.value?.parentElement ?? null
  void leaveTaskView(view, how, { near, fallback: () => (root.value?.isConnected ? root.value : null) })
}

function back(): void {
  leave('back')
}

function close(): void {
  leave('close')
  emit('close')
}

/* Escape anywhere outside what owns it (fields, menus, dialogs). Handled on the panel too, so a side panel around it
   (which closes on Escape when it covers the screen) does not see the same press. */
function onEscape(event: KeyboardEvent): void {
  if (!stepsThroughView.value || !isTaskViewEscape(event)) return
  event.preventDefault()
  event.stopImmediatePropagation()
  back()
}
function listenEscape(on: boolean): void {
  if (typeof document === 'undefined') return
  if (on) document.addEventListener('keydown', onEscape)
  else document.removeEventListener('keydown', onEscape)
}
watch(stepsThroughView, listenEscape, { immediate: true })
onBeforeUnmount(() => listenEscape(false))

/* A phone's back steps out one level as Escape does; the entry stays while a level is still open. */
useBackLayer(
  () => stepsThroughView.value,
  () => {
    back()
    return view?.current.value ? false : undefined
  },
  { enabled: () => !!view?.backLayer.value },
)

const statusIcon: Record<string, string> = {
  completed: 'lucide:check',
  failed: 'lucide:x',
  stopped: 'lucide:square',
}
</script>

<template>
  <section
    v-if="call"
    ref="root"
    class="t-task-panel"
    :class="[`is-${status}`, `is-${kind}`, { 'is-embedded': embedded }]"
    :aria-label="embedded ? undefined : title"
    data-task-panel
    :tabindex="stepsThroughView ? -1 : undefined"
    @keydown="onEscape"
  >
    <header v-if="!embedded" class="t-task-panel__header">
      <button
        v-if="view && view.trail.value.length"
        type="button"
        class="t-task-panel__icon-btn"
        :aria-label="t.tasks.back"
        @click="back"
      >
        <Icon icon="lucide:arrow-left" aria-hidden="true" />
      </button>
      <h2 class="t-task-panel__title" :title="title">{{ title }}</h2>
      <button type="button" class="t-task-panel__icon-btn" :aria-label="t.tasks.close" @click="close">
        <Icon icon="lucide:x" aria-hidden="true" />
      </button>
    </header>

    <!-- Its state, the facts in one quiet line, and Stop -->
    <div v-if="!embedded" class="t-task-panel__status">
      <span class="t-task-panel__pill" role="status">
        <TStreamLoader v-if="running" :size="12" />
        <Icon v-else :icon="statusIcon[status] ?? ''" aria-hidden="true" />
        <span>{{ t.tasks[status] }}</span>
      </span>
      <span v-if="meta" class="t-task-panel__meta">{{ meta }}</span>
      <button
        v-if="canStop"
        type="button"
        class="t-task-panel__stop"
        :disabled="stopping"
        :aria-label="formatAiMessage(t.tasks.stopNamed, { title })"
        :title="stopping ? t.tasks.stopping : t.tasks.stop"
        @click="stop"
      >
        <TStreamLoader v-if="stopping" :size="12" />
        <Icon v-else icon="lucide:circle-stop" aria-hidden="true" />
        <span>{{ stopping ? t.tasks.stopping : t.tasks.stop }}</span>
      </button>
    </div>

    <!-- What it is doing now: the one line to read first while it runs -->
    <div v-if="running" class="t-task-panel__now">
      <span class="t-task-panel__now-mark" aria-hidden="true">
        <Icon :icon="isAgent ? 'lucide:bot' : 'lucide:terminal'" />
      </span>
      <TShimmer :key="nowText" class="t-task-panel__now-text">{{ nowText }}</TShimmer>
    </div>

    <!-- What it produced -->
    <section v-if="isAgent && (result || running)" class="t-task-panel__section">
      <h3 class="t-task-panel__heading">{{ t.tasks.result }}</h3>
      <TMessageResponse v-if="result" class="t-task-panel__report" :content="result" />
      <p v-else class="t-task-panel__note">{{ t.tasks.reportPending }}</p>
    </section>
    <section v-else-if="!isAgent" class="t-task-panel__section">
      <h3 class="t-task-panel__heading">{{ t.tasks.commandLine }}</h3>
      <pre v-if="command" class="t-task-panel__command t-ai-scroll">{{ command }}</pre>
      <template v-if="!running">
        <h3 class="t-task-panel__heading">{{ t.tasks.output }}</h3>
        <p class="t-task-panel__outcome">
          <span
            v-if="exitCode !== null"
            class="t-task-panel__exit"
            :class="exitCode === 0 ? 'is-ok' : 'is-bad'"
          >{{ formatAiMessage(t.tasks.exitCode, { code: exitCode }) }}</span>
          <span v-if="result" class="t-task-panel__outcome-text">{{ result }}</span>
          <span v-else-if="exitCode === null" class="t-task-panel__outcome-text">{{ t.tasks[status] }}</span>
        </p>
      </template>
    </section>

    <!-- How it got there -->
    <section v-if="isAgent && (timeline.length || nested || running)" class="t-task-panel__section">
      <button
        type="button"
        class="t-task-panel__toggle"
        :aria-expanded="stepsOpen"
        @click="stepsOpen = !stepsOpen"
      >
        <Icon icon="lucide:chevron-right" class="t-task-panel__chevron" aria-hidden="true" />
        <span class="t-task-panel__heading">{{ t.tasks.steps }}</span>
        <span v-if="toolSteps" class="t-task-panel__count">{{ toolSteps }}</span>
      </button>
      <div v-show="stepsOpen" class="t-task-panel__steps">
        <p v-if="nested && !timeline.length" class="t-task-panel__note">{{ t.tasks.nestedSteps }}</p>
        <p v-else-if="!timeline.length" class="t-task-panel__note">{{ t.tasks.noSteps }}</p>
        <button v-if="hiddenSteps" type="button" class="t-task-panel__more" @click="allSteps = true">
          {{ formatAiMessage(t.tasks.earlierSteps, { count: hiddenSteps }) }}
        </button>
        <template v-for="(step, i) in shownSteps" :key="step.kind === 'text' ? `text:${i}` : step.toolCall.id ?? i">
          <p v-if="step.kind === 'text'" class="t-task-panel__text-step">{{ step.text }}</p>
          <div v-else-if="step.kind === 'sub-agent'" class="t-task-panel__nested">
            <TSubAgentStep :tool-call="step.toolCall" :tool-calls="calls" :from="call.id" />
          </div>
          <TToolCall v-else :tool-call="step.toolCall" :streaming="running" />
        </template>
      </div>
    </section>

    <!-- What it was asked -->
    <section v-if="prompt" class="t-task-panel__section">
      <h3 class="t-task-panel__heading">{{ t.tasks.prompt }}</h3>
      <div class="t-task-panel__prompt">
        <p class="t-task-panel__prompt-text" :class="{ 'is-folded': promptLong && !promptOpen }">{{ prompt }}</p>
      </div>
      <button
        v-if="promptLong"
        type="button"
        class="t-task-panel__more"
        :aria-expanded="promptOpen"
        @click="promptOpen = !promptOpen"
      >
        {{ promptOpen ? t.tasks.showLess : t.tasks.showMore }}
      </button>
    </section>
  </section>
</template>

<style scoped>
.t-task-panel {
  display: flex;
  flex-direction: column;
  gap: 16px;
  min-width: 0;
  padding: 12px 16px 24px;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
/* Focus lands on the panel itself only when what opened a level is gone: no ring for that. */
.t-task-panel:focus { outline: none; }
.t-task-panel.is-embedded {
  gap: 12px;
  padding: 4px 0 0;
}
.t-task-panel__header {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.t-task-panel__title {
  flex: 1 1 auto;
  min-width: 0;
  margin: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: var(--tnzi-ai-chat-font-size-body);
  font-weight: 600;
  line-height: 22px;
}
.t-task-panel__icon-btn {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-height-sm);
  height: var(--tnzi-ai-height-sm);
  margin: 0;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-control-icon-size-sm);
  cursor: pointer;
}
.t-task-panel__icon-btn:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-task-panel__icon-btn:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }

/* The state, as a capsule: the one coloured thing in the header. */
.t-task-panel__pill {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 22px;
  padding: 0 8px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-tool-call-bg);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-weight: 500;
  white-space: nowrap;
}
.t-task-panel.is-running .t-task-panel__pill { color: var(--tnzi-ai-accent-text); }
.t-task-panel.is-completed .t-task-panel__pill { color: var(--tnzi-ai-success); }
.t-task-panel.is-failed .t-task-panel__pill { color: var(--tnzi-ai-danger); }
.t-task-panel.is-stopped .t-task-panel__pill { color: var(--tnzi-ai-text-tertiary); }
.t-task-panel__stop {
  flex-shrink: 0;
  margin-left: auto;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 26px;
  margin-top: 0;
  margin-bottom: 0;
  padding: 0 8px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  white-space: nowrap;
  cursor: pointer;
}
.t-task-panel__stop:hover:not(:disabled) { background: var(--tnzi-ai-fill-secondary-hover); color: var(--tnzi-ai-danger); }
.t-task-panel__stop:disabled { color: var(--tnzi-ai-text-tertiary); cursor: default; }
.t-task-panel__stop:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }

/* Now: what it does, the line to read first. */
.t-task-panel__now {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  padding: 10px 12px;
  border-radius: var(--tnzi-ai-control-radius-lg);
  background: var(--tnzi-ai-tool-call-bg);
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  font-weight: 500;
}
.t-task-panel__now-mark {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  height: 20px;
  color: var(--tnzi-ai-accent-text);
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
.t-task-panel__now-text {
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-task-panel__status {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 8px;
  min-width: 0;
  margin-top: -6px;
}
/* The facts take a line of their own under the state and Stop, so a narrow panel does not squeeze them in between. */
.t-task-panel__meta {
  order: 3;
  flex: 1 1 100%;
  min-width: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
  font-variant-numeric: tabular-nums;
  overflow-wrap: anywhere;
}

.t-task-panel__section {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 6px;
  min-width: 0;
}
.t-task-panel__heading {
  margin: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-weight: 600;
  line-height: 18px;
}
.t-task-panel__report {
  align-self: stretch;
  min-width: 0;
}
.t-task-panel__note {
  margin: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-label);
}
.t-task-panel__command {
  position: relative;
  align-self: stretch;
  margin: 0;
  padding: 8px 10px;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-code-bg);
  color: var(--tnzi-ai-text);
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-code);
  line-height: 18px;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
  max-height: 160px;
  overflow: auto;
}
.t-task-panel__outcome {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 4px 8px;
  margin: 0;
  color: var(--tnzi-ai-text-secondary);
  overflow-wrap: anywhere;
}
.t-task-panel__exit {
  flex-shrink: 0;
  padding: 0 6px;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
  background: var(--tnzi-ai-tool-call-bg);
}
.t-task-panel__exit.is-ok { color: var(--tnzi-ai-success); }
.t-task-panel__exit.is-bad { color: var(--tnzi-ai-danger); }

.t-task-panel__toggle {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  margin: 0;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--tnzi-ai-text-tertiary);
  font: inherit;
  cursor: pointer;
}
.t-task-panel__toggle:hover .t-task-panel__heading { color: var(--tnzi-ai-text-secondary); }
.t-task-panel__toggle:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; border-radius: var(--tnzi-ai-radius-inner); }
.t-task-panel__chevron {
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  transition: transform var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-task-panel__toggle[aria-expanded='true'] .t-task-panel__chevron { transform: rotate(90deg); }
.t-task-panel__count {
  padding: 0 6px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-tool-call-bg);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-badge);
  line-height: 16px;
  font-variant-numeric: tabular-nums;
}
.t-task-panel__steps {
  display: flex;
  flex-direction: column;
  gap: 2px;
  align-self: stretch;
  min-width: 0;
}
.t-task-panel__text-step {
  margin: 4px 0;
  padding-left: 10px;
  border-left: 2px solid var(--tnzi-ai-border);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 19px;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
  display: -webkit-box;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 4;
  line-clamp: 4;
  overflow: hidden;
}
.t-task-panel__nested {
  margin: 4px 0;
  border: none;
  background: var(--tnzi-ai-fill-card);
  border-radius: var(--tnzi-ai-control-radius-lg);
  overflow: hidden;
}
.t-task-panel__prompt {
  align-self: stretch;
  padding: 8px 10px;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-tool-call-bg);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 19px;
}
/* The fold is on the text itself, inside the padding: a clamped box with padding shows part of the next line. */
.t-task-panel__prompt-text {
  margin: 0;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
.t-task-panel__prompt-text.is-folded {
  display: -webkit-box;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 3;
  line-clamp: 3;
  overflow: hidden;
}
.t-task-panel__more {
  margin: 0;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--tnzi-ai-accent-text);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  text-align: left;
  cursor: pointer;
}
.t-task-panel__more:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
</style>
