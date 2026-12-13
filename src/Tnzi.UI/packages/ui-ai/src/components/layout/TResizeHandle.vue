<script setup lang="ts">
/**
 * TResizeHandle - the strip between two panes that changes the size of one of
 * them: a mail list beside its reading pane, a file tree beside an editor.
 *
 * `v-model` is the size (px) of the pane it resizes, kept within `min` and
 * `max`. `edge` says where the handle sits on that pane: `end` (its right edge,
 * or bottom with `orientation="horizontal"`; the default) or `start` (its left
 * or top edge), which decides which way of the pointer's travel grows it
 * (`resize-handle.ts`). The page lays the handle out between the panes and
 * keeps the size (in the address, in storage); it only reports.
 *
 * A separator the keyboard can move: focused, the arrows move it 16px (64 with
 * Shift), Home and End go to the ends. `label` names it ("Resize the list").
 * The strip is 8px wide for the pointer and shows a line while hovered,
 * focused or dragged. `resize-end` fires when a drag or a key press is done,
 * the moment to save the size.
 */
import { computed, onBeforeUnmount, ref } from 'vue'
import { sizeFromDrag, sizeFromKey, type ResizeDirection } from './resize-handle'
import { useControlsText } from '../controls/controls-text'

const props = withDefaults(
  defineProps<{
    min?: number
    max?: number
    /** Where the handle is on the pane it resizes: `end` (right / bottom) or `start` (left / top). */
    edge?: 'start' | 'end'
    /** `vertical` is a column divider (resizes a width), `horizontal` a row divider (a height). */
    orientation?: 'vertical' | 'horizontal'
    label?: string
    disabled?: boolean
  }>(),
  { min: 160, max: 800, edge: 'end', orientation: 'vertical', label: '', disabled: false },
)

const size = defineModel<number>({ required: true })
const emit = defineEmits<{ 'resize-end': [size: number] }>()

const words = useControlsText()
const direction = computed<ResizeDirection>(() => (props.edge === 'end' ? 1 : -1))
const range = computed(() => ({ min: props.min, max: props.max }))
const dragging = ref(false)
let startPointer = 0
let startSize = 0

function pointerAt(event: PointerEvent): number {
  return props.orientation === 'vertical' ? event.clientX : event.clientY
}

function onPointerDown(event: PointerEvent): void {
  if (props.disabled || event.button > 0) return
  event.preventDefault()
  startPointer = pointerAt(event)
  startSize = size.value
  dragging.value = true
  window.addEventListener('pointermove', onPointerMove)
  window.addEventListener('pointerup', stopDrag)
  window.addEventListener('pointercancel', stopDrag)
  document.body.style.cursor = props.orientation === 'vertical' ? 'col-resize' : 'row-resize'
  document.body.style.userSelect = 'none'
}

function onPointerMove(event: PointerEvent): void {
  const next = sizeFromDrag(startSize, pointerAt(event) - startPointer, direction.value, range.value)
  if (next !== size.value) size.value = next
}

function stopDrag(): void {
  if (!dragging.value) return
  dragging.value = false
  window.removeEventListener('pointermove', onPointerMove)
  window.removeEventListener('pointerup', stopDrag)
  window.removeEventListener('pointercancel', stopDrag)
  document.body.style.cursor = ''
  document.body.style.userSelect = ''
  emit('resize-end', size.value)
}

function onKeydown(event: KeyboardEvent): void {
  if (props.disabled) return
  const next = sizeFromKey(event.key, size.value, {
    direction: direction.value,
    orientation: props.orientation,
    shift: event.shiftKey,
    ...range.value,
  })
  if (next === null) return
  event.preventDefault()
  if (next !== size.value) size.value = next
  emit('resize-end', next)
}

onBeforeUnmount(stopDrag)
</script>

<template>
  <div
    class="t-resize-handle"
    :class="[`t-resize-handle--${orientation}`, { 'is-dragging': dragging, 'is-disabled': disabled }]"
    role="separator"
    :aria-orientation="orientation"
    :tabindex="disabled ? undefined : 0"
    :aria-label="label || words.resizePane"
    :aria-valuenow="size"
    :aria-valuemin="min"
    :aria-valuemax="max"
    :aria-disabled="disabled || undefined"
    data-resize-handle
    @pointerdown="onPointerDown"
    @keydown="onKeydown"
  >
    <span class="t-resize-handle__line" aria-hidden="true" />
  </div>
</template>

<style scoped>
.t-resize-handle {
  position: relative;
  display: flex;
  flex: none;
  align-items: center;
  justify-content: center;
  z-index: 1;
  outline: none;
  touch-action: none;
}
.t-resize-handle--vertical {
  width: 8px;
  margin: 0 -4px;
  align-self: stretch;
  cursor: col-resize;
}
.t-resize-handle--horizontal {
  height: 8px;
  margin: -4px 0;
  cursor: row-resize;
}
.t-resize-handle.is-disabled {
  cursor: default;
}
.t-resize-handle__line {
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-border-strong);
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-resize-handle--vertical .t-resize-handle__line {
  width: 3px;
  height: 100%;
  max-height: 100%;
}
.t-resize-handle--horizontal .t-resize-handle__line {
  width: 100%;
  height: 3px;
}
.t-resize-handle:not(.is-disabled):hover .t-resize-handle__line,
.t-resize-handle.is-dragging .t-resize-handle__line,
.t-resize-handle:focus-visible .t-resize-handle__line {
  opacity: 1;
}
.t-resize-handle:focus-visible .t-resize-handle__line {
  background: var(--tnzi-ai-accent);
}
</style>
