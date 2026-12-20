<script setup lang="ts">
/**
 * @experimental
 * TToolRun - tool calls made back to back (no reply text between them), shown as one
 * quiet line that says what happened, with the steps one click away.
 *
 * While the run is in progress (`active`) the line is a working mark and what the latest
 * step is doing ("Reading a page"), the words sliding in as they change (not with reduced
 * motion). Once it is done the line sums the run up by kind ("Read 5 pages, searched the
 * web"), with no mark, unless a step failed and the run never got past it: then the line
 * opens with a failure mark and says what failed. A failure the run retried past (a later
 * step of the same kind completed) is said in the line's own muted words ("2 steps
 * retried after errors"), with no mark; opened, its step still shows as failed. Opened, a box with a hairline border holds one row per step, each
 * drawn by its renderer (`TToolCall`) as a row that still opens its own detail in place.
 *
 * Nothing the user came for is folded away: a step registered `alwaysVisible` (a file
 * handed over) is shown whole under the line, and what a folded step keeps in view (the
 * `after` slot of `TToolStep`) is moved under the line too. A run whose steps are all
 * always visible has no line at all.
 *
 * A task-list step is shown whole only when the list is news as a whole (the first list, or one that replaces the
 * list before it: `taskListPresentation`), as a card that then follows that list (`TTaskListCall`); an ordinary
 * update is a step of the line like any other ("Ran 4
 * commands, updated tasks"), opening on what changed. A task-list call still undecided (streaming, not finished)
 * is left out of the run until it is, so it never shows as a card and then folds, or the reverse. A product that
 * registers `alwaysVisible` for the task-list tools decides for itself.
 *
 * The words come from each step's description (see `ToolRendererEntry.describe`). One
 * step is a run too, so a reply reads the same however many tools it used, and history
 * looks like a finished live answer. A sub-agent the agent dispatched and a command it runs
 * in the background are steps too, counted by what happened to them ("Finished 6 background
 * commands", "An agent running"); opened, a sub-agent's row opens its own view.
 *
 * At the right end of the line, without opening the run: how many lines its steps added and
 * removed in files ("+12 -3") and thumbnails of the images they returned (`TRunImages`:
 * hover for a preview, click for the full-size viewer), except a step registered `showsImages`,
 * whose renderer shows them itself.
 */
import { computed, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ToolCallInfo } from '../../headless/useChat'
import { isAlwaysVisible, showsOwnImages, useChatRenderContext } from '../chat/chat-render-context'
import TStreamLoader from '../streaming/TStreamLoader.vue'
import TToolCall from './TToolCall.vue'
import TToolStep from './TToolStep.vue'
import { toolCallState } from './tool-call-status'
import { resolveToolEntry } from './built-in-tool-renderers'
import { describeToolStep, runningRunLabel, shownStepState, stepPhrase, summarizeToolRun, type ToolRunStep } from './tool-steps'
import { ToolRunScope, type ToolRunContext } from './tool-run-context'
import { isTaskStep, taskStepDescription, taskStepState } from './task-steps'
import { runImages, runLineChanges } from './run-extras'
import { isTaskListCall, taskListPresentation } from '../../headless/task-list'
import { useConversationTaskLists } from './task-list-view'
import TRunImages from './TRunImages.vue'

const props = withDefaults(
  defineProps<{
    toolCalls: readonly ToolCallInfo[]
    /** The message is still streaming (a call without a result is running, not waiting). */
    streaming?: boolean
    /** The run is still going: the message streams and nothing has been written after it. */
    active?: boolean
  }>(),
  { streaming: false, active: false },
)

defineSlots<{
  /** The working mark at the start of the line while the run is active. */
  mark?: () => unknown
}>()

const t = useAiI18n()
const context = useChatRenderContext()

interface RunItem {
  readonly key: string
  readonly toolCall: ToolCallInfo
  readonly step: ToolRunStep
  readonly alwaysVisible: boolean
  /** The step's renderer shows its result's images itself: they stay off the line. */
  readonly showsImages: boolean
}

const taskLists = useConversationTaskLists()

/* Whether a call shows whole under the line; null leaves it out of the run for now (a task list not decided yet). */
function keptInView(toolCall: ToolCallInfo, entry: ReturnType<typeof resolveToolEntry>): boolean | null {
  if (entry.alwaysVisible === undefined && isTaskListCall(toolCall)) {
    const shown = taskListPresentation(taskLists.value, toolCall, props.streaming)
    return shown === 'pending' ? null : shown === 'card'
  }
  return isAlwaysVisible(toolCall, entry)
}

interface ShownCall {
  readonly toolCall: ToolCallInfo
  readonly entry: ReturnType<typeof resolveToolEntry>
  readonly alwaysVisible: boolean
}

const shownCalls = computed<ShownCall[]>(() =>
  props.toolCalls.flatMap((toolCall) => {
    const entry = resolveToolEntry(toolCall.name, context.value.toolRenderers)
    const kept = isTaskStep(toolCall) ? false : keptInView(toolCall, entry)
    return kept === null ? [] : [{ toolCall, entry, alwaysVisible: kept }]
  }),
)

const items = computed<RunItem[]>(() =>
  shownCalls.value.map(({ toolCall, entry, alwaysVisible }, i) => {
    const task = isTaskStep(toolCall)
    return {
      key: toolCall.id ?? `${toolCall.name}:${i}`,
      toolCall,
      step: task
        ? { description: taskStepDescription(toolCall, t.value), state: taskStepState(toolCall) }
        : { description: describeToolStep(toolCall, entry.describe, t.value), state: toolCallState(toolCall, props.streaming) },
      alwaysVisible,
      showsImages: !task && showsOwnImages(toolCall, entry),
    }
  }),
)

/* An image is captioned with its step's words as the run lists them, in the interface's language. */
const visibleCalls = computed(() => shownCalls.value.map((shown) => shown.toolCall))
const images = computed(() =>
  runImages(visibleCalls.value, (_, i) => stepPhrase(items.value[i]!.step), (_, i) => !items.value[i]!.showsImages),
)
const lineChanges = computed(() => runLineChanges(visibleCalls.value))
const hasExtras = computed(() => images.value.length > 0 || lineChanges.value.added > 0 || lineChanges.value.removed > 0)

const kept = computed(() => items.value.filter((item) => item.alwaysVisible))
/* A run of nothing but steps that stay in view has nothing to fold. */
const hasLine = computed(() => items.value.some((item) => !item.alwaysVisible))

const summary = computed(() => summarizeToolRun(items.value.map((item) => item.step), t.value))
const runningLabel = computed(() => runningRunLabel(items.value.map((item) => item.step)))
const showFailure = computed(() => !props.active && summary.value.unrecoveredCount > 0)

const open = ref(false)
const outlet = ref<HTMLElement | null>(null)
const openSole = ref(0)
const runContext: ToolRunContext = { outlet, openSole }

function toggle(): void {
  open.value = !open.value
  if (open.value && items.value.length === 1) openSole.value += 1
}
</script>

<template>
  <div class="t-tool-run" :class="{ 'is-open': open, 'is-active': active }">
    <template v-if="hasLine">
      <div class="t-tool-run__head">
      <button type="button" class="t-tool-run__line" :aria-expanded="open" data-find-expand @click="toggle">
        <span v-if="active" class="t-tool-run__mark">
          <slot name="mark"><TStreamLoader :size="14" /></slot>
        </span>
        <span v-else-if="showFailure" class="t-tool-run__mark t-tool-run__mark--failed">
          <Icon icon="lucide:x-circle" aria-hidden="true" />
        </span>
        <span v-if="active" :key="runningLabel" class="t-tool-run__label is-live">{{ runningLabel }}</span>
        <span v-else class="t-tool-run__label" :title="summary.text">
          <span
            v-for="(part, i) in summary.parts"
            :key="i"
            :class="`t-tool-run__part--${part.tone}`"
          >{{ part.text }}</span>
        </span>
        <Icon icon="lucide:chevron-right" class="t-tool-run__chevron" aria-hidden="true" />
      </button>
      <span v-if="hasExtras" class="t-tool-run__extras">
        <span v-if="lineChanges.added || lineChanges.removed" class="t-tool-run__lines">
          <span v-if="lineChanges.added" class="t-tool-run__added" :aria-label="formatAiMessage(t.tasks.linesAdded, { count: lineChanges.added })">+{{ lineChanges.added }}</span>
          <span v-if="lineChanges.removed" class="t-tool-run__removed" :aria-label="formatAiMessage(t.tasks.linesRemoved, { count: lineChanges.removed })">-{{ lineChanges.removed }}</span>
        </span>
        <TRunImages v-if="images.length" :images="images" />
      </span>
      </div>

      <div v-show="open" class="t-tool-run__box">
        <ToolRunScope :context="runContext">
          <div v-for="item in items" :key="item.key" class="t-tool-run__row">
            <!-- A step shown whole under the line is listed here by its words only. -->
            <TToolStep
              v-if="item.alwaysVisible"
              :state="shownStepState(item.step)"
              :label="stepPhrase(item.step)"
              :subject="item.step.description.subject"
              :expandable="false"
            />
            <TToolCall v-else :tool-call="item.toolCall" :streaming="streaming" />
          </div>
        </ToolRunScope>
      </div>
      <div ref="outlet" class="t-tool-run__outlet" />
    </template>

    <div v-if="kept.length" class="t-tool-run__kept">
      <TToolCall v-for="item in kept" :key="item.key" :tool-call="item.toolCall" :streaming="streaming" />
    </div>
    <!-- No line to carry the working mark: it follows the steps instead, still only once. -->
    <span v-if="active && !hasLine" class="t-tool-run__mark t-tool-run__mark--alone">
      <slot name="mark"><TStreamLoader :size="14" /></slot>
    </span>
  </div>
</template>

<style scoped>
.t-tool-run {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  min-width: 0;
  max-width: 100%;
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
/* The line: muted text, no box, the chevron right after the words. */
.t-tool-run__line {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
  max-width: 100%;
  min-height: 32px;
  margin: 0;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition: color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-tool-run__line:hover { color: var(--tnzi-ai-text); }
/* The line and, at the content's right edge, what the steps changed and the images they returned. */
.t-tool-run__head {
  display: flex;
  align-items: center;
  gap: 12px;
  align-self: stretch;
  min-width: 0;
}
.t-tool-run__extras {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  gap: 8px;
  margin-left: auto;
}
.t-tool-run__lines {
  display: inline-flex;
  gap: 4px;
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-variant-numeric: tabular-nums;
}
.t-tool-run__added { color: var(--tnzi-ai-success); }
.t-tool-run__removed { color: var(--tnzi-ai-danger); }
.t-tool-run__line:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 2px;
}
.t-tool-run__mark {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 16px;
  height: 20px;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  line-height: 1;
  color: var(--tnzi-ai-text-tertiary);
}
.t-tool-run__mark--failed { color: var(--tnzi-ai-danger); }
.t-tool-run__label {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-tool-run__part--failed { color: var(--tnzi-ai-danger); }
.t-tool-run__chevron {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  color: var(--tnzi-ai-text-tertiary);
  transition: transform var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-tool-run.is-open .t-tool-run__chevron { transform: rotate(90deg); }
/* Each new step's words slide in; the label is re-created when they change. */
@media (prefers-reduced-motion: no-preference) {
  .t-tool-run__label.is-live { animation: t-tool-run-label-in 180ms var(--tnzi-ai-easing, ease) both; }
}
@keyframes t-tool-run-label-in {
  from { opacity: 0; transform: translateY(4px); }
  to { opacity: 1; transform: none; }
}
.t-tool-run__box {
  align-self: stretch;
  min-width: 0;
  margin: 2px 0 6px;
  border: none;
  background: var(--tnzi-ai-fill-card);
  border-radius: var(--tnzi-ai-control-radius-lg);
  overflow: hidden;
}
.t-tool-run__row + .t-tool-run__row { border-top: 1px solid var(--tnzi-ai-border); }
.t-tool-run__outlet {
  align-self: stretch;
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.t-tool-run__outlet:empty { display: none; }
.t-tool-run__kept {
  align-self: stretch;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
  min-width: 0;
  margin: 4px 0;
}
</style>
