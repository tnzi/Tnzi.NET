<script setup lang="ts">
/**
 * @experimental
 * TExternalTaskRow - one outside task (`ExternalTask`: a message delegated to another conversation) as a row of the
 * task lists (`TTaskIndicator`, `TBackgroundTasks`), in the two lines of `TTaskRow`:
 *
 * - its title and how long ago its status changed;
 * - in quiet text, where it stands (the product's `statusLabel`, else the `outcome`'s word, else the status's), where it
 *   went, and why (the outcome's note, else the entry's `reason`);
 * - with a `progress`, a third line: the latest progress note and how long ago it came.
 *
 * Each line is one line that truncates, so a row keeps its height at any width (a 320px phone included) and the
 * panel opened from the composer (whose group of these rows scrolls past 200px) does not grow past the cards stacked
 * above the composer.
 *
 * The icon says the outcome, else the status; one that needs the user (waiting on them, failed, blocked, a decision
 * of theirs) is drawn in the warning or danger tone.
 * The row opens the other side (`open`; with an `href` it is a link, so a modified click opens a new tab without the
 * event). Stop is offered on an entry under way that is `stoppable` (`stop`), Clear when it may be cleared (`dismiss`); the
 * product acts on both and passes the new list.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { formatTaskDuration } from '../../headless/cli-tasks'
import {
  externalChangedMs,
  externalProgressMs,
  externalTaskDetail,
  externalTaskTone,
  isExternalDismissible,
  isExternalOpen,
  needsAttention,
  type ExternalTask,
} from '../../headless/external-tasks'
import { useRelativeClock } from '../../headless/relative-time'

const props = withDefaults(
  defineProps<{
    task: ExternalTask
    /** Offer Clear on an entry that may be cleared. */
    dismissible?: boolean
  }>(),
  { dismissible: true },
)

const emit = defineEmits<{
  open: [task: ExternalTask]
  stop: [task: ExternalTask]
  dismiss: [task: ExternalTask]
}>()

const t = useAiI18n()
const clock = useRelativeClock()

const title = computed(() => props.task.title.trim() || props.task.name.trim() || t.value.tasks.delegate)
const detail = computed(() =>
  externalTaskDetail(props.task, { status: t.value.tasks.externalStatus, outcome: t.value.tasks.externalOutcome }),
)
const statusLabel = computed(() => detail.value[0] ?? props.task.status)
const detailLine = computed(() => detail.value.join(' · '))
const since = (ms: number): string => (Number.isNaN(ms) ? '' : formatTaskDuration(Math.max(0, clock.value - ms)))
const ago = computed(() => since(externalChangedMs(props.task)))
const progressText = computed(() => props.task.progress?.text?.trim() ?? '')
const progressAgo = computed(() => since(externalProgressMs(props.task)))
const attention = computed(() => needsAttention(props.task))
const tone = computed(() => externalTaskTone(props.task))
const canDismiss = computed(() => props.dismissible && isExternalDismissible(props.task))

const statusIcon: Record<ExternalTask['status'], string> = {
  pending: 'lucide:send',
  running: 'lucide:forward',
  awaiting: 'lucide:message-circle-question',
  answered: 'lucide:check',
  failed: 'lucide:circle-alert',
}

const outcomeIcon: Record<NonNullable<ExternalTask['outcome']>['kind'], string> = {
  done: 'lucide:check',
  blocked: 'lucide:octagon-pause',
  'needs-decision': 'lucide:message-circle-question',
  declined: 'lucide:ban',
}

const icon = computed(() =>
  (props.task.outcome && outcomeIcon[props.task.outcome.kind]) ?? statusIcon[props.task.status] ?? 'lucide:forward',
)

function onOpen(event: MouseEvent): void {
  // A link opened in a new tab or window by a modified click goes there by itself
  if (props.task.href && (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0)) return
  event.preventDefault()
  emit('open', props.task)
}
</script>

<template>
  <div class="t-external-row" :class="[`is-${task.status}`, `is-tone-${tone}`, { 'is-attention': attention }]">
    <component
      :is="task.href ? 'a' : 'button'"
      :type="task.href ? undefined : 'button'"
      :href="task.href || undefined"
      class="t-external-row__main"
      :aria-label="formatAiMessage(t.tasks.open, { title })"
      :title="title"
      data-external-row
      @click="onOpen"
    >
      <span class="t-external-row__icon" role="img" :aria-label="statusLabel">
        <Icon :icon="icon" />
      </span>
      <span class="t-external-row__text">
        <span class="t-external-row__line">
          <span class="t-external-row__title">{{ title }}</span>
          <span v-if="ago" class="t-external-row__time">{{ ago }}</span>
        </span>
        <span class="t-external-row__detail">{{ detailLine }}</span>
        <span v-if="progressText" class="t-external-row__progress" data-external-progress>
          <span class="t-external-row__progress-text">{{ progressText }}</span>
          <span v-if="progressAgo" class="t-external-row__time">{{ progressAgo }}</span>
        </span>
      </span>
    </component>
    <button
      v-if="task.stoppable && isExternalOpen(task)"
      type="button"
      class="t-external-row__action is-stop"
      :aria-label="formatAiMessage(t.tasks.stopNamed, { title })"
      :title="t.tasks.stop"
      data-external-stop
      @click="emit('stop', task)"
    >
      <Icon icon="lucide:circle-stop" aria-hidden="true" />
    </button>
    <button
      v-if="canDismiss"
      type="button"
      class="t-external-row__action"
      :aria-label="formatAiMessage(t.tasks.dismissNamed, { title })"
      :title="t.tasks.dismiss"
      data-external-dismiss
      @click="emit('dismiss', task)"
    >
      <Icon icon="lucide:x" aria-hidden="true" />
    </button>
  </div>
</template>

<style scoped>
.t-external-row {
  display: flex;
  align-items: center;
  gap: 2px;
  min-width: 0;
}
.t-external-row__main {
  display: flex;
  flex: 1 1 auto;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  margin: 0;
  padding: 4px 8px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  text-decoration: none;
  cursor: pointer;
  transition: background-color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-external-row__main:hover { background: var(--tnzi-ai-hover); }
.t-external-row__main:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
.t-external-row__icon {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  height: 20px;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-external-row.is-tone-accent .t-external-row__icon { color: var(--tnzi-ai-accent-text); }
.t-external-row.is-tone-warning .t-external-row__icon { color: var(--tnzi-ai-warning); }
.t-external-row.is-tone-success .t-external-row__icon { color: var(--tnzi-ai-success); }
.t-external-row.is-tone-danger .t-external-row__icon { color: var(--tnzi-ai-danger); }
.t-external-row__text {
  display: flex;
  flex: 1 1 auto;
  flex-direction: column;
  min-width: 0;
}
.t-external-row__line {
  display: flex;
  align-items: baseline;
  gap: 8px;
  min-width: 0;
}
.t-external-row__title {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-external-row.is-attention .t-external-row__title,
.t-external-row.is-running .t-external-row__title { font-weight: 500; }
.t-external-row__time {
  flex-shrink: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-variant-numeric: tabular-nums;
}
.t-external-row__detail {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
}
.t-external-row.is-tone-warning .t-external-row__detail { color: var(--tnzi-ai-warning-text); }
.t-external-row.is-tone-danger .t-external-row__detail { color: var(--tnzi-ai-danger-text); }
.t-external-row__progress {
  display: flex;
  align-items: baseline;
  gap: 8px;
  min-width: 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  line-height: 18px;
}
.t-external-row__progress-text {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-external-row__action {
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
.t-external-row__action:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-external-row__action.is-stop:hover { color: var(--tnzi-ai-danger); }
.t-external-row__action:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: -2px; }
</style>
