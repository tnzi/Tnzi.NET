<script setup lang="ts">
/**
 * TDescriptions - labels and their values: the facts about one thing (a
 * project's owner, created, size; an invoice's number, date, total).
 *
 * `items` are `{ label, value, key?, span?, mono? }`; `#value` draws a value of
 * its own (`{ item }`: a tag, a link, a relative time). `columns` (default 1)
 * puts pairs side by side, and drops to one column when the list is narrower
 * than 480px. `layout="horizontal"` (default) puts the label beside its value
 * in a fixed-width label column; `vertical` puts it above, for wide grids of
 * short facts. An empty value shows as "-".
 *
 * `size` follows the row it sits in: `tiny` / `sm` read at 13px, `md` / `lg`
 * at 14px, the labels a step smaller and in the secondary colour.
 */
import { computed } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'

export interface DescriptionItem {
  label: string
  value?: string | number | null
  key?: string
  /** How many columns the pair takes (a long value). */
  span?: number
  /** A value read as code (an id, a path). */
  mono?: boolean
}

const props = withDefaults(
  defineProps<{
    items: readonly DescriptionItem[]
    columns?: number
    layout?: 'horizontal' | 'vertical'
    /** Width of the label column in the horizontal layout. */
    labelWidth?: number | string
    size?: ControlSize
  }>(),
  { columns: 1, layout: 'horizontal', labelWidth: 120, size: undefined },
)

defineSlots<{ value?: (props: { item: DescriptionItem }) => unknown }>()

const resolvedSize = useControlSize(() => props.size)
const style = computed(() => ({
  '--t-desc-columns': String(Math.max(1, Math.floor(props.columns))),
  '--t-desc-label': typeof props.labelWidth === 'number' ? `${props.labelWidth}px` : props.labelWidth,
}))
const keyOf = (item: DescriptionItem, i: number) => item.key ?? `${i}:${item.label}`
const empty = (value: DescriptionItem['value']) => value === undefined || value === null || value === ''
</script>

<template>
  <div class="t-descriptions-wrap">
    <dl class="t-descriptions" :class="`t-descriptions--${layout}`" :data-size="resolvedSize" :style="style" data-descriptions>
      <div
        v-for="(item, i) in items"
        :key="keyOf(item, i)"
        class="t-descriptions__pair"
        :style="item.span && item.span > 1 ? { gridColumn: `span min(${item.span}, var(--t-desc-columns))` } : undefined"
      >
        <dt class="t-descriptions__label">{{ item.label }}</dt>
        <dd class="t-descriptions__value" :class="{ 'is-mono': item.mono, 'is-empty': empty(item.value) && !$slots.value }">
          <slot name="value" :item="item">{{ empty(item.value) ? '-' : item.value }}</slot>
        </dd>
      </div>
    </dl>
  </div>
</template>

<style scoped>
.t-descriptions-wrap {
  container-type: inline-size;
}
.t-descriptions {
  --_desc-fs: var(--tnzi-ai-font-size-sm);
  --_desc-label-fs: var(--tnzi-ai-font-size-xs);
  display: grid;
  grid-template-columns: repeat(var(--t-desc-columns), minmax(0, 1fr));
  gap: var(--tnzi-ai-gap-sm) var(--tnzi-ai-gap-xl);
  margin: 0;
  font-size: var(--_desc-fs);
  line-height: 1.5;
}
.t-descriptions[data-size='md'],
.t-descriptions[data-size='lg'] {
  --_desc-fs: var(--tnzi-ai-font-size-md);
  --_desc-label-fs: var(--tnzi-ai-font-size-sm);
  row-gap: var(--tnzi-ai-gap-md);
}
.t-descriptions__pair {
  display: grid;
  min-width: 0;
}
.t-descriptions--horizontal .t-descriptions__pair {
  grid-template-columns: var(--t-desc-label) minmax(0, 1fr);
  column-gap: var(--tnzi-ai-gap-md);
  align-items: baseline;
}
.t-descriptions--vertical .t-descriptions__pair {
  row-gap: var(--tnzi-ai-space-3xs);
}
.t-descriptions__label {
  min-width: 0;
  overflow: hidden;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--_desc-label-fs);
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-descriptions__value {
  min-width: 0;
  margin: 0;
  color: var(--tnzi-ai-text);
  overflow-wrap: anywhere;
}
.t-descriptions__value.is-mono {
  font-family: var(--tnzi-ai-font-mono);
  font-size: var(--tnzi-ai-type-code-size);
}
.t-descriptions__value.is-empty {
  color: var(--tnzi-ai-text-tertiary);
}
@container (max-width: 480px) {
  .t-descriptions {
    grid-template-columns: minmax(0, 1fr);
  }
  .t-descriptions__pair {
    grid-column: auto !important;
  }
}
</style>
