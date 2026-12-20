<script setup lang="ts">
/**
 * @experimental
 * TTabStrip - a row of open documents above an editor: one tab per file, the
 * current one marked, each with a close button.
 *
 * - `v-model` is the current tab's id; `close` asks to close one (the page
 *   decides, e.g. asks to save first, and passes the tabs back without it).
 * - A tab's close button shows on the current tab, on hover and on keyboard
 *   focus, and always on a touch screen. A middle click on a tab closes it too.
 * - `dirty` puts a dot where the close button sits (the button takes its place
 *   on hover), and a screen reader hears "Unsaved changes" after the name.
 * - More tabs than fit scroll sideways inside the strip (the wheel scrolls it
 *   too), and the current tab is scrolled into view whenever it changes.
 * - Keys follow the tabs pattern: Left / Right move to the previous / next tab
 *   and open it, Home / End the first / last; Delete closes the focused tab.
 *   Only the current tab is in the Tab order.
 *
 * `closable: false` on the strip (or on a tab) leaves the close buttons out.
 * `title` is a tab's tooltip (a file's full path); `icon` an Iconify name
 * before its label.
 *
 * It draws only the tabs: the panel below is the page's, labelled by the tab
 * (`aria-controls` is `panelId` when given).
 *
 * For a choice between a few views of one panel, use `TSegmented` (with
 * `iconOnly="unselected"` for a narrow panel).
 */
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import { vTooltip } from '../../headless/tooltip'

export interface TabStripTab {
  readonly id: string
  readonly label: string
  readonly icon?: string
  /** Its content has changes not saved: a dot in the close button's place. */
  readonly dirty?: boolean
  /** Overrides the strip's `closable` for this tab. */
  readonly closable?: boolean
  /** Tooltip (a file's full path); the label when unset. */
  readonly title?: string
}

const props = withDefaults(
  defineProps<{
    modelValue: string | null
    tabs: ReadonlyArray<TabStripTab>
    /** Names the strip for screen readers ("Open files"). */
    label: string
    closable?: boolean
    /** The id of the panel the tabs control. */
    panelId?: string
  }>(),
  { closable: true, panelId: undefined },
)

const emit = defineEmits<{
  'update:modelValue': [id: string]
  /** Close a tab (its close button, a middle click, Delete). */
  close: [id: string]
}>()

const t = useAiI18n()
const strip = ref<HTMLElement | null>(null)

const canClose = (tab: TabStripTab) => tab.closable ?? props.closable
const closeName = (tab: TabStripTab) => formatAiMessage(t.value.toolbar.closeTab, { label: tab.label })
/* One tab is in the Tab order: the current one, or the first when none is. */
const tabStop = computed(() =>
  props.tabs.some((tab) => tab.id === props.modelValue) ? props.modelValue : (props.tabs[0]?.id ?? null),
)

function tabEl(id: string): HTMLElement | null {
  return strip.value?.querySelector<HTMLElement>(`[data-tab-id="${CSS.escape(id)}"]`) ?? null
}

/* The current tab in view: scrolled only as far as needed, so a visible tab
   does not move. */
function reveal(): void {
  /* The tab's box in the strip (the button's offset is within its own box). */
  const el = props.modelValue ? (tabEl(props.modelValue)?.parentElement ?? null) : null
  const box = strip.value
  if (!el || !box) return
  const left = el.offsetLeft
  const right = left + el.offsetWidth
  if (left < box.scrollLeft) box.scrollLeft = left
  else if (right > box.scrollLeft + box.clientWidth) box.scrollLeft = right - box.clientWidth
}
onMounted(reveal)
watch(
  () => [props.modelValue, props.tabs.length],
  () => void nextTick(reveal),
)

function choose(id: string, focus: boolean): void {
  if (id !== props.modelValue) emit('update:modelValue', id)
  if (focus) void nextTick(() => tabEl(id)?.focus())
}

function onKeydown(event: KeyboardEvent, index: number): void {
  const tab = props.tabs[index]
  if (!tab) return
  let next: number | null = null
  if (event.key === 'ArrowRight') next = (index + 1) % props.tabs.length
  else if (event.key === 'ArrowLeft') next = (index - 1 + props.tabs.length) % props.tabs.length
  else if (event.key === 'Home') next = 0
  else if (event.key === 'End') next = props.tabs.length - 1
  else if (event.key === 'Delete' && canClose(tab)) {
    event.preventDefault()
    emit('close', tab.id)
    return
  }
  if (next === null) return
  event.preventDefault()
  choose(props.tabs[next]!.id, true)
}

/* Middle click: the browser's auxclick, with its autoscroll stopped on press. */
function onMouseDown(event: MouseEvent): void {
  if (event.button === 1) event.preventDefault()
}
function onAuxClick(event: MouseEvent, tab: TabStripTab): void {
  if (event.button !== 1 || !canClose(tab)) return
  event.preventDefault()
  emit('close', tab.id)
}

/* A vertical wheel scrolls the strip sideways (a mouse has no other way). */
function onWheel(event: WheelEvent): void {
  const box = strip.value
  if (!box || box.scrollWidth <= box.clientWidth || Math.abs(event.deltaX) > Math.abs(event.deltaY)) return
  event.preventDefault()
  box.scrollLeft += event.deltaY
}
</script>

<template>
  <div
    ref="strip"
    class="t-tab-strip t-ai-scroll"
    role="tablist"
    :aria-label="label"
    aria-orientation="horizontal"
    data-tab-strip
    @wheel="onWheel"
  >
    <div
      v-for="(tab, index) in tabs"
      :key="tab.id"
      class="t-tab-strip__tab"
      :class="{ 'is-current': tab.id === modelValue, 'is-dirty': tab.dirty, 'is-closable': canClose(tab) }"
      role="presentation"
    >
      <button
        v-tooltip="tab.title ?? { text: tab.label, whenTruncated: '.t-tab-strip__label' }"
        type="button"
        role="tab"
        class="t-tab-strip__select"
        :aria-selected="tab.id === modelValue"
        :aria-controls="panelId"
        :tabindex="tab.id === tabStop ? 0 : -1"
        :data-tab-id="tab.id"
        @click="choose(tab.id, false)"
        @keydown="onKeydown($event, index)"
        @mousedown="onMouseDown"
        @auxclick="onAuxClick($event, tab)"
      >
        <Icon v-if="tab.icon" :icon="tab.icon" class="t-tab-strip__icon" aria-hidden="true" />
        <span class="t-tab-strip__label">{{ tab.label }}</span>
        <span v-if="tab.dirty" class="sr-only">, {{ t.toolbar.unsavedTab }}</span>
      </button>
      <!-- Out of the Tab order: Delete closes from the keyboard. -->
      <button
        v-if="canClose(tab)"
        type="button"
        class="t-tab-strip__close"
        tabindex="-1"
        :aria-label="closeName(tab)"
        data-tab-close
        @click="emit('close', tab.id)"
      >
        <span v-if="tab.dirty" class="t-tab-strip__dirty" aria-hidden="true" data-tab-dirty />
        <Icon icon="lucide:x" class="t-tab-strip__x" aria-hidden="true" />
      </button>
      <span v-else-if="tab.dirty" class="t-tab-strip__close t-tab-strip__close--static" aria-hidden="true">
        <span class="t-tab-strip__dirty" data-tab-dirty />
      </span>
    </div>
  </div>
</template>

<style scoped>
/* The strip scrolls sideways inside itself; the tabs never wrap or shrink
   below their label's start. */
.t-tab-strip {
  --t-tab-strip-height: 36px;
  position: relative;
  display: flex;
  align-items: stretch;
  height: var(--t-tab-strip-height);
  overflow-x: auto;
  overflow-y: hidden;
  scrollbar-width: none;
  border-bottom: 1px solid var(--tnzi-ai-divider);
  background: var(--tnzi-ai-bg);
}
.t-tab-strip::-webkit-scrollbar {
  display: none;
}
.t-tab-strip__tab {
  position: relative;
  flex: none;
  display: flex;
  align-items: center;
  max-width: 220px;
  border-right: 1px solid var(--tnzi-ai-divider);
  color: var(--tnzi-ai-text-secondary);
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-tab-strip__tab:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
/* The current tab: the editor's surface, joined to the panel below (it
   covers the strip's bottom line), with an accent line on top. */
.t-tab-strip__tab.is-current {
  margin-bottom: -1px;
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
}
.t-tab-strip__tab.is-current::before {
  content: '';
  position: absolute;
  left: 0;
  right: 0;
  top: 0;
  height: 2px;
  background: var(--tnzi-ai-accent);
}
.t-tab-strip__select {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-width: 0;
  height: 100%;
  padding: 0 4px 0 var(--tnzi-ai-pad-md);
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  white-space: nowrap;
  cursor: pointer;
}
.t-tab-strip__tab:not(.is-closable):not(.is-dirty) .t-tab-strip__select {
  padding-right: var(--tnzi-ai-pad-md);
}
.t-tab-strip__select:focus-visible {
  outline: none;
  box-shadow: inset var(--tnzi-ai-focus-ring);
}
.t-tab-strip__icon {
  flex: none;
  width: 14px;
  height: 14px;
}
.t-tab-strip__label {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
}
/* The close cell: the dirty dot at rest, the x on the current tab, on hover
   and on focus (and always on a touch screen). */
.t-tab-strip__close {
  flex: none;
  display: grid;
  place-items: center;
  width: 20px;
  height: 20px;
  margin-right: 6px;
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: none;
  color: var(--tnzi-ai-text-tertiary);
  cursor: pointer;
}
.t-tab-strip__close > * {
  grid-area: 1 / 1;
}
.t-tab-strip__close:hover {
  background: var(--tnzi-ai-fill-ghost-selected);
  color: var(--tnzi-ai-text);
}
.t-tab-strip__close--static {
  cursor: default;
}
.t-tab-strip__x {
  width: 14px;
  height: 14px;
  opacity: 0;
}
.t-tab-strip__tab.is-current .t-tab-strip__x,
.t-tab-strip__tab:hover .t-tab-strip__x,
.t-tab-strip__tab:has(:focus-visible) .t-tab-strip__x {
  opacity: 1;
}
.t-tab-strip__dirty {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: currentColor;
}
.t-tab-strip__tab.is-dirty .t-tab-strip__close:not(.t-tab-strip__close--static) .t-tab-strip__x {
  opacity: 0;
}
.t-tab-strip__tab.is-dirty:hover .t-tab-strip__x,
.t-tab-strip__tab.is-dirty .t-tab-strip__close:focus-visible .t-tab-strip__x {
  opacity: 1;
}
.t-tab-strip__tab.is-dirty:hover .t-tab-strip__dirty {
  opacity: 0;
}
@media (hover: none) {
  .t-tab-strip__x {
    opacity: 1;
  }
  .t-tab-strip__tab.is-dirty .t-tab-strip__close:not(.t-tab-strip__close--static) .t-tab-strip__dirty {
    opacity: 0;
  }
  .t-tab-strip__tab.is-dirty .t-tab-strip__close:not(.t-tab-strip__close--static) .t-tab-strip__x {
    opacity: 1;
  }
}
</style>
