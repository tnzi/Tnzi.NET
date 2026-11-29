<script setup lang="ts">
/**
 * TCodeBlock - Code syntax highlighting with copy button
 *
 * Uses shiki for async highlighting with dual light/dark theme support.
 * Falls back to plain <pre><code> while shiki loads.
 */

import { computed, ref, onBeforeUnmount } from 'vue';
import TIconButton from '../controls/TIconButton.vue';
import { useCodeHighlight } from '../../headless/useCodeHighlight';
import { useAiI18n } from '../../i18n/index';

const t = useAiI18n();

const props = withDefaults(defineProps<{
  code: string;
  /** Programming language (e.g., "typescript", "python"). */
  language?: string;
  showLineNumbers?: boolean;
  class?: string;
}>(), {
  language: '',
  showLineNumbers: false,
});

// Re-highlights on a change of the code or the language and drops a pass a
// newer input has superseded, so a late Shiki result never replaces a newer
// one. Debounced because streamed code changes on every token.
const { html: highlightedHtml, error: highlightError } = useCodeHighlight(
  () => props.code,
  () => props.language || 'text',
  { debounceMs: 150 },
);
// Shiki unavailable (or the grammar failed): the plain fallback below.
const isLoaded = computed(() => !highlightError.value);
const isCopied = ref(false);

let copyTimeout: ReturnType<typeof setTimeout> | null = null;

function handleCopy(): void {
  navigator.clipboard.writeText(props.code).catch(() => {
    // Clipboard API unavailable - silent fail
  });

  isCopied.value = true;
  if (copyTimeout) clearTimeout(copyTimeout);
  copyTimeout = setTimeout(() => {
    isCopied.value = false;
  }, 2000);
}

onBeforeUnmount(() => {
  if (copyTimeout) clearTimeout(copyTimeout);
});
</script>

<template>
  <div class="t-code-block" :class="props.class">
    <!-- Header bar -->
    <div class="t-code-block__header">
      <span v-if="props.language" class="t-code-block__lang font-mono">{{ props.language }}</span>
      <span v-else>&nbsp;</span>
      <div class="flex items-center gap-1">
        <slot name="actions" />
        <TIconButton
          :icon="isCopied ? 'lucide:check' : 'lucide:copy'"
          size="sm"
          class="t-code-block__copy"
          :class="{ 't-code-block__copy--done': isCopied }"
          :label="isCopied ? t.chat.copied : t.chat.copyCode"
          @click="handleCopy"
        />
      </div>
    </div>

    <!-- Highlighted code -->
    <div
      v-if="isLoaded && highlightedHtml"
      class="t-code-block__highlighted t-ai-scroll"
      :class="{ 't-code-block__highlighted--line-numbers': showLineNumbers }"
      v-html="highlightedHtml"
    />

    <!-- Fallback (plain text) -->
    <pre
      v-else
      class="t-code-block__fallback t-ai-scroll"
    ><code :class="language && `language-${language}`">{{ props.code }}</code></pre>
  </div>
</template>

<style scoped>
.t-code-block {
  position: relative;
  border-radius: var(--tnzi-ai-radius-control);
  background-color: var(--tnzi-ai-code-bg);
  overflow: hidden;
}
.t-code-block__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 2px 4px 2px 12px;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-secondary);
  border-bottom: 1px solid color-mix(in srgb, var(--tnzi-ai-border) 50%, transparent);
}
.t-code-block__lang { color: var(--tnzi-ai-text-secondary); }
.t-code-block__copy.t-code-block__copy--done { color: var(--tnzi-ai-success); }
.t-code-block__highlighted {
  overflow-x: auto;
  position: relative;
  padding: 12px;
  font-size: var(--tnzi-ai-font-size-md);
  line-height: var(--tnzi-ai-code-line-height, 1.5);
}
.t-code-block__highlighted :deep(pre) {
  background: transparent !important;
  padding: 0 !important;
  margin: 0 !important;
}
.t-code-block__fallback {
  overflow-x: auto;
  position: relative;
  padding: 12px;
  font-size: var(--tnzi-ai-font-size-md);
  line-height: var(--tnzi-ai-code-line-height, 1.5);
  margin: 0;
}
</style>
