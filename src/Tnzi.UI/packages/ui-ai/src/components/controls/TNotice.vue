<script setup lang="ts">
/**
 * TNotice - a line of context inside a page or dialog: what is about to
 * happen, or why something cannot.
 *
 * Tinted with its tone (the tone's 12% wash), an icon of the tone before the
 * words. `danger` (also spelled `error`, its older name) is announced
 * (`role="alert"`); the other tones are read in place. `#actions` holds one or
 * two buttons at the notice's end (a question the page asks: "Allow" /
 * "Not now"); they move under the words when the notice is narrow. `size` sets its type and padding by the scope it sits in (`tiny` and
 * `sm` 12px for a dense panel, `md` 13px, the default, `lg` 14px); without
 * one it is `md` whatever its scope, since a notice is read, not clicked. The
 * `Notice` theme block sets its font size and corner for a whole scope.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import type { ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    /** `danger` and `error` are the same tone; `danger` is the word `TTag` and `TButton` use. */
    tone?: 'info' | 'warning' | 'danger' | 'error' | 'success'
    size?: ControlSize
  }>(),
  {
    tone: 'info',
    size: 'md',
  },
)

defineSlots<{ default?: () => unknown; actions?: () => unknown }>()

const ICONS = {
  info: 'lucide:info',
  warning: 'lucide:triangle-alert',
  danger: 'lucide:circle-alert',
  success: 'lucide:circle-check',
} as const

const resolvedTone = computed(() => (props.tone === 'error' ? 'danger' : props.tone))
const icon = computed(() => ICONS[resolvedTone.value])
</script>

<template>
  <div
    class="t-notice"
    :data-size="size"
    :data-tone="resolvedTone"
    :class="[`t-notice--${resolvedTone}`, { 't-notice--actions': $slots.actions }]"
    :role="resolvedTone === 'danger' ? 'alert' : undefined"
  >
    <Icon :icon="icon" class="t-notice__icon" aria-hidden="true" />
    <div class="t-notice__body"><slot /></div>
    <div v-if="$slots.actions" class="t-notice__actions"><slot name="actions" /></div>
  </div>
</template>

<style scoped>
.t-notice {
  --_notice-fs: var(--tnzi-ai-font-size-sm);
  display: flex;
  align-items: flex-start;
  gap: 10px;
  padding: 10px 12px;
  border-radius: var(--tnzi-ai-notice-radius, var(--tnzi-ai-radius-surface));
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-notice-font-size, var(--_notice-fs));
  line-height: 1.55;
}
.t-notice[data-size='tiny'],
.t-notice[data-size='sm'] {
  --_notice-fs: var(--tnzi-ai-font-size-xs);
  gap: 8px;
  padding: 8px 10px;
}
.t-notice[data-size='lg'] {
  --_notice-fs: var(--tnzi-ai-font-size-md);
  padding: 12px 14px;
}
.t-notice__icon {
  flex-shrink: 0;
  margin-top: 2px;
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
.t-notice__body {
  flex: 1;
  min-width: 0;
  overflow-wrap: anywhere;
}
/* With actions the notice wraps: the buttons sit at the end of the line, or
   under the words (aligned with them) when there is no room beside. */
.t-notice--actions {
  flex-wrap: wrap;
  align-items: center;
}
.t-notice--actions .t-notice__icon {
  align-self: flex-start;
}
.t-notice--actions .t-notice__body {
  flex: 1 1 14rem;
}
.t-notice__actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs, 6px);
  margin-left: auto;
}
.t-notice--info {
  background: var(--tnzi-ai-info-soft);
}
.t-notice--info .t-notice__icon {
  color: var(--tnzi-ai-info);
}
.t-notice--warning {
  background: var(--tnzi-ai-warning-soft);
}
.t-notice--warning .t-notice__icon {
  color: var(--tnzi-ai-warning);
}
.t-notice--danger {
  background: var(--tnzi-ai-danger-soft);
}
.t-notice--danger .t-notice__icon {
  color: var(--tnzi-ai-danger);
}
.t-notice--success {
  background: var(--tnzi-ai-success-soft);
}
.t-notice--success .t-notice__icon {
  color: var(--tnzi-ai-success);
}
</style>
