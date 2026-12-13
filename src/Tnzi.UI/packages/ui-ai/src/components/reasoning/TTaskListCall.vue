<script setup lang="ts">
/**
 * @experimental
 * TTaskListCall - a call that writes the agent's task list (Claude Code's `TodoWrite`, an ACP plan, Codex's
 * `update_plan`), kept in view where the agent wrote it. The conversation's first list shows whole; after that a
 * list shows only what changed since the one before it (added, started, completed, removed), with a toggle for the
 * whole list.
 *
 * "The one before it" is found in the conversation's task lists when `TChatApp` provides them
 * (`provideTaskListHistory`), else among the calls of the same reply. A list that replaces the one before it
 * (`isTaskListReplacement`) folds the old items into one "Removed n" line.
 *
 * The item in progress never turns here, even while the reply streams: the list docked above the composer
 * (`TTaskDock`) is the one that shows work under way, and two marks turning for one item read as two things.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ToolRendererProps } from '../chat/chat-render-context'
import {
  isTaskListReplacement,
  previousTaskList,
  readTaskList,
  taskListChanges,
  taskListHistory,
  taskProgress,
  useTaskListHistory,
  type TaskListSnapshot,
} from '../../headless/task-list'
import { useMessageToolCalls } from './sub-agent-view'
import TTaskChecklist from './TTaskChecklist.vue'

const props = defineProps<ToolRendererProps>()

const t = useAiI18n()
const provided = useTaskListHistory()
const messageCalls = useMessageToolCalls()
const history = computed<readonly TaskListSnapshot[]>(() =>
  provided?.value
  ?? taskListHistory([{ id: '', role: 'assistant', content: '', createdAt: '', toolCalls: [...messageCalls.value] }]),
)

const items = computed(() => readTaskList(props.toolCall) ?? [])
const previous = computed(() => previousTaskList(history.value, props.toolCall))
const changes = computed(() => (previous.value ? taskListChanges(previous.value, items.value) : null))
const replacement = computed(() => isTaskListReplacement(previous.value, items.value))
const progress = computed(() => taskProgress(items.value))
const showAll = ref(false)

const title = computed(() => {
  if (items.value.length === 0) return t.value.turn.taskListCleared
  return previous.value ? t.value.turn.taskListUpdated : t.value.turn.taskListCreated
})
</script>

<template>
  <div class="t-task-list-call" data-task-list>
    <div class="t-task-list-call__head">
      <Icon icon="lucide:list-checks" class="t-task-list-call__icon" aria-hidden="true" />
      <span class="t-task-list-call__title">{{ title }}</span>
      <span v-if="items.length" class="t-task-list-call__progress">
        {{ formatAiMessage(t.turn.tasksProgress, { count: progress.done, total: progress.total }) }}
      </span>
      <button
        v-if="changes && items.length"
        type="button"
        class="t-task-list-call__toggle"
        :aria-expanded="showAll"
        @click="showAll = !showAll"
      >
        {{ showAll ? t.turn.hideTasks : t.turn.showTasks }}
      </button>
    </div>
    <TTaskChecklist v-if="!changes || showAll" :items="items" />
    <TTaskChecklist v-else-if="changes.length" :changes="changes" :fold-removed="replacement" />
  </div>
</template>

<style scoped>
.t-task-list-call {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
  max-width: 100%;
  padding: 8px 12px;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-control-radius-md);
}
.t-task-list-call__head {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
  color: var(--tnzi-ai-text-secondary);
}
.t-task-list-call__icon { flex: none; }
.t-task-list-call__title { color: var(--tnzi-ai-text); font-weight: 500; }
.t-task-list-call__progress { font-variant-numeric: tabular-nums; }
.t-task-list-call__toggle {
  margin-left: auto;
  padding: 0 4px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  cursor: pointer;
}
.t-task-list-call__toggle:hover { color: var(--tnzi-ai-text); }
.t-task-list-call__toggle:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
</style>
