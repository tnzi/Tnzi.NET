<script setup lang="ts">
/**
 * TFileChip - one file as a small block: an icon for its kind, the name (cut in
 * the middle, so "quarterly-report-final.pdf" keeps its extension), and its
 * size. For an attachment in a composer, a file in a message, a file field.
 *
 * While it moves (`status="uploading"` / `"downloading"` with `progress`
 * 0..100) the size gives way to the percentage and a thin bar fills along the
 * bottom; `status="error"` says it failed in the danger colour; `done` (or no
 * status) shows the size. `removable` adds a remove button (`remove`);
 * `clickable` (emits `open`) or `href` (a download link) makes the chip a target.
 *
 * Assistive technology reads the whole name ("summary.md", not the two halves
 * the middle cut draws): a target chip is named by it, with the size or the
 * transfer as its description; a plain chip reads the name, then the size.
 *
 * `size` is a tier: the chip's height (`tiny` 22 ... `lg` 40; its scope's when unset).
 */
import { computed, useId } from 'vue'
import { Icon } from '@iconify/vue'
import { fileIconForName } from '../../utils/file-icon'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { fillText, useControlsText } from './controls-text'
import { formatFileSize } from './file-size'

const props = withDefaults(
  defineProps<{
    name: string
    /** The file's size in bytes. */
    bytes?: number | null
    /** Overrides the icon worked out from the name. */
    icon?: string
    status?: 'idle' | 'uploading' | 'downloading' | 'done' | 'error'
    /** How far along an upload or download is, 0..100. */
    progress?: number | null
    /** Why it failed, read beside the name. */
    error?: string
    removable?: boolean
    clickable?: boolean
    href?: string
    /** The download name for an `href`. */
    download?: string | boolean
    size?: ControlSize
  }>(),
  {
    bytes: null,
    icon: '',
    status: 'idle',
    progress: null,
    error: '',
    removable: false,
    clickable: false,
    href: undefined,
    download: undefined,
    size: undefined,
  },
)

const emit = defineEmits<{ remove: []; open: [] }>()

const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)

const moving = computed(() => props.status === 'uploading' || props.status === 'downloading')
const percent = computed(() => Math.round(Math.min(100, Math.max(0, props.progress ?? 0))))
const element = computed(() => (props.href ? 'a' : props.clickable ? 'button' : 'span'))
const iconName = computed(() => props.icon || fileIconForName(props.name))
const metaId = `t-file-chip-meta-${useId()}`

/* The middle of a long name gives way; its start and its extension stay. */
const nameParts = computed(() => {
  const dot = props.name.lastIndexOf('.')
  const cut = dot > 0 && props.name.length - dot <= 8 ? dot : Math.max(0, props.name.length - 6)
  return { start: props.name.slice(0, cut), end: props.name.slice(cut) }
})

const meta = computed(() => {
  if (props.status === 'error') return props.error || words.value.transferFailed
  if (moving.value) return fillText(props.status === 'uploading' ? words.value.uploading : words.value.downloading, { percent: percent.value })
  return formatFileSize(props.bytes)
})
</script>

<template>
  <span
    class="t-file-chip t-sized"
    :data-size="resolvedSize"
    :class="{ 'is-error': status === 'error', 'is-moving': moving }"
    data-file-chip
  >
    <component
      :is="element"
      :href="href"
      :download="href ? download : undefined"
      :type="element === 'button' ? 'button' : undefined"
      class="t-file-chip__main"
      :class="{ 'is-interactive': element !== 'span' }"
      :title="name"
      :aria-label="element !== 'span' ? name : undefined"
      :aria-describedby="element !== 'span' && meta ? metaId : undefined"
      @click="clickable && emit('open')"
    >
      <Icon :icon="status === 'error' ? 'lucide:circle-alert' : iconName" class="t-file-chip__icon" aria-hidden="true" />
      <span class="t-file-chip__name">
        <span class="t-file-chip__start" aria-hidden="true">{{ nameParts.start }}</span><span class="t-file-chip__end" aria-hidden="true">{{ nameParts.end }}</span>
        <span class="sr-only">{{ name }}</span>
      </span>
      <span v-if="meta" :id="metaId" class="t-file-chip__meta" :aria-live="moving ? 'polite' : undefined">{{ meta }}</span>
    </component>
    <button
      v-if="removable"
      type="button"
      class="t-file-chip__remove"
      :aria-label="fillText(words.removeItem, { name })"
      data-file-chip-remove
      @click="emit('remove')"
    >
      <Icon icon="lucide:x" aria-hidden="true" />
    </button>
    <span
      v-if="moving"
      class="t-file-chip__bar"
      role="progressbar"
      :aria-valuenow="percent"
      aria-valuemin="0"
      aria-valuemax="100"
      :aria-label="name"
    >
      <span class="t-file-chip__fill" :style="{ width: `${percent}%` }" />
    </span>
  </span>
</template>

<style scoped>
.t-file-chip {
  position: relative;
  display: inline-flex;
  align-items: center;
  max-width: 100%;
  height: var(--_h);
  overflow: hidden;
  border-radius: var(--_radius);
  background: var(--tnzi-ai-surface-muted);
  color: var(--tnzi-ai-text);
  font-size: var(--_fs);
  vertical-align: middle;
}
.t-file-chip__main {
  display: inline-flex;
  align-items: center;
  gap: var(--_gap);
  min-width: 0;
  height: 100%;
  padding: 0 var(--_px);
  border: none;
  border-radius: inherit;
  background: none;
  color: inherit;
  font: inherit;
  text-decoration: none;
}
.t-file-chip__main.is-interactive {
  cursor: pointer;
}
.t-file-chip__main.is-interactive:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-file-chip__main:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset-inset);
}
.t-file-chip__icon {
  flex: none;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--_icon);
}
.t-file-chip.is-error .t-file-chip__icon,
.t-file-chip.is-error .t-file-chip__meta {
  color: var(--tnzi-ai-danger-text);
}
.t-file-chip__name {
  display: flex;
  min-width: 0;
  white-space: nowrap;
}
.t-file-chip__start {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
}
.t-file-chip__end {
  flex: none;
}
.t-file-chip__meta {
  flex: none;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
  font-variant-numeric: tabular-nums;
}
.t-file-chip__remove {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: calc(var(--_h) - 6px);
  height: calc(var(--_h) - 6px);
  margin-right: 3px;
  margin-left: calc(-1 * var(--tnzi-ai-space-2xs));
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-inner);
  background: none;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--_icon);
  cursor: pointer;
}
.t-file-chip__remove:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-file-chip__remove:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset-inset);
}
/* The transfer's progress, along the bottom edge. */
.t-file-chip__bar {
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  height: 2px;
  background: var(--tnzi-ai-fill-secondary);
}
.t-file-chip__fill {
  display: block;
  height: 100%;
  background: var(--tnzi-ai-accent);
  transition: width var(--tnzi-ai-duration-base) var(--tnzi-ai-easing);
}
@media (prefers-reduced-motion: reduce) {
  .t-file-chip__fill {
    transition: none;
  }
}
</style>
