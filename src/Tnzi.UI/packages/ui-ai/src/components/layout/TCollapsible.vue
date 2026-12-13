<script setup lang="ts">
/**
 * @experimental
 * TCollapsible - a block of content under a heading that opens and closes it,
 * with a chevron (the page's `<details>`): a form's "Advanced settings", a
 * build page's "Build output", a long log or a generated file shown on demand.
 *
 *   <TCollapsible title="Advanced settings">
 *     <TSettingRow ... />
 *   </TCollapsible>
 *
 *   <TCollapsible v-model:open="outputOpen" title="Build output" variant="card">
 *     <template #end><TIconButton icon="lucide:copy" label="Copy" size="tiny" /></template>
 *     <pre>{{ log }}</pre>
 *   </TCollapsible>
 *
 * - Closed by default; `defaultOpen` starts it open, `v-model:open` lets the
 *   page hold it (keep it in the address, open it on an error).
 * - The heading is one button (`aria-expanded`, `aria-controls`); the content is
 *   a region named by it. `headingLevel` wraps the button in a heading of that
 *   level, for a block that is a section of the page.
 * - `#end` sits at the end of the heading row, outside the button: a count, a
 *   status tag, a copy button. `#title` replaces the title text.
 * - The content is rendered the first time it opens and kept after (closed it
 *   is hidden, so a form inside keeps what was typed); `eager` renders it from
 *   the start.
 * - `variant`: `plain` (default) is a heading line in the flow of a form or a
 *   page; `card` puts heading and content in a bordered box, for output or a
 *   file that should read as one object.
 * - `size`: unset, the heading is the body's text size at the control height
 *   (a block of a form or a page). A tier (`tiny`, `sm`, `md`, `lg`) gives it
 *   that tier's text, icon and height, like a `TButton` of the tier.
 *   `inherit` takes the text size and colour of what it sits in, at its line
 *   height, with the chevron scaled to it: "Details" inside a dense row or a
 *   step's caption.
 * - `anchor` names it for a settings search (`TSettingsDialog.reveal`): it opens
 *   when a reveal asks for it, or when a row inside it is revealed.
 */
import { computed, ref, useId, watch } from 'vue'
import { Icon } from '@iconify/vue'
import type { ControlSize } from '../../headless/control-config'
import { useSettingsRevealOpen } from '../../headless/settings-reveal'

const props = withDefaults(
  defineProps<{
    title?: string
    /** `v-model:open`; unset leaves it to the component (`defaultOpen` first). */
    open?: boolean
    defaultOpen?: boolean
    variant?: 'plain' | 'card'
    /** Wrap the heading button in a heading of this level (2 to 6). */
    headingLevel?: 2 | 3 | 4 | 5 | 6
    /** Render the content before the first open. */
    eager?: boolean
    disabled?: boolean
    /** A size tier for the heading, or `inherit` to follow the surrounding text. */
    size?: ControlSize | 'inherit'
    /** Its anchor for a settings search: a reveal of it, or of a row inside it, opens it. */
    anchor?: string
  }>(),
  { anchor: undefined, title: '', open: undefined, defaultOpen: false, variant: 'plain', headingLevel: undefined, eager: false, disabled: false, size: undefined },
)

const emit = defineEmits<{ 'update:open': [open: boolean] }>()

defineSlots<{
  default?: () => unknown
  title?: () => unknown
  end?: () => unknown
}>()

const inner = ref(props.open ?? props.defaultOpen)
watch(
  () => props.open,
  (next) => {
    if (next !== undefined) inner.value = next
  },
)
const isOpen = computed(() => props.open ?? inner.value)
/* Rendered from the first open on (or from the start with `eager`). */
const rendered = ref(props.eager || isOpen.value)
watch(isOpen, (next) => {
  if (next) rendered.value = true
})

function toggle(): void {
  if (props.disabled) return
  const next = !isOpen.value
  inner.value = next
  emit('update:open', next)
}

function openForReveal(): void {
  if (isOpen.value || props.disabled) return
  inner.value = true
  emit('update:open', true)
}
const rootEl = ref<HTMLElement | null>(null)
useSettingsRevealOpen(rootEl, () => props.anchor, openForReveal)

const uid = useId()
const buttonId = `t-collapsible-${uid}-button`
const regionId = `t-collapsible-${uid}-region`
</script>

<template>
  <div
    ref="rootEl"
    :data-setting-anchor="anchor"
    class="t-collapsible"
    :class="[
      `t-collapsible--${variant}`,
      {
        'is-open': isOpen,
        'is-disabled': disabled,
        't-sized t-collapsible--sized': size !== undefined && size !== 'inherit',
        't-collapsible--inherit': size === 'inherit',
      },
    ]"
    :data-size="size !== undefined && size !== 'inherit' ? size : undefined"
    data-collapsible
  >
    <div class="t-collapsible__head">
      <component
        :is="headingLevel ? `h${headingLevel}` : 'div'"
        class="t-collapsible__heading"
      >
        <button
          :id="buttonId"
          type="button"
          class="t-collapsible__toggle"
          :aria-expanded="isOpen"
          :aria-controls="regionId"
          :disabled="disabled"
          data-collapsible-toggle
          @click="toggle"
        >
          <Icon icon="lucide:chevron-right" class="t-collapsible__chevron" aria-hidden="true" />
          <span class="t-collapsible__title"><slot name="title">{{ title }}</slot></span>
        </button>
      </component>
      <div v-if="$slots.end" class="t-collapsible__end"><slot name="end" /></div>
    </div>
    <div
      v-if="rendered"
      v-show="isOpen"
      :id="regionId"
      class="t-collapsible__body"
      role="region"
      :aria-labelledby="buttonId"
      data-collapsible-body
    >
      <slot />
    </div>
  </div>
</template>

<style scoped>
.t-collapsible {
  min-width: 0;
}
.t-collapsible__head {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  min-height: var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm));
}
.t-collapsible__heading {
  flex: 1;
  min-width: 0;
  margin: 0;
  font: inherit;
}
.t-collapsible__toggle {
  display: inline-flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  max-width: 100%;
  min-height: var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm));
  padding: 0 var(--tnzi-ai-pad-xs) 0 0;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: none;
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 500;
  text-align: left;
  cursor: pointer;
}
.t-collapsible__toggle:hover:not(:disabled) .t-collapsible__chevron {
  color: var(--tnzi-ai-text);
}
.t-collapsible__toggle:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-collapsible__toggle:disabled {
  cursor: default;
  opacity: var(--tnzi-ai-disabled-opacity);
}
.t-collapsible__chevron {
  flex: none;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-control-icon-size-sm);
  transition: transform var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-collapsible.is-open .t-collapsible__chevron {
  transform: rotate(90deg);
}
@media (prefers-reduced-motion: reduce) {
  .t-collapsible__chevron {
    transition: none;
  }
}
.t-collapsible__title {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-collapsible__end {
  display: flex;
  flex: none;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
}
.t-collapsible__body {
  min-width: 0;
  padding-top: var(--tnzi-ai-space-xs, 4px);
}

/* A size tier: the tier's height, text, icon and gap (controls.css, `.t-sized`). */
.t-collapsible--sized .t-collapsible__head,
.t-collapsible--sized .t-collapsible__toggle {
  min-height: var(--_h);
}
.t-collapsible--sized .t-collapsible__toggle {
  gap: var(--_gap);
  font-size: var(--_fs);
}
.t-collapsible--sized .t-collapsible__chevron {
  font-size: var(--_icon);
}
/* The surrounding text's size: no control height, the chevron scaled to the
   text, the content one small step under the heading. */
.t-collapsible--inherit .t-collapsible__head,
.t-collapsible--inherit .t-collapsible__toggle {
  min-height: 0;
}
.t-collapsible--inherit .t-collapsible__toggle {
  gap: 0.25em;
  color: inherit;
  font-size: inherit;
  line-height: inherit;
}
.t-collapsible--inherit .t-collapsible__chevron {
  color: inherit;
  font-size: 1em;
}
.t-collapsible--inherit .t-collapsible__body {
  padding-top: 0.25em;
}

/* A bordered box: the heading row and the content inside, a hairline between. */
.t-collapsible--card {
  border-radius: var(--tnzi-ai-card-radius, var(--tnzi-ai-radius-surface));
  box-shadow: inset 0 0 0 var(--tnzi-ai-border-width) var(--tnzi-ai-border);
  background: var(--tnzi-ai-surface);
}
.t-collapsible--card .t-collapsible__head {
  padding: var(--tnzi-ai-space-2xs, 2px) var(--tnzi-ai-pad-sm, 8px) var(--tnzi-ai-space-2xs, 2px) var(--tnzi-ai-pad-md, 12px);
}
.t-collapsible--card .t-collapsible__body {
  padding: var(--tnzi-ai-pad-md, 12px);
  border-top: var(--tnzi-ai-border-width) solid var(--tnzi-ai-border);
}
</style>
