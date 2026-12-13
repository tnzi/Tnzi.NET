<script setup lang="ts">
/**
 * @experimental
 * TTaskRow - one task of the conversation as a row of a list (`TBackgroundTasks`, `TTaskIndicator`), in two lines:
 *
 * - its name, how long it has run (counting while it runs) and, for a running one, a Stop square;
 * - in quiet text, what kind it is (a sub-agent and its type, or a background command) and what it does now (the
 *   CLI's activity line, a command's command line), or for a finished one how it ended (its outcome, an exit code).
 *
 * The icon at the start says the kind while it runs (a bot, a terminal) and the outcome once it has finished. The row
 * is a button (`select`); Stop is a button of its own beside it (`stop`).
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import {
  formatTaskDuration,
  taskActivity,
  taskCommand,
  taskElapsedMs,
  taskExitCode,
  taskTitle,
  type TaskEntry,
} from '../../headless/cli-tasks'
import TStreamLoader from '../streaming/TStreamLoader.vue'

const props = withDefaults(
  defineProps<{
    entry: TaskEntry
    /** The clock (ms) the running time is counted to. */
    now: number
    /** The task whose view is open. */
    current?: boolean
    /** Offer Stop (a running task the conversation can stop). */
    stoppable?: boolean
    /** Stop was asked and the task has not said it stopped. */
    stopping?: boolean
    /** Levels to set the row in by (a sub-agent's sub-agent). */
    depth?: number
  }>(),
  { current: false, stoppable: false, stopping: false, depth: 0 },
)

const emit = defineEmits<{
  select: [entry: TaskEntry]
  stop: [entry: TaskEntry]
}>()

const t = useAiI18n()

const running = computed(() => props.entry.status === 'running')
const kindLabel = computed(() => (props.entry.kind === 'agent' ? t.value.tasks.agent : t.value.tasks.command))
const title = computed(() => taskTitle(props.entry.toolCall) || kindLabel.value)
const duration = computed(() => formatTaskDuration(taskElapsedMs(props.entry.detail, props.now)))

/* The second line: the kind, then what it does now or how it ended. */
const detailLine = computed(() => {
  const call = props.entry.toolCall
  const type = props.entry.kind === 'agent' ? props.entry.detail.agentType?.trim() : ''
  const kind = type && type !== title.value ? `${kindLabel.value} · ${type}` : kindLabel.value
  if (running.value) {
    const doing = props.entry.kind === 'agent' ? taskActivity(call) : commandUnlessTitle()
    return doing ? `${kind} · ${doing}` : kind
  }
  const exitCode = props.entry.kind === 'command' ? taskExitCode(props.entry.detail) : null
  const outcome = exitCode !== null
    ? `${t.value.tasks[props.entry.status]} · ${formatAiMessage(t.value.tasks.exitCode, { code: exitCode })}`
    : t.value.tasks[props.entry.status]
  return `${outcome} · ${kind}`
})

function commandUnlessTitle(): string {
  const command = taskCommand(props.entry.toolCall)
  return command && command !== title.value ? command : ''
}

const kindIcon = computed(() => (props.entry.kind === 'agent' ? 'lucide:bot' : 'lucide:terminal'))
const statusIcon: Record<string, string> = {
  completed: 'lucide:check',
  failed: 'lucide:x',
  stopped: 'lucide:square',
}
</script>

<template>
  <div class="t-task-row" :class="[`is-${entry.status}`, { 'is-current': current }]" :style="{ '--t-task-depth': depth }">
    <button
      type="button"
      class="t-task-row__main"
      :aria-pressed="current"
      :aria-label="formatAiMessage(t.tasks.open, { title })"
      :title="title"
      data-task-row
      :data-task-opener="entry.id"
      @click="emit('select', entry)"
    >
      <span class="t-task-row__icon" role="img" :aria-label="t.tasks[entry.status]">
        <Icon :icon="running ? kindIcon : statusIcon[entry.status] ?? kindIcon" />
      </span>
      <span class="t-task-row__text">
        <span class="t-task-row__line">
          <span class="t-task-row__title">{{ title }}</span>
          <span v-if="duration" class="t-task-row__time">{{ duration }}</span>
        </span>
        <span class="t-task-row__detail">{{ detailLine }}</span>
      </span>
    </button>
    <button
      v-if="stoppable"
      type="button"
      class="t-task-row__stop"
      :disabled="stopping"
      :aria-label="formatAiMessage(t.tasks.stopNamed, { title })"
      :title="stopping ? t.tasks.stopping : t.tasks.stop"
      @click="emit('stop', entry)"
    >
      <TStreamLoader v-if="stopping" :size="12" />
      <Icon v-else icon="lucide:circle-stop" aria-hidden="true" />
    </button>
  </div>
</template>

<style scoped>
.t-task-row {
  display: flex;
  align-items: center;
  gap: 2px;
  min-width: 0;
}
.t-task-row__main {
  display: flex;
  flex: 1 1 auto;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  margin: 0;
  padding: 4px 8px 4px calc(8px + var(--t-task-depth, 0) * 16px);
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition: background-color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-task-row__main:hover { background: var(--tnzi-ai-hover); }
.t-task-row.is-current .t-task-row__main { background: var(--tnzi-ai-selected); }
.t-task-row__main:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
.t-task-row__icon {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  height: 20px;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-task-row.is-running .t-task-row__icon { color: var(--tnzi-ai-accent-text); }
.t-task-row.is-completed .t-task-row__icon { color: var(--tnzi-ai-success); }
.t-task-row.is-failed .t-task-row__icon { color: var(--tnzi-ai-danger); }
.t-task-row.is-stopped .t-task-row__icon { color: var(--tnzi-ai-text-tertiary); }
.t-task-row__text {
  display: flex;
  flex: 1 1 auto;
  flex-direction: column;
  min-width: 0;
}
.t-task-row__line {
  display: flex;
  align-items: baseline;
  gap: 8px;
  min-width: 0;
}
.t-task-row__title {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-task-row.is-running .t-task-row__title { font-weight: 500; }
.t-task-row__time {
  flex-shrink: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-variant-numeric: tabular-nums;
}
.t-task-row__detail {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
}
.t-task-row__stop {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-row-action-size, 28px);
  height: var(--tnzi-ai-row-action-size, 28px);
  margin: 0;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-control-icon-size-sm);
  cursor: pointer;
}
.t-task-row__stop:hover:not(:disabled) { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-danger); }
.t-task-row__stop:disabled { cursor: default; }
.t-task-row__stop:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
</style>
