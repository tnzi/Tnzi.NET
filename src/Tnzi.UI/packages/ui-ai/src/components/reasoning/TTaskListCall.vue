<script setup lang="ts">
/**
 * @experimental
 * TTaskListCall - a call that writes the agent's task list (Claude Code's `TodoWrite`, an ACP plan, Codex's
 * `update_plan`), in one of two looks chosen by `taskListPresentation`:
 *
 * - A card, in view under its run's line, when the list is news as a whole: the conversation's first list (or the
 *   first after it was emptied), or a list that replaces the one before it (`isTaskListReplacement`). The card stands
 *   for that list, not for the call that drew it: it shows the whole list as the latest settled update left it
 *   (`taskListCardItems`), in later replies too and live while a reply streams, titled with where the work is
 *   ("Tasks 5/10"). It stops following when a later call replaces or empties the list, keeping the last state its
 *   own list had. A failed call and a sub-agent's call are cards of what they wrote, as before: what changed, with a
 *   toggle for the whole list.
 * - Otherwise a quiet step of its run ("Updated tasks", "Tasks 3/5"), the way any other tool step reads; opened, it
 *   lists what changed since the list before it (started, completed, added, removed), with a toggle for the whole
 *   list. An emptied list is a step that says so ("Cleared the task list").
 *
 * The conversation's task lists come from `TChatApp` (`provideTaskListHistory`), else from the calls of the same
 * reply. Items read as their `content` in every state: several lists stay in view in a transcript, and an item in
 * its in-progress words would read as another task.
 *
 * The item in progress never turns here, even while the reply streams: the list docked above the composer
 * (`TTaskDock`) is the one that shows work under way, and two marks turning for one item read as two things.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { useChatRenderContext, type ToolRendererProps } from '../chat/chat-render-context'
import {
  isTaskListReplacement,
  previousTaskList,
  readTaskList,
  taskListCardItems,
  taskListChanges,
  taskListPresentation,
  taskProgress,
} from '../../headless/task-list'
import { useConversationTaskLists } from './task-list-view'
import { describeTaskList, resolveToolEntry } from './built-in-tool-renderers'
import { toolCallState } from './tool-call-status'
import { describeToolStep, shownStepState, stepPhrase } from './tool-steps'
import TTaskChecklist from './TTaskChecklist.vue'
import TToolStep from './TToolStep.vue'

const props = defineProps<ToolRendererProps>()

const t = useAiI18n()
const context = useChatRenderContext()
const history = useConversationTaskLists()

const items = computed(() => readTaskList(props.toolCall) ?? [])
const previous = computed(() => previousTaskList(history.value, props.toolCall))
/* Nothing to compare with: no list before it, or the one before it was emptied. */
const fresh = computed(() => !previous.value || previous.value.length === 0)
const changes = computed(() => (fresh.value ? null : taskListChanges(previous.value, items.value)))
const replacement = computed(() => isTaskListReplacement(previous.value, items.value))
const progress = computed(() => taskProgress(items.value))
const progressText = computed(() =>
  formatAiMessage(t.value.turn.tasksProgress, { count: progress.value.done, total: progress.value.total }),
)
const showAll = ref(false)
/* What changed is listed, unless nothing did: then the whole list is all there is to show. */
const listsChanges = computed(() => !!changes.value?.length && !showAll.value)

const asCard = computed(() => taskListPresentation(history.value, props.toolCall, props.streaming) === 'card')
/* A card of the agent's own list follows that list; a failed call's or a sub-agent's card shows what it wrote. */
const follows = computed(() =>
  asCard.value && !props.toolCall.parentId && props.toolCall.status !== 'failed' && props.toolCall.isSuccess !== false,
)
const cardItems = computed(() => (follows.value ? taskListCardItems(history.value, props.toolCall) : items.value))
const cardProgressText = computed(() => {
  const { done, total } = taskProgress(cardItems.value)
  return formatAiMessage(t.value.turn.tasksProgress, { count: done, total })
})

const title = computed(() => {
  if (items.value.length === 0) return t.value.turn.taskListCleared
  return fresh.value ? t.value.turn.taskListCreated : t.value.turn.taskListUpdated
})

const step = computed(() => ({
  description: describeToolStep(
    props.toolCall,
    resolveToolEntry(props.toolCall.name, context.value.toolRenderers).describe ?? describeTaskList,
    t.value,
  ),
  state: toolCallState(props.toolCall, props.streaming),
}))
</script>

<template>
  <div v-if="follows" class="t-task-list-call" data-task-list data-task-list-card>
    <div class="t-task-list-call__head">
      <Icon icon="lucide:list-checks" class="t-task-list-call__icon" aria-hidden="true" />
      <span class="t-task-list-call__title">{{ cardItems.length ? cardProgressText : t.turn.tasks }}</span>
    </div>
    <TTaskChecklist v-if="cardItems.length" :items="cardItems" />
  </div>
  <div v-else-if="asCard" class="t-task-list-call" data-task-list>
    <div class="t-task-list-call__head">
      <Icon icon="lucide:list-checks" class="t-task-list-call__icon" aria-hidden="true" />
      <span class="t-task-list-call__title">{{ title }}</span>
      <span v-if="items.length" class="t-task-list-call__progress">{{ progressText }}</span>
      <button
        v-if="changes?.length && items.length"
        type="button"
        class="t-task-list-call__toggle"
        :aria-expanded="showAll"
        @click="showAll = !showAll"
      >
        {{ showAll ? t.turn.hideTasks : t.turn.showTasks }}
      </button>
    </div>
    <TTaskChecklist v-if="listsChanges" :changes="changes" :fold-removed="replacement" />
    <TTaskChecklist v-else-if="items.length" :items="items" />
  </div>
  <TToolStep
    v-else
    class="t-task-list-step"
    data-task-list-step
    :state="shownStepState(step)"
    :label="stepPhrase(step)"
    icon="lucide:list-checks"
    :expandable="items.length > 0"
    default-open
  >
    <template v-if="items.length" #meta>{{ progressText }}</template>
    <div class="t-task-list-step__body">
      <button
        v-if="changes?.length"
        type="button"
        class="t-task-list-call__toggle"
        :aria-expanded="showAll"
        @click="showAll = !showAll"
      >
        {{ showAll ? t.turn.hideTasks : t.turn.showTasks }}
      </button>
      <TTaskChecklist v-if="listsChanges" :changes="changes" :fold-removed="replacement" />
      <TTaskChecklist v-else :items="items" />
    </div>
  </TToolStep>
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
.t-task-list-call__title { color: var(--tnzi-ai-text); font-weight: 500; font-variant-numeric: tabular-nums; }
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
/* The step's body: what changed, the toggle for the whole list at its top right. */
.t-task-list-step__body {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.t-task-list-step__body > .t-task-list-call__toggle {
  align-self: flex-end;
  font-size: var(--tnzi-ai-chat-font-size-label);
}
</style>
