<script setup lang="ts">
/**
 * @experimental
 * TBackgroundTasks - the conversation's sub-agents and background commands, as a list for a side panel.
 *
 * Each task is a row of two lines (`TTaskRow`): its name and how long it has run, then in quiet text its kind and what
 * it does now, or how it ended. A running task has a stop square when the conversation can stop a single task. The
 * finished ones fold into one row ("15 finished") that opens to list them. Clicking a row opens the task's own view
 * (`TTaskPanel`, through the provided `SubAgentView`), a background command as well as a sub-agent; every click also
 * emits `select`.
 *
 * Outside tasks the product passes in (`externalTasks`: messages delegated to another conversation) are listed first,
 * as `TTaskIndicator` lists them (`TExternalTaskRow`, those that need the user at the top and gone 4 hours after their
 * last change, `open-external` / `stop-external` / `dismiss-external` / `dismiss-all-external` to the product).
 *
 * It reads the messages the conversation shows (`useChatThreads().messages`), so it follows the stream. How to stop
 * a task comes from the view (`TChatApp` wires `useChatThreads().stopTask`), or from `stopTask`.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ChatMessage } from '../../headless/useChat'
import { collectTasks, type TaskEntry } from '../../headless/cli-tasks'
import { useNow } from '../../headless/useNow'
import TTaskRow from './TTaskRow.vue'
import TExternalTaskRow from './TExternalTaskRow.vue'
import {
  EXTERNAL_ATTENTION_TTL_MS,
  isExternalDismissible,
  useVisibleExternalTasks,
  type ExternalTask,
} from '../../headless/external-tasks'
import { useSubAgentView, useTaskStopping, type StopTaskHandler } from './sub-agent-view'

const props = withDefaults(
  defineProps<{
    /** The conversation's messages. */
    messages: readonly ChatMessage[]
    /** Heading; defaults to the dictionary's. An empty string for none. */
    title?: string
    /** How to stop a task, instead of the view's. */
    stopTask?: StopTaskHandler | null
    /** Show the finished ones opened at first. */
    finishedOpen?: boolean
    /** Outside tasks the product reports (delegated messages). */
    externalTasks?: readonly ExternalTask[] | null
    /** How long an outside task that needs the user stays after its last change, in ms. Default 4 hours. */
    attentionTtlMs?: number
  }>(),
  { title: undefined, stopTask: null, finishedOpen: false, externalTasks: null, attentionTtlMs: EXTERNAL_ATTENTION_TTL_MS },
)

const emit = defineEmits<{
  /** A row was clicked (after the task's view was opened). */
  select: [entry: TaskEntry]
  /** An outside task's row was clicked: open the other side. */
  'open-external': [task: ExternalTask]
  /** Stop was clicked on a stoppable outside task. */
  'stop-external': [task: ExternalTask]
  /** Clear was clicked on an outside task. */
  'dismiss-external': [task: ExternalTask]
  /** Clear all: every shown outside task that may be cleared. */
  'dismiss-all-external': [tasks: ExternalTask[]]
}>()

const t = useAiI18n()
const view = useSubAgentView()

const entries = computed(() => collectTasks(props.messages))
const running = computed(() => entries.value.filter((e) => e.status === 'running'))
const finished = computed(() => entries.value.filter((e) => e.status !== 'running'))
const external = useVisibleExternalTasks(() => props.externalTasks, () => props.attentionTtlMs)
const dismissible = computed(() => external.value.filter(isExternalDismissible))
const heading = computed(() => props.title ?? t.value.tasks.listTitle)

/* A nested sub-agent is set in under the one that dispatched it only when that one is in the same group. */
const depthIn = (entry: TaskEntry, group: readonly TaskEntry[]): number =>
  entry.depth > 0 && group.some((other) => other.id === entry.toolCall.parentId) ? entry.depth : 0
const showFinished = ref(props.finishedOpen)

const now = useNow(() => running.value.length > 0)
const stopping = useTaskStopping(view, () => props.stopTask, () => finished.value)

function select(entry: TaskEntry): void {
  view?.open(entry.id)
  emit('select', entry)
}
</script>

<template>
  <section class="t-background-tasks" :aria-label="heading || t.tasks.listTitle">
    <h3 v-if="heading" class="t-background-tasks__title">{{ heading }}</h3>
    <p v-if="!entries.length && !external.length" class="t-background-tasks__empty">{{ t.tasks.listEmpty }}</p>

    <template v-if="external.length">
      <div class="t-background-tasks__group">
        <span>{{ t.tasks.externalTitle }}</span>
        <button
          v-if="dismissible.length"
          type="button"
          class="t-background-tasks__clear"
          data-external-dismiss-all
          @click="emit('dismiss-all-external', dismissible)"
        >
          {{ t.tasks.dismissAll }}
        </button>
      </div>
      <ul class="t-background-tasks__rows">
        <li v-for="task in external" :key="task.id">
          <TExternalTaskRow
            :task="task"
            @open="emit('open-external', $event)"
            @stop="emit('stop-external', $event)"
            @dismiss="emit('dismiss-external', $event)"
          />
        </li>
      </ul>
    </template>

    <ul v-if="running.length" class="t-background-tasks__rows">
      <li v-for="entry in running" :key="entry.id">
        <TTaskRow
          :entry="entry"
          :now="now"
          :current="view?.current.value === entry.id"
          :depth="depthIn(entry, running)"
          :stoppable="stopping.canStop(entry)"
          :stopping="stopping.isStopping(entry)"
          @select="select"
          @stop="stopping.stop"
        />
      </li>
    </ul>

    <template v-if="finished.length">
      <button
        type="button"
        class="t-background-tasks__toggle"
        :aria-expanded="showFinished"
        @click="showFinished = !showFinished"
      >
        <Icon icon="lucide:chevron-right" class="t-background-tasks__chevron" aria-hidden="true" />
        <span>{{ formatAiMessage(t.tasks.finished, { count: finished.length }) }}</span>
      </button>
      <ul v-show="showFinished" class="t-background-tasks__rows">
        <li v-for="entry in finished" :key="entry.id">
          <TTaskRow
            :entry="entry"
            :now="now"
            :current="view?.current.value === entry.id"
            :depth="depthIn(entry, finished)"
            @select="select"
          />
        </li>
      </ul>
    </template>
  </section>
</template>

<style scoped>
.t-background-tasks {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-background-tasks__title {
  margin: 0;
  padding: 0 8px 4px;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-label);
  font-weight: 600;
  line-height: 20px;
}
.t-background-tasks__empty {
  margin: 0;
  padding: 0 8px;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-label);
}
.t-background-tasks__rows {
  display: flex;
  flex-direction: column;
  gap: 2px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.t-background-tasks__group {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  min-height: 24px;
  padding: 0 8px;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
}
.t-background-tasks__clear {
  margin: 0;
  padding: 0 4px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-accent-text);
  font: inherit;
  cursor: pointer;
}
.t-background-tasks__clear:hover { background: var(--tnzi-ai-hover); }
.t-background-tasks__clear:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
.t-background-tasks__toggle {
  display: flex;
  align-items: center;
  gap: 6px;
  min-height: 32px;
  margin: 0;
  padding: 4px 8px;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  text-align: left;
  cursor: pointer;
}
.t-background-tasks__toggle:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-background-tasks__toggle:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
.t-background-tasks__chevron {
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  transition: transform var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-background-tasks__toggle[aria-expanded='true'] .t-background-tasks__chevron { transform: rotate(90deg); }
</style>
