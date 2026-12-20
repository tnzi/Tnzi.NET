<script setup lang="ts">
/**
 * @experimental
 * TTaskDock - the agent's latest task list, docked above the composer as one line: "Tasks 3/7" and the item in
 * progress (in its in-progress words), opening on the whole checklist. `TChatApp` shows it first in the band above
 * the composer (task list, queued messages, cards) for `dockedTaskList(messages)`: the latest list while the run
 * that wrote it goes on (waiting on a card, and a message it took in mid-turn, included), gone once that run ends,
 * finished or not; the transcript keeps the list where it was written (`TTaskListCall`). The item in progress turns only while `running`, and reads in
 * its in-progress words here only: in the transcript every item reads as its content.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { taskItemLabel, taskProgress, type TaskItem } from '../../headless/task-list'
import TTaskChecklist from '../reasoning/TTaskChecklist.vue'

const props = defineProps<{
  items: readonly TaskItem[]
  /** A turn is running: the item in progress turns. */
  running?: boolean
}>()

const t = useAiI18n()
const open = ref(false)
const progress = computed(() => taskProgress(props.items))
const current = computed(() => props.items.find((item) => item.status === 'in_progress') ?? null)
const label = computed(() => formatAiMessage(t.value.turn.tasksProgress, { count: progress.value.done, total: progress.value.total }))
</script>

<template>
  <section class="t-task-dock" :class="{ 'is-open': open }" :aria-label="t.turn.tasks" data-task-dock>
    <button
      type="button"
      class="t-task-dock__line"
      :aria-expanded="open"
      :title="open ? t.turn.hideTasks : t.turn.showTasks"
      @click="open = !open"
    >
      <Icon icon="lucide:list-checks" class="t-task-dock__icon" aria-hidden="true" />
      <span class="t-task-dock__count">{{ label }}</span>
      <span v-if="current && !open" class="t-task-dock__current">{{ taskItemLabel(current) }}</span>
      <Icon icon="lucide:chevron-up" class="t-task-dock__chevron" aria-hidden="true" />
    </button>
    <div v-if="open" class="t-task-dock__list t-ai-scroll">
      <TTaskChecklist :items="items" :running="running" in-progress-words />
    </div>
  </section>
</template>

<style scoped>
.t-task-dock {
  display: flex;
  flex-direction: column;
  min-width: 0;
  max-width: 100%;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-control-radius-md);
  background: var(--tnzi-ai-surface);
}
.t-task-dock__line {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  min-height: 34px;
  padding: 0 12px;
  border: 0;
  border-radius: inherit;
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-chat-font-size-label);
  text-align: left;
  cursor: pointer;
}
.t-task-dock__line:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
.t-task-dock__icon { flex: none; }
.t-task-dock__count {
  flex: none;
  color: var(--tnzi-ai-text);
  font-weight: 500;
  font-variant-numeric: tabular-nums;
}
.t-task-dock__current {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-task-dock__chevron {
  flex: none;
  margin-left: auto;
  transition: transform 0.15s ease;
}
.t-task-dock.is-open .t-task-dock__chevron { transform: rotate(180deg); }
.t-task-dock__list {
  position: relative;
  max-height: min(40vh, 320px);
  overflow: auto;
  padding: 4px 12px 10px;
}
</style>
