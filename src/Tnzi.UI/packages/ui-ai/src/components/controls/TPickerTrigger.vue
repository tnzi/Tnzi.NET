<script setup lang="ts">
/**
 * @experimental
 * TPickerTrigger - the quiet button that shows a current choice and opens its
 * menu: an icon, the chosen thing's name and a down chevron, at the control
 * height, without a border until the pointer is on it. It is the model
 * picker's trigger ("Opus 5.5 · High" in the composer), for the other choices
 * that sit beside it: a project, a branch, a workspace above a prompt box.
 *
 * Only the button: put it in a menu's trigger slot and give the menu its
 * content.
 *
 *   <TDropdownMenu>
 *     <template #trigger="{ toggle, attrs }">
 *       <TPickerTrigger v-bind="attrs" label="Project" :text="project.name" icon="lucide:folder" @click="toggle" />
 *     </template>
 *     ...
 *   </TDropdownMenu>
 *
 * `label` says what is picked ("Project"); with `text` the button's
 * accessible name is "Project: Tnzi.NET", and with no choice yet it shows
 * `placeholder` (or the label) in the quieter colour. A long name is cut with
 * an ellipsis at `maxWidth`. Attributes and listeners go on the button.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'

const props = withDefaults(
  defineProps<{
    /** What is picked ("Project", "Branch"): the accessible name's start. */
    label: string
    /** The current choice's name; empty when nothing is chosen. */
    text?: string
    /** Shown when `text` is empty; the label by default. */
    placeholder?: string
    /** An Iconify name before the text. */
    icon?: string
    disabled?: boolean
    /** The widest the button grows (number = px). */
    maxWidth?: number | string
  }>(),
  { text: '', placeholder: undefined, icon: undefined, disabled: false, maxWidth: 220 },
)

const shown = computed(() => props.text || props.placeholder || props.label)
const name = computed(() => (props.text ? `${props.label}: ${props.text}` : shown.value))
const maxWidthStyle = computed(() => ({ maxWidth: typeof props.maxWidth === 'number' ? `${props.maxWidth}px` : props.maxWidth }))
</script>

<template>
  <button
    type="button"
    class="t-picker-trigger"
    :class="{ 'is-empty': !text }"
    :style="maxWidthStyle"
    :disabled="disabled"
    :aria-label="name"
    data-picker-trigger
  >
    <Icon v-if="icon" :icon="icon" class="t-picker-trigger__icon" aria-hidden="true" />
    <span class="t-picker-trigger__text"><slot>{{ shown }}</slot></span>
    <Icon icon="lucide:chevron-down" class="t-picker-trigger__chevron" aria-hidden="true" />
  </button>
</template>

<style scoped>
.t-picker-trigger {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
  height: 32px;
  padding: 0 8px 0 10px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font-family: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  cursor: pointer;
}
.t-picker-trigger:hover:not(:disabled) {
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text);
}
.t-picker-trigger:disabled {
  cursor: default;
  opacity: 0.6;
}
.t-picker-trigger.is-empty .t-picker-trigger__text {
  color: var(--tnzi-ai-text-tertiary);
}
.t-picker-trigger__icon {
  flex-shrink: 0;
  width: 16px;
  height: 16px;
  margin-right: 2px;
}
.t-picker-trigger__text {
  display: block;
  min-width: 0;
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.t-picker-trigger__chevron {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
}
</style>
