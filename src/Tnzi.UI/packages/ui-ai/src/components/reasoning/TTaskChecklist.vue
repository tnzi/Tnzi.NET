<script setup lang="ts">
/**
 * @experimental
 * TTaskChecklist - the agent's task list as a checklist: an open circle for an item to do, a turning one for the
 * item in progress, a check for a done one (muted, struck through). Each item reads as its `content` in every state;
 * with `inProgressWords` the item in progress reads in its in-progress words instead ("Running the tests"), for the
 * list docked above the composer, which shows work under way. With `changes` it lists only what changed instead, each with what happened to it ("Completed"); with
 * `foldRemoved` as well, the removed items fold into one line ("Removed 3") that opens on them, for the changes of a
 * list that replaced the one before it (`isTaskListReplacement`), where they would only repeat the old list.
 *
 * The item in progress turns only while `running` (the turn that drew the list is still going); otherwise it is a
 * still dotted circle, so a list nobody is working on does not look like work under way.
 *
 * Drawn by the task-list step in the transcript (`TTaskListCall`, never running: only the docked list turns) and the
 * list docked above the composer (`TTaskDock`, with `inProgressWords`).
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { taskItemLabel, type TaskItem, type TaskListChange } from '../../headless/task-list'

const props = withDefaults(
  defineProps<{
    items?: readonly TaskItem[]
    changes?: readonly TaskListChange[] | null
    /** With `changes`: the removed items fold into one line that opens on them. */
    foldRemoved?: boolean
    /** A turn is running: the item in progress turns. */
    running?: boolean
    /** The item in progress reads in its in-progress words (`activeForm`) rather than its content. */
    inProgressWords?: boolean
  }>(),
  { items: () => [], changes: null, foldRemoved: false, running: false, inProgressWords: false },
)

const t = useAiI18n()
const labelOf = (item: TaskItem) => (props.inProgressWords ? taskItemLabel(item) : item.content)
const showRemoved = ref(false)
const listed = computed(() =>
  props.changes && props.foldRemoved ? props.changes.filter((change) => change.kind !== 'removed') : props.changes ?? [],
)
const folded = computed(() =>
  props.changes && props.foldRemoved ? props.changes.filter((change) => change.kind === 'removed') : [],
)
const icon = { pending: 'lucide:circle', in_progress: 'lucide:loader-circle', completed: 'lucide:circle-check' } as const
const markFor = (item: TaskItem, running: boolean) =>
  item.status === 'in_progress' && !running ? 'lucide:circle-dot' : icon[item.status]
const stateWords = (item: TaskItem) =>
  item.status === 'completed' ? t.value.turn.taskDone : item.status === 'in_progress' ? t.value.turn.taskInProgress : t.value.turn.taskPending
const changeWords = (change: TaskListChange) => ({
  added: t.value.turn.taskAdded,
  started: t.value.turn.taskStarted,
  completed: t.value.turn.taskCompleted,
  removed: t.value.turn.taskRemoved,
})[change.kind]
</script>

<template>
  <ul class="t-task-checklist" :class="{ 'is-running': running }">
    <template v-if="changes">
      <li
        v-for="(change, i) in listed"
        :key="`${change.kind}:${i}`"
        class="t-task-checklist__item"
        :class="[`is-${change.item.status}`, `is-change-${change.kind}`]"
      >
        <Icon :icon="markFor(change.item, running)" class="t-task-checklist__mark" aria-hidden="true" />
        <span class="t-task-checklist__change">{{ changeWords(change) }}</span>
        <span class="t-task-checklist__text">{{ labelOf(change.item) }}</span>
      </li>
      <li v-if="folded.length" class="t-task-checklist__fold" data-task-removed-fold>
        <button
          type="button"
          class="t-task-checklist__fold-toggle"
          :class="{ 'is-open': showRemoved }"
          :aria-expanded="showRemoved"
          @click="showRemoved = !showRemoved"
        >
          <Icon icon="lucide:chevron-right" class="t-task-checklist__mark" aria-hidden="true" />
          <span>{{ formatAiMessage(t.turn.tasksRemoved, { count: folded.length }) }}</span>
        </button>
      </li>
      <template v-if="showRemoved">
        <li
          v-for="(change, i) in folded"
          :key="`removed:${i}`"
          class="t-task-checklist__item is-change-removed"
          :class="`is-${change.item.status}`"
        >
          <Icon :icon="markFor(change.item, running)" class="t-task-checklist__mark" aria-hidden="true" />
          <span class="t-task-checklist__change">{{ changeWords(change) }}</span>
          <span class="t-task-checklist__text">{{ labelOf(change.item) }}</span>
        </li>
      </template>
    </template>
    <template v-else>
      <li
        v-for="(item, i) in items"
        :key="`${item.content}:${i}`"
        class="t-task-checklist__item"
        :class="`is-${item.status}`"
      >
        <Icon :icon="markFor(item, running)" class="t-task-checklist__mark" aria-hidden="true" />
        <span class="sr-only">{{ stateWords(item) }}</span>
        <span class="t-task-checklist__text">{{ labelOf(item) }}</span>
      </li>
    </template>
  </ul>
</template>

<style scoped>
.t-task-checklist {
  display: flex;
  flex-direction: column;
  gap: 2px;
  margin: 0;
  padding: 0;
  list-style: none;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-task-checklist__item {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  color: var(--tnzi-ai-text);
}
.t-task-checklist__mark {
  flex: none;
  width: 16px;
  height: 16px;
  margin-top: 2px;
  color: var(--tnzi-ai-text-tertiary);
}
.is-in_progress > .t-task-checklist__mark { color: var(--tnzi-ai-accent-text); }
.is-completed > .t-task-checklist__mark { color: var(--tnzi-ai-success); }
.is-completed > .t-task-checklist__text {
  color: var(--tnzi-ai-text-secondary);
  text-decoration: line-through;
}
.is-change-removed > .t-task-checklist__text {
  color: var(--tnzi-ai-text-tertiary);
  text-decoration: line-through;
}
.is-in_progress > .t-task-checklist__text { font-weight: 500; }
.t-task-checklist__change {
  flex: none;
  color: var(--tnzi-ai-text-secondary);
}
.t-task-checklist__text {
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-task-checklist__fold { display: flex; min-width: 0; }
.t-task-checklist__fold-toggle {
  display: inline-flex;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  line-height: inherit;
  cursor: pointer;
}
.t-task-checklist__fold-toggle:hover { color: var(--tnzi-ai-text); }
.t-task-checklist__fold-toggle:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
.t-task-checklist__fold-toggle.is-open > .t-task-checklist__mark { transform: rotate(90deg); }
@media (prefers-reduced-motion: no-preference) {
  .is-running > .is-in_progress > .t-task-checklist__mark { animation: t-task-checklist-turn 1.6s linear infinite; }
}
@keyframes t-task-checklist-turn {
  to { transform: rotate(360deg); }
}
</style>
