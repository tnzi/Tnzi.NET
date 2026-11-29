<script setup lang="ts">
/**
 * TTag - a short status word beside a name ("Online", "High risk", "Paused").
 *
 * A pill tinted with its tone (the tone's 12% wash), the words in the tone's
 * text colour (`accent` uses the accent as text, so a light brand colour still
 * reads). `dot` puts a dot of the tone before the words. Read-only: a pill to
 * click or toggle is a different control. It never shrinks in a row: the name
 * beside it gives way, not the tag.
 *
 * `size` names the row it sits in, not its own height: `tiny` 18, `sm` 22
 * (the default, beside 28px controls), `md` 24, `lg` 28. The heights are the
 * `Tag` theme block's (`heightSm` ...); without a size it takes its scope's.
 */
import { useControlSize, type ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    tone?: 'neutral' | 'accent' | 'success' | 'warning' | 'danger' | 'info'
    dot?: boolean
    size?: ControlSize
  }>(),
  { tone: 'neutral', dot: false, size: undefined },
)

const resolvedSize = useControlSize(() => props.size)
</script>

<template>
  <span class="t-tag" :data-size="resolvedSize" :class="[`t-tag--${tone}`, { 't-tag--dot': dot }]">
    <span v-if="dot" class="t-tag__dot" aria-hidden="true" />
    <slot />
  </span>
</template>

<style scoped>
.t-tag {
  --t-tag-text: var(--tnzi-ai-neutral-text);
  --t-tag-wash: var(--tnzi-ai-neutral-soft);
  --t-tag-solid: var(--tnzi-ai-neutral);
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  gap: 5px;
  height: var(--_tag-h);
  padding: 0 8px;
  border-radius: var(--tnzi-ai-tag-radius, var(--tnzi-ai-radius-pill));
  background: var(--t-tag-wash);
  color: var(--t-tag-text);
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: var(--tnzi-ai-font-weight-badge);
  line-height: 1;
  white-space: nowrap;
}
.t-tag[data-size='tiny'] {
  --_tag-h: var(--tnzi-ai-tag-height-tiny, 18px);
  gap: 4px;
  padding: 0 6px;
  font-size: var(--tnzi-ai-font-size-2xs);
}
.t-tag[data-size='sm'] {
  --_tag-h: var(--tnzi-ai-tag-height-sm, 22px);
}
.t-tag[data-size='md'] {
  --_tag-h: var(--tnzi-ai-tag-height-md, 24px);
}
.t-tag[data-size='lg'] {
  --_tag-h: var(--tnzi-ai-tag-height-lg, 28px);
  padding: 0 10px;
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-tag--dot {
  padding-left: 7px;
}
.t-tag[data-size='tiny'].t-tag--dot {
  padding-left: 5px;
}
.t-tag__dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--t-tag-solid);
}
.t-tag[data-size='tiny'] .t-tag__dot {
  width: 5px;
  height: 5px;
}
.t-tag--accent {
  --t-tag-text: var(--tnzi-ai-accent-text);
  --t-tag-wash: var(--tnzi-ai-accent-soft);
  --t-tag-solid: var(--tnzi-ai-accent);
}
.t-tag--success {
  --t-tag-text: var(--tnzi-ai-success-text);
  --t-tag-wash: var(--tnzi-ai-success-soft);
  --t-tag-solid: var(--tnzi-ai-success);
}
.t-tag--warning {
  --t-tag-text: var(--tnzi-ai-warning-text);
  --t-tag-wash: var(--tnzi-ai-warning-soft);
  --t-tag-solid: var(--tnzi-ai-warning);
}
.t-tag--danger {
  --t-tag-text: var(--tnzi-ai-danger-text);
  --t-tag-wash: var(--tnzi-ai-danger-soft);
  --t-tag-solid: var(--tnzi-ai-danger);
}
.t-tag--info {
  --t-tag-text: var(--tnzi-ai-info-text);
  --t-tag-wash: var(--tnzi-ai-info-soft);
  --t-tag-solid: var(--tnzi-ai-info);
}
</style>
