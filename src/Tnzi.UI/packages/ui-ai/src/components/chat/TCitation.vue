<script setup lang="ts">
/**
 * @experimental
 * TCitation - Single citation card for source/reference rendering.
 *
 * Displays a citation as a small surface-bg card with optional icon,
 * a strong title and a snippet preview. Use inside a `TCitationList`
 * (or any vertical stack) below an assistant message to surface the
 * sources backing the answer.
 *
 * The default slot can replace the body entirely if consumers need a
 * richer layout (multi-line snippet, link previews, etc.).
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { safeLinkHref } from '@tnzi/core/utils'

const props = withDefaults(
  defineProps<{
    /** Citation title - typically the document name or page title. */
    title: string
    /** Snippet excerpted from the source. */
    snippet?: string
    /** Optional lucide icon. Defaults to `lucide:bookmark`. */
    icon?: string
    /**
     * When set, makes the whole card a clickable link. A URL `safeLinkHref`
     * refuses (`javascript:` and the like) leaves the card a plain block.
     */
    href?: string
  }>(),
  {
    snippet: '',
    icon: 'lucide:bookmark',
    href: '',
  },
)

const link = computed(() => safeLinkHref(props.href))
</script>

<template>
  <component
    :is="link ? 'a' : 'div'"
    class="t-citation"
    :href="link"
    :target="link ? '_blank' : undefined"
    :rel="link ? 'noopener noreferrer' : undefined"
  >
    <Icon :icon="icon" class="t-citation__icon" />
    <div class="t-citation__body">
      <slot>
        <strong class="t-citation__title">{{ title }}</strong>
        <span v-if="snippet" class="t-citation__snippet">{{ snippet }}</span>
      </slot>
    </div>
  </component>
</template>

<style scoped>
.t-citation {
  display: flex;
  gap: 10px;
  padding: 10px 12px;
  background: var(--tnzi-ai-fill-secondary);
  border: none;
  border-radius: var(--tnzi-ai-control-radius-lg);
  text-decoration: none;
  color: inherit;
  transition: background 150ms cubic-bezier(0.4, 0, 0.2, 1);
}
a.t-citation:hover {
  background: var(--tnzi-ai-hover, rgba(55, 53, 47, 0.04));
}
.t-citation__icon {
  color: var(--tnzi-ai-text-secondary, #6a6a6a);
  font-size: var(--tnzi-ai-control-icon-size-sm);
  margin-top: 1px;
  flex-shrink: 0;
}
.t-citation__body {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.t-citation__title {
  font-size: var(--tnzi-ai-chat-font-size-label);
  font-weight: 500;
  color: var(--tnzi-ai-text, #1a1a1a);
}
.t-citation__snippet {
  font-size: var(--tnzi-ai-chat-font-size-caption);
  color: var(--tnzi-ai-text-secondary, #6a6a6a);
}
</style>
