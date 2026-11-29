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
  }>(),
  { title: undefined, stopTask: null, finishedOpen: false },
)

const emit = defineEmits<{
  /** A row was clicked (after the task's view was opened). */
  select: [entry: TaskEntry]
}>()

const t = useAiI18n()
const view = useSubAgentView()

const entries = computed(() => collectTasks(props.messages))
const running = computed(() => entries.value.filter((e) => e.status === 'running'))
const finished = computed(() => entries.value.filter((e) => e.status !== 'running'))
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
    <p v-if="!entries.length" class="t-background-tasks__empty">{{ t.tasks.listEmpty }}</p>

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
  font-size: var(--tnzi-ai-font-size-md);
  line-height: 20px;
}
.t-background-tasks__title {
  margin: 0;
  padding: 0 8px 4px;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-sm);
  font-weight: 600;
  line-height: 20px;
}
.t-background-tasks__empty {
  margin: 0;
  padding: 0 8px;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-background-tasks__rows {
  display: flex;
  flex-direction: column;
  gap: 2px;
  margin: 0;
  padding: 0;
  list-style: none;
}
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
  font-size: var(--tnzi-ai-font-size-sm);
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
