<script setup lang="ts">
/**
 * TNotice - a line of context inside a page or dialog: what is about to
 * happen, or why something cannot.
 *
 * Tinted with its tone (the tone's 12% wash), an icon of the tone before the
 * words. `error` is announced (`role="alert"`); the other tones are read in
 * place. `size` sets its type and padding by the scope it sits in (`tiny` and
 * `sm` 12px for a dense panel, `md` 13px, the default, `lg` 14px); without
 * one it is `md` whatever its scope, since a notice is read, not clicked. The
 * `Notice` theme block sets its font size and corner for a whole scope.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import type { ControlSize } from '../../headless/control-config'

const props = withDefaults(defineProps<{ tone?: 'info' | 'warning' | 'error' | 'success'; size?: ControlSize }>(), {
  tone: 'info',
  size: 'md',
})

const ICONS = {
  info: 'lucide:info',
  warning: 'lucide:triangle-alert',
  error: 'lucide:circle-alert',
  success: 'lucide:circle-check',
} as const

const icon = computed(() => ICONS[props.tone])
</script>

<template>
  <div class="t-notice" :data-size="size" :class="`t-notice--${tone}`" :role="tone === 'error' ? 'alert' : undefined">
    <Icon :icon="icon" class="t-notice__icon" aria-hidden="true" />
    <div class="t-notice__body"><slot /></div>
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
.t-notice--error {
  background: var(--tnzi-ai-danger-soft);
}
.t-notice--error .t-notice__icon {
  color: var(--tnzi-ai-danger);
}
.t-notice--success {
  background: var(--tnzi-ai-success-soft);
}
.t-notice--success .t-notice__icon {
  color: var(--tnzi-ai-success);
}
</style>
