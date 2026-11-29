<script setup lang="ts">
/**
 * @experimental
 * TTaskIndicator - the conversation's tasks (sub-agents and background commands) at a glance, for the composer's
 * toolbar: an icon with the number of tasks running, which opens a small panel above it.
 *
 * The panel opens when a mouse rests on the icon (a moment's delay, so passing over it does not flash it) and stays
 * while the pointer is on the icon or moves into the panel, closing shortly after it has left both; a hover-opened
 * panel leaves focus in the composer. A click (Enter / Space on the focused icon) opens it pinned and moves focus
 * into it, as does a click on the icon while a hover shows it; Escape closes it and puts focus back on the icon, and a
 * press inside a hover-opened panel pins it. A touch screen has no hover: a tap opens it. (`TPopover`'s `openOnHover`.)
 *
 * The panel lists the running tasks (`TTaskRow`: name, time, kind and what each does now, Stop) and folds the
 * finished ones into one line that opens them. Clicking a row opens that task's own view (`TTaskPanel`, through the
 * provided `SubAgentView`, in the product's side panel) and emits `select`. With `viewAll`, a last button opens the
 * full list (`view-all`: `TChatApp` shows its `tasksAside` tab).
 *
 * Nothing is drawn while the conversation has no task, so the toolbar keeps its room. `TChatApp` puts it in the
 * thread composer by itself (`taskIndicator`); a composer of a product's own takes it in a slot:
 *
 * ```vue
 * <TThreadComposer v-model="text">
 *   <template #right><TTaskIndicator :messages="messages" view-all @view-all="showTasks" /></template>
 * </TThreadComposer>
 * ```
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ChatMessage } from '../../headless/useChat'
import { collectTasks, countTasks, type TaskEntry } from '../../headless/cli-tasks'
import { useNow } from '../../headless/useNow'
import TPopover from '../overlay/TPopover.vue'
import TTaskRow from './TTaskRow.vue'
import { useSubAgentView, useTaskStopping, type StopTaskHandler } from './sub-agent-view'

const props = withDefaults(
  defineProps<{
    /** The conversation's messages. */
    messages: readonly ChatMessage[]
    /** How to stop a task, instead of the view's. */
    stopTask?: StopTaskHandler | null
    /** Offer a button that opens the full list (`view-all`). */
    viewAll?: boolean
    /** The most finished tasks the panel lists when opened (the latest ones). */
    finishedShown?: number
  }>(),
  { stopTask: null, viewAll: false, finishedShown: 5 },
)

const emit = defineEmits<{
  /** A row was clicked (after the task's view was opened). */
  select: [entry: TaskEntry]
  /** The full list was asked for. */
  'view-all': []
}>()

const t = useAiI18n()
const view = useSubAgentView()

const entries = computed(() => collectTasks(props.messages))
const running = computed(() => entries.value.filter((e) => e.status === 'running'))
const finished = computed(() => entries.value.filter((e) => e.status !== 'running'))
const counts = computed(() => countTasks(entries.value))
const latestFinished = computed(() => finished.value.slice(-props.finishedShown).reverse())
const showFinished = ref(false)

const now = useNow(() => running.value.length > 0)
const stopping = useTaskStopping(view, () => props.stopTask, () => finished.value)

const runningLabel = computed(() =>
  counts.value.running === 1
    ? t.value.tasks.indicatorOneRunning
    : formatAiMessage(t.value.tasks.indicatorRunning, { count: counts.value.running }),
)
const triggerLabel = computed(() => (counts.value.running ? runningLabel.value : t.value.tasks.indicator))

function select(entry: TaskEntry, close: () => void): void {
  view?.open(entry.id)
  emit('select', entry)
  close()
}

function showAll(close: () => void): void {
  emit('view-all')
  close()
}
</script>

<template>
  <TPopover
    v-if="entries.length"
    :label="t.tasks.listTitle"
    side="top"
    align="end"
    :width="360"
    open-on-hover
    style="--t-popover-padding: 4px"
  >
    <template #trigger="{ toggle, attrs, open }">
      <button
        type="button"
        class="t-task-indicator"
        :class="{ 'is-running': counts.running > 0, 'is-open': open }"
        v-bind="attrs"
        :aria-label="triggerLabel"
        data-task-indicator
        @click="toggle"
      >
        <Icon icon="lucide:list-checks" aria-hidden="true" />
        <span v-if="counts.running" class="t-task-indicator__badge" aria-hidden="true">{{ counts.running }}</span>
      </button>
    </template>
    <template #default="{ close }">
      <div class="t-task-indicator__panel">
        <div class="t-task-indicator__head">
          <span class="t-task-indicator__title">{{ t.tasks.listTitle }}</span>
          <span class="t-task-indicator__summary">{{ counts.running ? runningLabel : t.tasks.noneRunning }}</span>
        </div>
        <ul v-if="running.length" class="t-task-indicator__rows t-ai-scroll">
          <li v-for="entry in running" :key="entry.id">
            <TTaskRow
              :entry="entry"
              :now="now"
              :current="view?.current.value === entry.id"
              :stoppable="stopping.canStop(entry)"
              :stopping="stopping.isStopping(entry)"
              @select="select($event, close)"
              @stop="stopping.stop"
            />
          </li>
        </ul>
        <template v-if="finished.length">
          <button
            type="button"
            class="t-task-indicator__toggle"
            :aria-expanded="showFinished"
            @click="showFinished = !showFinished"
          >
            <Icon icon="lucide:chevron-right" class="t-task-indicator__chevron" aria-hidden="true" />
            <span>{{ formatAiMessage(t.tasks.finished, { count: finished.length }) }}</span>
          </button>
          <ul v-if="showFinished" class="t-task-indicator__rows t-ai-scroll">
            <li v-for="entry in latestFinished" :key="entry.id">
              <TTaskRow
                :entry="entry"
                :now="now"
                :current="view?.current.value === entry.id"
                @select="select($event, close)"
              />
            </li>
          </ul>
        </template>
        <button v-if="viewAll" type="button" class="t-task-indicator__all" @click="showAll(close)">
          {{ t.tasks.viewAll }}
        </button>
      </div>
    </template>
  </TPopover>
</template>

<style scoped>
.t-task-indicator {
  position: relative;
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 4px;
  min-width: 32px;
  height: 32px;
  margin: 0;
  padding: 0 8px;
  border: 0;
  border-radius: var(--tnzi-ai-radius-pill);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-lg);
  cursor: pointer;
  transition: background-color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease),
    color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-task-indicator:hover,
.t-task-indicator.is-open { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-task-indicator:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
.t-task-indicator.is-running { color: var(--tnzi-ai-accent-text); }
.t-task-indicator__badge {
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-accent);
  color: var(--tnzi-ai-on-accent);
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 600;
  line-height: 18px;
  text-align: center;
  font-variant-numeric: tabular-nums;
}
.t-task-indicator__panel {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  padding: 0;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-font-size-md);
  line-height: 20px;
}
.t-task-indicator__head {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 8px;
  padding: 4px 8px 2px;
}
.t-task-indicator__title {
  font-size: var(--tnzi-ai-font-size-sm);
  font-weight: 600;
}
.t-task-indicator__summary {
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
}
.t-task-indicator__rows {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 0;
  max-height: 260px;
  margin: 0;
  padding: 0;
  overflow-y: auto;
  list-style: none;
}
.t-task-indicator__toggle,
.t-task-indicator__all {
  display: flex;
  align-items: center;
  gap: 6px;
  min-height: 28px;
  margin: 0;
  padding: 2px 8px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-xs);
  text-align: left;
  cursor: pointer;
}
.t-task-indicator__toggle:hover,
.t-task-indicator__all:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-task-indicator__toggle:focus-visible,
.t-task-indicator__all:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
.t-task-indicator__all {
  justify-content: center;
  border-top: 1px solid var(--tnzi-ai-divider);
  border-radius: 0 0 var(--tnzi-ai-control-radius-tiny) var(--tnzi-ai-control-radius-tiny);
  color: var(--tnzi-ai-accent-text);
}
.t-task-indicator__chevron {
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  transition: transform var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-task-indicator__toggle[aria-expanded='true'] .t-task-indicator__chevron { transform: rotate(90deg); }
</style>
