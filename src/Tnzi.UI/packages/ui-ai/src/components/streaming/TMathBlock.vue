<script setup lang="ts">
/**
 * TMathBlock - Math formula rendering
 *
 * Uses KaTeX to render LaTeX math expressions.
 * Falls back to raw expression on parse error.
 *
 * KaTeX writes MathML only, which the browser lays out natively. Its HTML
 * output needs `katex.css` to position the glyph spans and to hide the MathML
 * copy written next to them; without the stylesheet a formula rendered as a
 * run of unpositioned glyphs beside a second, native rendering of itself.
 * MathML needs no stylesheet, so the component carries no CSS dependency.
 */

import { ref, watch, onMounted } from 'vue';

const props = withDefaults(defineProps<{
  expression: string;
  /** Block (centered, large) or inline mode. */
  display?: boolean;
  class?: string;
}>(), {
  display: false,
});

const renderedHtml = ref('');
const hasError = ref(false);

async function render(): Promise<void> {
  if (!props.expression) {
    renderedHtml.value = '';
    hasError.value = false;
    return;
  }

  try {
    const katex = await import('katex');
    renderedHtml.value = katex.default.renderToString(props.expression, {
      displayMode: props.display,
      throwOnError: false,
      output: 'mathml',
    });
    hasError.value = false;
  } catch {
    renderedHtml.value = '';
    hasError.value = true;
  }
}

onMounted(render);
watch(() => [props.expression, props.display], render);
</script>

<template>
  <span
    v-if="!hasError && renderedHtml"
    :class="[display ? 't-math-block--display' : 't-math-block--inline', props.class]"
    v-html="renderedHtml"
  />
  <code
    v-else
    class="t-math-block__fallback"
    :class="props.class"
  >{{ props.expression }}</code>
</template>

<style scoped>
.t-math-block--display {
  display: block;
  text-align: center;
  margin: 1rem 0;
}
.t-math-block--inline { display: inline; }
.t-math-block__fallback {
  font-size: var(--tnzi-ai-font-size-md);
  font-family: monospace;
  color: var(--tnzi-ai-text-secondary);
}
</style>
