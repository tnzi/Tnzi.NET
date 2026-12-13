<script setup lang="ts">
/**
 * @experimental
 * TTurnChanges - the files a finished turn changed, in one card under its answer: "Changed 3 files +40 -12", then a
 * row per file (its name, its folder, what happened to it, its line counts), at most `maxFiles` of them and a line
 * saying how many more. A row opens the turn's edits of that file (`TFileDiff`), worked out only then; each row has
 * "Open in changes" when the product handles it (`ChatRenderContext.openFileChange`).
 *
 * Everything comes from the turn's tool calls (`turnFileChanges` / `fileEditsInTurn`), its sub-agents' included;
 * no repository is read. `TThreadMessage` shows it under an answer that is over (`showTurnChanges`).
 */
import { computed, reactive } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import type { ToolCallInfo } from '../../headless/useChat'
import { fileEditsInTurn, turnFileChanges, type TurnFileChange } from '../../headless/turn-changes'
import TFileDiff from '../reasoning/TFileDiff.vue'
import { useChatRenderContext } from './chat-render-context'
import { vTooltip } from '../../headless/tooltip'

const props = withDefaults(
  defineProps<{
    /** The turn's tool calls (the message's `toolCalls`, sub-agents' calls included). */
    toolCalls: readonly ToolCallInfo[]
    /** The reply they belong to, handed on with "Open in changes". */
    messageId?: string | null
    /** Most files listed. */
    maxFiles?: number
  }>(),
  { messageId: null, maxFiles: 20 },
)

const t = useAiI18n()
const context = useChatRenderContext()

const changes = computed(() => turnFileChanges(props.toolCalls))
const listed = computed(() => changes.value.files.slice(0, props.maxFiles))
const more = computed(() => changes.value.files.length - listed.value.length)
const title = computed(() =>
  changes.value.files.length === 1 ? t.value.turn.changedOneFile : formatAiMessage(t.value.turn.changedFiles, { count: changes.value.files.length }),
)

const open = reactive(new Set<string>())
function toggle(path: string): void {
  if (open.has(path)) open.delete(path)
  else open.add(path)
}
/* Worked out only for a row that is open, and only once per change of the calls. */
const diffs = computed(() => new Map([...open].map((path) => [path, fileEditsInTurn(props.toolCalls, path)])))

const name = (path: string) => path.split(/[\\/]/).filter(Boolean).pop() ?? path
const folder = (path: string) => {
  const cut = Math.max(path.lastIndexOf('/'), path.lastIndexOf('\\'))
  return cut > 0 ? path.slice(0, cut) : ''
}

function openInChanges(file: TurnFileChange): void {
  context.value.openFileChange?.({ path: file.path, oldPath: file.oldPath, messageId: props.messageId })
}
</script>

<template>
  <section v-if="changes.files.length" class="t-turn-changes" :aria-label="title">
    <header class="t-turn-changes__head">
      <Icon icon="lucide:file-diff" class="t-turn-changes__icon" aria-hidden="true" />
      <span class="t-turn-changes__title">{{ title }}</span>
      <span class="t-turn-changes__counts">
        <span class="t-turn-changes__added" :aria-label="formatAiMessage(t.tasks.linesAdded, { count: changes.added })">+{{ changes.added }}</span>
        <span class="t-turn-changes__removed" :aria-label="formatAiMessage(t.tasks.linesRemoved, { count: changes.removed })">-{{ changes.removed }}</span>
      </span>
    </header>
    <ul class="t-turn-changes__list">
      <li v-for="file in listed" :key="file.path" class="t-turn-changes__item" :data-path="file.path">
        <div class="t-turn-changes__row">
          <button
            type="button"
            class="t-turn-changes__file"
            :aria-expanded="open.has(file.path)"
            :aria-label="formatAiMessage(t.turn.showDiff, { path: file.path })"
            :title="file.oldPath ? formatAiMessage(t.turn.renamedFrom, { path: file.oldPath }) : file.path"
            @click="toggle(file.path)"
          >
            <Icon icon="lucide:chevron-right" class="t-turn-changes__chevron" aria-hidden="true" />
            <span class="t-turn-changes__name">{{ name(file.path) }}</span>
            <span v-if="folder(file.path)" class="t-turn-changes__folder">{{ folder(file.path) }}</span>
            <span v-if="file.kind === 'create'" class="t-turn-changes__tag">{{ t.turn.created }}</span>
            <span v-else-if="file.kind === 'delete'" class="t-turn-changes__tag is-deleted">{{ t.turn.deleted }}</span>
            <span v-else-if="file.oldPath" class="t-turn-changes__tag">{{ formatAiMessage(t.turn.renamedFrom, { path: name(file.oldPath) }) }}</span>
          </button>
          <span class="t-turn-changes__counts">
            <span v-if="file.added" class="t-turn-changes__added">+{{ file.added }}</span>
            <span v-if="file.removed" class="t-turn-changes__removed">-{{ file.removed }}</span>
          </span>
          <button
            v-if="context.openFileChange"
            v-tooltip="t.turn.openInChanges"
            type="button"
            class="t-turn-changes__open"
            :aria-label="t.turn.openInChanges"
            data-open-file-change
            @click="openInChanges(file)"
          >
            <Icon icon="lucide:panel-right-open" aria-hidden="true" />
          </button>
        </div>
        <div v-if="open.has(file.path)" class="t-turn-changes__diff">
          <TFileDiff
            v-for="(edit, i) in diffs.get(file.path)?.edits ?? []"
            :key="i"
            :hunks="edit.hunks"
            :truncated="i === (diffs.get(file.path)?.edits.length ?? 0) - 1 && diffs.get(file.path)?.truncated"
          />
        </div>
      </li>
    </ul>
    <p v-if="more > 0" class="t-turn-changes__more">{{ formatAiMessage(t.turn.moreFiles, { count: more }) }}</p>
  </section>
</template>

<style scoped>
.t-turn-changes {
  min-width: 0;
  max-width: 100%;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-control-radius-md);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 20px;
}
.t-turn-changes__head {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 8px 12px;
  color: var(--tnzi-ai-text);
}
.t-turn-changes__icon { flex: none; color: var(--tnzi-ai-text-secondary); }
.t-turn-changes__title { flex: 1 1 auto; min-width: 0; font-weight: 500; }
.t-turn-changes__counts {
  display: inline-flex;
  flex: none;
  gap: 6px;
  font-variant-numeric: tabular-nums;
}
.t-turn-changes__added { color: var(--tnzi-ai-success); }
.t-turn-changes__removed { color: var(--tnzi-ai-danger); }
.t-turn-changes__list {
  margin: 0;
  padding: 0;
  list-style: none;
  border-top: 1px solid var(--tnzi-ai-border);
}
.t-turn-changes__item + .t-turn-changes__item { border-top: 1px solid var(--tnzi-ai-border); }
.t-turn-changes__row {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  padding: 0 8px 0 4px;
}
.t-turn-changes__file {
  display: flex;
  flex: 1 1 auto;
  align-items: center;
  gap: 6px;
  min-width: 0;
  min-height: 34px;
  padding: 0 4px;
  border: 0;
  background: transparent;
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.t-turn-changes__file:focus-visible,
.t-turn-changes__open:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; }
.t-turn-changes__chevron {
  flex: none;
  color: var(--tnzi-ai-text-tertiary);
  transition: transform 0.15s ease;
}
.t-turn-changes__file[aria-expanded='true'] .t-turn-changes__chevron { transform: rotate(90deg); }
.t-turn-changes__name {
  flex: none;
  max-width: 60%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-code);
}
.t-turn-changes__folder {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  direction: rtl;
  text-align: left;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-chat-font-size-code);
}
.t-turn-changes__tag {
  flex: none;
  padding: 0 6px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-code);
}
.t-turn-changes__tag.is-deleted { color: var(--tnzi-ai-danger); }
.t-turn-changes__open {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
}
.t-turn-changes__open:hover { background: var(--tnzi-ai-hover); color: var(--tnzi-ai-text); }
.t-turn-changes__diff { padding: 0 8px 8px; }
.t-turn-changes__diff > * + * { margin-top: 6px; }
.t-turn-changes__more {
  margin: 0;
  padding: 6px 12px;
  border-top: 1px solid var(--tnzi-ai-border);
  color: var(--tnzi-ai-text-secondary);
}
</style>
