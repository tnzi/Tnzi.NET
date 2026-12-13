<script setup lang="ts">
/**
 * @experimental
 * TFileEditCall - a call that edits files (`Edit`, `MultiEdit`, `Write`, Codex's `apply_patch`), as a tool step:
 * "Edited Login.vue +3 -1", opening on the lines it changed (`TFileDiff`), one block per file, each with
 * "Open in changes" when the product handles it (`ChatRenderContext.openFileChange`).
 *
 * The edit is read with `toolCallFileEdits`: what the CLI reported, else the patch text, else the arguments. A call
 * that has not finished, or failed, opens on its error (if any) and nothing else.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { toolCallFileEdits } from '../../headless/turn-changes'
import { useChatRenderContext, type ToolRendererProps } from '../chat/chat-render-context'
import TToolStep from './TToolStep.vue'
import TToolOutput from './TToolOutput.vue'
import TFileDiff from './TFileDiff.vue'
import { toolCallState, readableToolName } from './tool-call-status'
import { resolveToolEntry } from './built-in-tool-renderers'
import { describeToolStep, shownStepState, stepPhrase } from './tool-steps'

const props = defineProps<ToolRendererProps>()

const t = useAiI18n()
const context = useChatRenderContext()

const callState = computed(() => toolCallState(props.toolCall, props.streaming))
const described = computed(() => {
  const describe = resolveToolEntry(props.toolCall.name, context.value.toolRenderers).describe
  return describe ? describeToolStep(props.toolCall, describe, t.value) : null
})
const state = computed(() =>
  described.value ? shownStepState({ description: described.value, state: callState.value }) : callState.value,
)
const label = computed(() =>
  described.value ? stepPhrase({ description: described.value, state: callState.value }) : readableToolName(props.toolCall.name),
)

const edits = computed(() => toolCallFileEdits(props.toolCall))
const fileName = (path: string) => path.split(/[\\/]/).filter(Boolean).pop() ?? path
const subject = computed(() => {
  if (described.value?.subject) return described.value.subject
  const paths = [...new Set(edits.value.map((edit) => edit.path))]
  return paths.length === 1 ? fileName(paths[0]!) : paths.length > 1 ? `${fileName(paths[0]!)} +${paths.length - 1}` : null
})
const added = computed(() => edits.value.reduce((sum, edit) => sum + edit.added, 0))
const removed = computed(() => edits.value.reduce((sum, edit) => sum + edit.removed, 0))
const error = computed(() => (callState.value === 'failed' ? props.toolCall.error ?? null : null))

function open(path: string, oldPath: string | null): void {
  context.value.openFileChange?.({ path, oldPath, toolCallId: props.toolCall.id ?? null })
}
</script>

<template>
  <TToolStep
    class="t-file-edit"
    :state="state"
    :label="label"
    :subject="subject"
    mono
    icon="lucide:file-pen-line"
    :expandable="edits.length > 0 || !!error"
  >
    <template v-if="added || removed" #meta>
      <span v-if="added" class="t-file-edit__added" :aria-label="formatAiMessage(t.tasks.linesAdded, { count: added })">+{{ added }}</span>
      <span v-if="removed" class="t-file-edit__removed" :aria-label="formatAiMessage(t.tasks.linesRemoved, { count: removed })">-{{ removed }}</span>
    </template>
    <div v-for="(edit, i) in edits" :key="`${edit.path}:${i}`" class="t-file-edit__file">
      <div class="t-file-edit__head">
        <span class="t-file-edit__path" :title="edit.path">{{ edit.path }}</span>
        <button
          v-if="context.openFileChange"
          type="button"
          class="t-file-edit__open"
          data-open-file-change
          @click="open(edit.path, edit.oldPath)"
        >
          <Icon icon="lucide:panel-right-open" aria-hidden="true" />
          {{ t.turn.openInChanges }}
        </button>
      </div>
      <TFileDiff :hunks="edit.hunks" :truncated="edit.truncated" />
    </div>
    <TToolOutput v-if="error" :text="error" :mono="false" error />
  </TToolStep>
</template>

<style scoped>
.t-file-edit__added { color: var(--tnzi-ai-success); }
.t-file-edit__removed { color: var(--tnzi-ai-danger); margin-left: 4px; }
.t-file-edit__file + .t-file-edit__file { margin-top: 8px; }
.t-file-edit__head {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  margin-bottom: 4px;
}
.t-file-edit__path {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-code);
  color: var(--tnzi-ai-text-secondary);
}
.t-file-edit__open {
  display: inline-flex;
  flex: none;
  align-items: center;
  gap: 4px;
  padding: 2px 6px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  cursor: pointer;
}
.t-file-edit__open:hover { color: var(--tnzi-ai-text); background: var(--tnzi-ai-hover); }
.t-file-edit__open:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
</style>
