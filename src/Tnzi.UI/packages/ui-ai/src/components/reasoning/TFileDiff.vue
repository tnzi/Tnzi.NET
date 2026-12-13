<script setup lang="ts">
/**
 * @experimental
 * TFileDiff - the lines a file edit changed, unified-diff style: removed lines on a danger tint, added lines on a
 * success tint, unchanged lines around them plain, each with its old and new line number when the source gave them
 * (an edit read from a tool's arguments has none). Hunks are separated by a thin rule; a long line scrolls
 * sideways inside the box rather than wrapping. `truncated` adds a last line saying some of it was left out.
 *
 * Data comes from `toolCallFileEdits` / `fileEditsInTurn` (`@tnzi/ui-ai/headless`).
 */
import { computed } from 'vue'
import { useAiI18n } from '../../i18n/index'
import type { DiffHunk } from '../../headless/turn-changes'

const props = withDefaults(
  defineProps<{
    hunks: readonly DiffHunk[]
    truncated?: boolean
  }>(),
  { truncated: false },
)

const t = useAiI18n()
const numbered = computed(() => props.hunks.some((hunk) => hunk.lines.some((line) => line.oldNumber != null || line.newNumber != null)))
const sign = { add: '+', remove: '-', context: ' ' } as const
</script>

<template>
  <div class="t-file-diff t-ai-scroll" :class="{ 'is-numbered': numbered }">
    <div v-if="hunks.length === 0" class="t-file-diff__empty">{{ t.turn.noLines }}</div>
    <div v-for="(hunk, h) in hunks" :key="h" class="t-file-diff__hunk">
      <div
        v-for="(line, i) in hunk.lines"
        :key="i"
        class="t-file-diff__line"
        :class="`is-${line.kind}`"
      >
        <template v-if="numbered">
          <span class="t-file-diff__number" aria-hidden="true">{{ line.oldNumber ?? '' }}</span>
          <span class="t-file-diff__number" aria-hidden="true">{{ line.newNumber ?? '' }}</span>
        </template>
        <span class="t-file-diff__sign" aria-hidden="true">{{ sign[line.kind] }}</span>
        <span class="t-file-diff__text">{{ line.text }}</span>
      </div>
    </div>
    <div v-if="truncated" class="t-file-diff__truncated" role="note">{{ t.turn.truncated }}</div>
  </div>
</template>

<style scoped>
.t-file-diff {
  position: relative;
  max-height: 420px;
  overflow: auto;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: var(--tnzi-ai-surface);
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-chat-font-size-code);
  line-height: 18px;
}
.t-file-diff__hunk + .t-file-diff__hunk {
  border-top: 1px dashed var(--tnzi-ai-border);
}
.t-file-diff__line {
  display: flex;
  min-width: max-content;
  white-space: pre;
  color: var(--tnzi-ai-text);
}
.t-file-diff__line.is-add {
  background: color-mix(in srgb, var(--tnzi-ai-success) 12%, transparent);
}
.t-file-diff__line.is-remove {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 12%, transparent);
}
.t-file-diff__number {
  flex: none;
  width: 4ch;
  padding-right: 1ch;
  text-align: right;
  color: var(--tnzi-ai-text-tertiary);
  user-select: none;
}
.t-file-diff__sign {
  flex: none;
  width: 2ch;
  padding-left: 0.5ch;
  color: var(--tnzi-ai-text-secondary);
  user-select: none;
}
.t-file-diff__text {
  padding-right: 1ch;
}
.t-file-diff__empty,
.t-file-diff__truncated {
  padding: 4px 8px;
  color: var(--tnzi-ai-text-secondary);
  font-family: inherit;
}
.t-file-diff__truncated {
  border-top: 1px solid var(--tnzi-ai-border);
}
</style>
