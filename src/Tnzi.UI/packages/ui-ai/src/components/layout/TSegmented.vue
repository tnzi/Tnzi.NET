<script setup lang="ts" generic="T extends string">
/**
 * @experimental
 * TSegmented - a few options side by side, one chosen: the tabs at the start
 * of a page toolbar ("Yours / Runs / Templates").
 *
 * A radio group (`role="radiogroup"`): the arrow keys move the choice, Tab
 * enters and leaves the group at the chosen option. On a phone the group does
 * not wrap; it scrolls sideways inside the toolbar row instead, and the chosen
 * option is scrolled into view when it mounts and whenever the choice changes
 * (only sideways, inside the scroller: the page itself does not move).
 *
 * One size whatever it holds: the group is as tall as the toolbar's controls
 * (a size tier, `sm` 28px by default), with 2px around options 4px
 * shorter (24px), so it lines up with the search and icon buttons beside it.
 *
 * The icons are 16px, or `--tnzi-ai-segmented-icon-size` set on the group or
 * on an element around it. The options follow a larger icon: at least 4px
 * above and below it (a 20px icon makes options 28px tall and the group 32px),
 * an icon-only option at least 7px either side of it (34px wide at 20px), and
 * an icon-only option's dot and running ring stay on the icon's corner.
 *
 * Two shapes besides the default (icon and label, each option as wide as its
 * text):
 * - `iconOnly`: each option shows its icon alone, square-ish (32px wide); the
 *   label is the option's accessible name and its tooltip. An option without
 *   an icon still shows its label.
 * - `iconOnly="unselected"`: the chosen option shows its icon and label, the
 *   others their icon alone (a panel's view switch: "Files" spelled out, the
 *   rest as icons). Counts stay visible on every option, after the icon of an
 *   unchosen one; the label is still its accessible name and tooltip.
 * - `block`: the group fills its container and the options share the width
 *   evenly; a label too long for its share is cut with an ellipsis.
 * - `grow`: the group fills its container and each option grows from its own
 *   width, so a longer label keeps more room (a row of efforts on a phone,
 *   "Low / Medium / Extra high"); a label is cut only when the row cannot hold
 *   them all.
 *
 * A label longer than 13em (an email address naming a mailbox) is cut with an
 * ellipsis, so one long option cannot push the others out of the row; its
 * tooltip then shows it whole.
 *
 * An option's `count` is a plain number after its label, in the option's
 * quieter text (how many things it holds: "AI coding tools 5"), shown whenever
 * it is set, 0 included, with `countLabel` the words a screen reader hears for
 * it. It is not a call for attention and takes no colour; that is `badge`. On
 * an icon-only option it is not drawn and joins the accessible name instead.
 *
 * An option's `badge` is a count at its right (how many things there wait on
 * the person), shown only when above 0, with `badgeLabel` the words a screen
 * reader hears for it. An option's `dot` is a small warning (or `'danger'`)
 * dot instead, for something there that needs a look with no count to give
 * (a mailbox whose sync failed), or with `'muted'` a quiet mark that only
 * points the option out (the default among several), with `dotLabel` its screen reader words; on
 * an icon-only option it sits on the icon's corner. An option's `running` says
 * something there is going on now (a turn of a conversation in another mode): a
 * small turning ring in the dot's place, which circles the dot when there is one
 * too, so "needs a look" and "still moving" read together; it stands still under
 * `prefers-reduced-motion`, and `runningLabel` (default the locale's "Working") is
 * what a screen reader hears. On an icon-only option the badge, dot and running
 * words join the label in the button's accessible name. An option's `attrs` go on its button, before the
 * component's own, so `role` and `aria-checked` cannot be overridden.
 *
 * `overflow` says what happens when the options do not fit the room their
 * container leaves them (the container's width less its other children):
 * - `scroll`: the row scrolls sideways inside itself, with a fade and an arrow
 *   at each side that has more (a click scrolls most of a row's width);
 * - `menu`: the options that do not fit fold, from the end, into a "More"
 *   menu at the row's end (with a dot when one of them carries a badge or a
 *   dot). The chosen option always stays in the row, so picking a folded one
 *   brings it out; the arrow keys still go through every option.
 * Unset, the group is as wide as its options (the default, unchanged).
 *
 * The chosen option's fill is a thumb of its own under the options, which
 * slides (place and width) from the old choice to the new one whenever the
 * choice changes. It stands where it belongs at once on the first render, when
 * an option changes size (a font arriving, the container growing, a label or
 * badge changing) or the options change, and always under
 * `prefers-reduced-motion`. It scrolls with the options, since it lies among
 * them.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlsText } from '../controls/controls-text'
import { vTooltip } from '../../headless/tooltip'
import { scrollLeftToReveal, type SegmentedOption } from './page-toolbar'
import { foldedOptions } from './segmented-overflow'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import TDropdownMenu from '../overlay/TDropdownMenu.vue'
import TMenuItem from '../overlay/TMenuItem.vue'

const props = defineProps<{
  modelValue: T
  options: ReadonlyArray<SegmentedOption<T>>
  /** Names the group for screen readers. */
  label: string
  disabled?: boolean
  /**
   * Icons alone; each label becomes its option's accessible name and tooltip.
   * `'unselected'`: only the options not chosen are icons alone.
   */
  iconOnly?: boolean | 'unselected'
  /** Fill the container's width, the options sharing it evenly. */
  block?: boolean
  /** Fill the container's width, each option growing from its own width. */
  grow?: boolean
  /** The group's height tier (its scope's when unset); options are 4px shorter inside it. */
  size?: ControlSize
  /** What happens when the options do not fit: scroll sideways with arrows, or fold the rest into "More". */
  overflow?: 'scroll' | 'menu'
}>()

const resolvedSize = useControlSize(() => props.size)

const emit = defineEmits<{ 'update:modelValue': [value: T] }>()

const root = ref<HTMLElement | null>(null)
const thumb = ref<HTMLElement | null>(null)
const text = useControlsText()

const hasBadge = (option: SegmentedOption<T>) => !!option.badge && option.badge > 0
const hasCount = (option: SegmentedOption<T>) => typeof option.count === 'number' && Number.isFinite(option.count)
const hasDot = (option: SegmentedOption<T>) => !hasBadge(option) && !!option.dot
const runningWords = (option: SegmentedOption<T>) => option.runningLabel || text.value.running

/* An icon alone is named by its label; what the option carries joins it there,
   since the words inside a button named by `aria-label` are not read. */
/* Whether the option shows its icon without its label. */
function iconAlone(option: SegmentedOption<T>): boolean {
  if (!option.icon || !props.iconOnly) return false
  return props.iconOnly === true || option.value !== props.modelValue
}
/* The count is drawn beside the label, and in the "unselected" mode beside an icon too. */
function countShown(option: SegmentedOption<T>): boolean {
  return hasCount(option) && (!iconAlone(option) || props.iconOnly === 'unselected')
}

function iconName(option: SegmentedOption<T>): string {
  return [
    option.label,
    hasCount(option) ? option.countLabel || String(option.count) : undefined,
    hasBadge(option) ? option.badgeLabel : undefined,
    hasDot(option) ? option.dotLabel : undefined,
    option.running ? runningWords(option) : undefined,
  ].filter(Boolean).join(', ')
}

/* The nearest box that scrolls sideways: the group itself, or the toolbar's
   start that holds it. */
function horizontalScroller(from: HTMLElement): HTMLElement | null {
  for (let node: HTMLElement | null = from; node; node = node.parentElement) {
    const overflowX = getComputedStyle(node).overflowX
    if ((overflowX === 'auto' || overflowX === 'scroll') && node.scrollWidth > node.clientWidth) return node
  }
  return null
}

function revealChosen(smooth: boolean): void {
  const group = root.value
  const chosen = group?.querySelector<HTMLElement>('.t-segmented__option.is-selected')
  if (!group || !chosen) return
  const scroller = horizontalScroller(group)
  if (!scroller) return
  const left = scrollLeftToReveal(scroller.getBoundingClientRect(), chosen.getBoundingClientRect(), scroller.scrollLeft)
  if (left === null) return
  const reduce = typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches
  if (typeof scroller.scrollTo === 'function') scroller.scrollTo({ left, behavior: smooth && !reduce ? 'smooth' : 'auto' })
  else scroller.scrollLeft = left
}

const prefersReducedMotion = () =>
  typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches

/* The thumb is placed by hand rather than through a binding: whether a move
   slides depends on what moved it, and a move that must not slide has to
   reach the page with its transition off before the transition comes back.
   `data-sliding` is what turns the transition on (see the stylesheet). */
function placeThumb(slide: boolean): void {
  const group = root.value
  const fill = thumb.value
  if (!group || !fill) return
  const chosen = group.querySelector<HTMLElement>('.t-segmented__option.is-selected')
  if (!chosen) {
    fill.style.display = 'none'
    return
  }
  const wasHidden = fill.style.display === 'none'
  const animate = slide && !wasHidden && !prefersReducedMotion()
  if (animate) fill.setAttribute('data-sliding', '')
  else fill.removeAttribute('data-sliding')
  /* Measured from the group's padding box (where an absolute box starts), as
     laid out: the group's own sideways scroll is added back, and fractions
     are kept, which `offsetLeft` / `offsetWidth` would round. */
  const box = group.getBoundingClientRect()
  const rect = chosen.getBoundingClientRect()
  const x = rect.left - box.left - group.clientLeft + group.scrollLeft
  const y = rect.top - box.top - group.clientTop + group.scrollTop
  fill.style.display = ''
  fill.style.width = `${rect.width}px`
  fill.style.height = `${rect.height}px`
  fill.style.transform = `translate(${x}px, ${y}px)`
  /* Without a transition, the place has to be laid out now: otherwise the
     next slide would start from wherever the page last drew the thumb. */
  if (!animate) void fill.offsetWidth
}

/* An option changing size moves the thumb's target without a choice being
   made: follow it at once. */
let resizes: ResizeObserver | null = null
function observeOptions(): void {
  resizes?.disconnect()
  if (typeof ResizeObserver !== 'function' || !root.value) return
  resizes ??= new ResizeObserver(() => placeThumb(false))
  resizes.observe(root.value)
  root.value.querySelectorAll<HTMLElement>('.t-segmented__option').forEach((option) => resizes!.observe(option))
}

onMounted(() => {
  placeThumb(false)
  observeOptions()
  void nextTick(() => revealChosen(false))
  watchRoom()
  if (props.overflow === 'menu') refold()
  readScroll()
})
onBeforeUnmount(() => {
  resizes?.disconnect()
  resizes = null
  room?.disconnect()
  room = null
})
watch(
  () => props.overflow,
  () => {
    watchRoom()
    if (props.overflow === 'menu') refold()
    else folded.value = new Set()
    void nextTick(readScroll)
  },
)
watch(
  () => props.modelValue,
  () => {
    if (props.overflow === 'menu') fold()
    placeThumb(true)
    void nextTick(() => revealChosen(true))
  },
  { flush: 'post' },
)
watch(
  () => props.options.map((o) => `${o.value}\u0000${o.label}`).join('\u0001'),
  () => {
    observeOptions()
    placeThumb(false)
    if (props.overflow === 'menu') refold()
  },
  { flush: 'post' },
)

/* overflow="scroll": which sides have more to scroll to. */
const moreStart = ref(false)
const moreEnd = ref(false)
function readScroll(): void {
  const group = root.value
  if (!group || props.overflow !== 'scroll') return
  moreStart.value = group.scrollLeft > 1
  moreEnd.value = group.scrollLeft + group.clientWidth < group.scrollWidth - 1
}
function scrollBy(step: 1 | -1): void {
  const group = root.value
  if (!group) return
  const left = group.scrollLeft + step * Math.max(group.clientWidth * 0.7, 48)
  if (typeof group.scrollTo === 'function') group.scrollTo({ left, behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
  else group.scrollLeft = left
}

/* overflow="menu": the options folded into "More", measured with every option
   in the row (their widths kept until the options change). */
const folded = ref<ReadonlySet<T>>(new Set())
const foldedList = computed(() => props.options.filter((o) => folded.value.has(o.value)))
const foldedCalls = computed(() => foldedList.value.some((o) => hasBadge(o) || (!!o.dot && o.dot !== 'muted')))
let widths: number[] | null = null
const MORE_WIDTH = 32

function roomOf(group: HTMLElement): number {
  const parent = group.parentElement
  if (!parent) return group.clientWidth
  const style = getComputedStyle(parent)
  const gap = Number.parseFloat(style.columnGap) || 0
  let room = parent.clientWidth - (Number.parseFloat(style.paddingLeft) || 0) - (Number.parseFloat(style.paddingRight) || 0)
  for (const child of Array.from(parent.children)) {
    if (child === group || !(child instanceof HTMLElement) || getComputedStyle(child).position === 'absolute') continue
    room -= child.offsetWidth + gap
  }
  return room
}

function fold(): void {
  const group = root.value
  if (!group || props.overflow !== 'menu') return
  if (!widths) {
    const options = Array.from(group.querySelectorAll<HTMLElement>('.t-segmented__option[role="radio"]'))
    if (options.length !== props.options.length) return
    widths = options.map((el) => el.getBoundingClientRect().width)
  }
  const style = getComputedStyle(group)
  const indexes = foldedOptions({
    widths,
    available: roomOf(group),
    chosen: props.options.findIndex((o) => o.value === props.modelValue),
    moreWidth: MORE_WIDTH,
    gap: Number.parseFloat(style.columnGap) || 2,
    padding: Number.parseFloat(style.paddingLeft) || 2,
  })
  const next = new Set(indexes.map((i) => props.options[i]!.value))
  const same = next.size === folded.value.size && [...next].every((v) => folded.value.has(v))
  if (!same) folded.value = next
}

/* Every option back in the row, measured afresh, then folded again. */
function refold(): void {
  widths = null
  folded.value = new Set()
  void nextTick(() => {
    fold()
    void nextTick(() => placeThumb(false))
  })
}

let room: ResizeObserver | null = null
function watchRoom(): void {
  room?.disconnect()
  room = null
  const group = root.value
  if (!group || !props.overflow || typeof ResizeObserver !== 'function') return
  room = new ResizeObserver(() => {
    if (props.overflow === 'menu') fold()
    readScroll()
  })
  room.observe(group.parentElement ?? group)
  room.observe(group)
}

function pickFolded(value: T, close: () => void): void {
  close()
  emit('update:modelValue', value)
}

/* The group's one tab stop: the chosen option, or the first that can be chosen
   when the value is none of the options or its option is disabled. */
const tabStop = computed(() => {
  if (props.disabled) return props.modelValue
  const chosen = props.options.find((o) => o.value === props.modelValue && !o.disabled)
  return (chosen ?? props.options.find((o) => !o.disabled))?.value
})

function move(from: HTMLElement, step: number): void {
  const enabled = props.options.filter((o) => !o.disabled && !props.disabled)
  if (enabled.length === 0) return
  /* From the chosen option; when none of the enabled ones is chosen, from the
     focused one (the tab stop). */
  const chosen = enabled.findIndex((o) => o.value === props.modelValue)
  const focused = from.closest<HTMLElement>('[data-value]')?.dataset.value
  const index = chosen >= 0 ? chosen : enabled.findIndex((o) => o.value === focused)
  const next = index < 0 ? enabled[step > 0 ? 0 : enabled.length - 1]! : enabled[(index + step + enabled.length) % enabled.length]!
  emit('update:modelValue', next.value)
  const group = from.closest('.t-segmented')
  requestAnimationFrame(() => group?.querySelector<HTMLElement>(`[data-value="${CSS.escape(next.value)}"]`)?.focus())
}

function onKeydown(event: KeyboardEvent): void {
  const target = event.target as HTMLElement
  if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
    event.preventDefault()
    move(target, 1)
  } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
    event.preventDefault()
    move(target, -1)
  }
}
</script>

<template>
  <div
    ref="root"
    class="t-segmented t-sized t-ai-scroll"
    :data-size="resolvedSize"
    :class="{
      't-segmented--icon-only': iconOnly === true,
      't-segmented--compact': iconOnly === 'unselected',
      't-segmented--block': block,
      't-segmented--grow': grow,
      't-segmented--scroll': overflow === 'scroll',
      't-segmented--menu': overflow === 'menu',
    }"
    role="radiogroup"
    :aria-label="label"
    @keydown="onKeydown"
    @scroll.passive="readScroll"
  >
    <!-- overflow="scroll": the way back, over the row's start; the arrow keys
         reach every option, so it is for the pointer only. -->
    <span
      v-if="overflow === 'scroll' && moreStart"
      class="t-segmented__scroll t-segmented__scroll--start"
      aria-hidden="true"
      :title="text.scrollBack"
      data-segment-scroll="start"
      @click="scrollBy(-1)"
    >
      <Icon icon="lucide:chevron-left" />
    </span>
    <!-- The chosen option's fill, under the options; placed by placeThumb. -->
    <span
      ref="thumb"
      class="t-segmented__thumb"
      :data-disabled="disabled || options.find((o) => o.value === modelValue)?.disabled ? '' : undefined"
      aria-hidden="true"
      data-segment-thumb
    />
    <button
      v-for="option in options"
      :key="option.value"
      v-bind="option.attrs"
      v-tooltip="iconAlone(option) ? option.label : { text: option.label, whenTruncated: '.t-segmented__label' }"
      type="button"
      role="radio"
      class="t-segmented__option"
      :class="{ 'is-selected': option.value === modelValue, 'is-icon': iconAlone(option) && !countShown(option), 'is-icon-count': iconAlone(option) && countShown(option), 'is-folded': folded.has(option.value) }"
      :aria-checked="option.value === modelValue"
      :aria-label="iconAlone(option) ? iconName(option) : undefined"
      :tabindex="option.value === tabStop ? 0 : -1"
      :disabled="disabled || option.disabled"
      :data-value="option.value"
      @click="emit('update:modelValue', option.value)"
    >
      <Icon v-if="option.icon" :icon="option.icon" aria-hidden="true" />
      <span v-if="!iconAlone(option)" class="t-segmented__label">{{ option.label }}</span>
      <span v-if="countShown(option)" class="t-segmented__count" data-segment-count>
        <span :aria-hidden="option.countLabel ? 'true' : undefined">{{ option.count }}</span>
        <span v-if="option.countLabel" class="sr-only">{{ option.countLabel }}</span>
      </span>
      <span v-if="hasBadge(option)" class="t-segmented__badge" data-segment-badge>
        <span aria-hidden="true">{{ option.badge }}</span>
        <span v-if="option.badgeLabel" class="sr-only">{{ option.badgeLabel }}</span>
      </span>
      <span
        v-else-if="option.dot"
        class="t-segmented__dot"
        :class="{
          't-segmented__dot--danger': option.dot === 'danger',
          't-segmented__dot--muted': option.dot === 'muted',
          'is-running': option.running,
        }"
        data-segment-dot
      >
        <span v-if="option.dotLabel" class="sr-only">{{ option.dotLabel }}</span>
      </span>
      <!-- Going on: a ring of its own, or (with a dot) the ring around it, drawn
           by the dot itself so the two stay centred on each other. -->
      <span
        v-if="option.running"
        class="t-segmented__running"
        :class="{ 'is-around-dot': hasDot(option) }"
        data-segment-running
      >
        <span class="sr-only">{{ runningWords(option) }}</span>
      </span>
    </button>
    <TDropdownMenu v-if="overflow === 'menu' && foldedList.length" align="right" width="sm" class="t-segmented__more-menu" data-segment-more>
      <template #trigger="{ toggle, attrs }">
        <button
          v-bind="attrs"
          v-tooltip="text.moreOptions"
          type="button"
          class="t-segmented__option t-segmented__more"
          :aria-label="text.moreOptions"
          :disabled="disabled"
          tabindex="-1"
          @click="toggle"
        >
          <Icon icon="lucide:ellipsis" aria-hidden="true" />
          <span v-if="foldedCalls" class="t-segmented__dot t-segmented__more-dot" aria-hidden="true" />
        </button>
      </template>
      <template #default="{ close }">
        <TMenuItem
          v-for="option in foldedList"
          :key="option.value"
          :icon="option.icon"
          :disabled="option.disabled"
          :data-folded-value="option.value"
          @click="pickFolded(option.value, close)"
        >
          {{ option.label }}
          <template v-if="hasBadge(option) || hasCount(option)" #trailing>
            <span class="t-segmented__menu-count">
              <span aria-hidden="true">{{ hasBadge(option) ? option.badge : option.count }}</span>
              <span v-if="hasBadge(option) ? option.badgeLabel : option.countLabel" class="sr-only">{{ hasBadge(option) ? option.badgeLabel : option.countLabel }}</span>
            </span>
          </template>
        </TMenuItem>
      </template>
    </TDropdownMenu>
    <span
      v-if="overflow === 'scroll' && moreEnd"
      class="t-segmented__scroll t-segmented__scroll--end"
      aria-hidden="true"
      :title="text.scrollForward"
      data-segment-scroll="end"
      @click="scrollBy(1)"
    >
      <Icon icon="lucide:chevron-right" />
    </span>
  </div>
</template>

<style scoped>
/* Total height = the tier's height: 2px padding around options 4px shorter
   than it (28 -> 24px), unless the icon needs more (4px above and below it).
   Corners nest: the tier's control corner outside, 2px less inside. */
.t-segmented {
  --t-segmented-pad: 2px;
  --t-segmented-icon: var(--tnzi-ai-segmented-icon-size, 16px);
  position: relative;
  display: inline-flex;
  flex: none;
  gap: 2px;
  padding: var(--t-segmented-pad);
  border-radius: var(--tnzi-ai-segmented-radius, var(--_radius));
  background: var(--tnzi-ai-fill-secondary);
}
/* The chosen option's fill: placed under it by the script (place and size),
   sliding only while `data-sliding` is on. */
.t-segmented__thumb {
  position: absolute;
  top: 0;
  left: 0;
  box-sizing: border-box;
  border-radius: calc(var(--tnzi-ai-segmented-radius, var(--_radius)) - var(--t-segmented-pad));
  background: var(--tnzi-ai-surface);
  box-shadow: var(--tnzi-ai-shadow-sm);
  pointer-events: none;
}
.t-segmented__thumb[data-sliding] {
  transition: transform var(--tnzi-ai-duration-base) var(--tnzi-ai-easing),
    width var(--tnzi-ai-duration-base) var(--tnzi-ai-easing);
}
/* As the chosen option itself would be. */
.t-segmented__thumb[data-disabled] {
  opacity: 0.5;
}
/* Over the thumb: positioned and later in the group, so drawn after it. */
.t-segmented__option {
  position: relative;
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  gap: var(--_gap);
  height: max(
    calc(var(--_h) - 2 * var(--t-segmented-pad)),
    calc(var(--t-segmented-icon) + 8px)
  );
  padding: 0 var(--_px);
  border: none;
  border-radius: calc(var(--tnzi-ai-segmented-radius, var(--_radius)) - var(--t-segmented-pad));
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font-family: inherit;
  font-size: var(--_fs);
  /* Its own, not the page's: a button's line height is whatever the page's
     reset says (1.15 in most, `inherit` under a utility preflight), and the
     label would sit a pixel higher or lower from one page to the next. */
  line-height: 1.5;
  white-space: nowrap;
  cursor: pointer;
  transition: color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
/* 4px wider than tall, or 7px either side of a larger icon. */
.t-segmented__option.is-icon {
  width: max(calc(var(--_h) - 2 * var(--t-segmented-pad) + 4px), calc(var(--t-segmented-icon) + 14px));
  padding: 0;
}
/* A long label is cut (its tooltip shows it whole). */
.t-segmented__label {
  min-width: 0;
  max-width: 13em;
  overflow: hidden;
  text-overflow: ellipsis;
}
/* Fills its container; the options split it evenly (a zero basis, so a long
   label does not take a bigger share) and cut a label that does not fit. */
.t-segmented--block {
  display: flex;
  width: 100%;
  min-width: 0;
  box-sizing: border-box;
}
.t-segmented--block .t-segmented__option {
  flex: 1 1 0;
  min-width: 0;
  width: auto;
}
.t-segmented--grow {
  display: flex;
  width: 100%;
  min-width: 0;
  box-sizing: border-box;
}
.t-segmented--grow .t-segmented__option {
  flex: 1 1 auto;
  min-width: 0;
  padding: 0 6px;
}
.t-segmented--block .t-segmented__label {
  min-width: 0;
  max-width: none;
  overflow: hidden;
  text-overflow: ellipsis;
}
/* How many things an option holds: a number in the quieter text, no fill.
   `position: relative` holds its screen reader words (see the badge). */
.t-segmented__count {
  position: relative;
  flex: none;
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
.t-segmented__option.is-selected .t-segmented__count {
  color: var(--tnzi-ai-text-secondary);
}
/* The count of what waits in an option. `position: relative` holds its screen
   reader words, which would otherwise widen the scrolling box around it. */
.t-segmented__badge {
  position: relative;
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  min-width: 16px;
  height: 16px;
  padding: 0 4px;
  box-sizing: border-box;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-warning);
  color: var(--tnzi-ai-on-status);
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 600;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}
/* Something there needs a look, with no count: a 6px dot after the label, or
   on the icon's top right corner when the option is an icon alone (its top on
   the icon's top, 1px past its right edge; the icon is centred, so its edges
   are half its size from the option's middle). */
.t-segmented__dot {
  position: relative;
  flex: none;
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--tnzi-ai-warning);
}
.t-segmented__dot--danger {
  background: var(--tnzi-ai-danger);
}
.t-segmented__dot--muted {
  width: 4px;
  height: 4px;
  background: var(--tnzi-ai-text-tertiary);
}
.t-segmented__option.is-icon .t-segmented__dot {
  position: absolute;
  top: calc(50% - var(--t-segmented-icon) / 2);
  right: calc(50% - var(--t-segmented-icon) / 2 - 1px);
  box-shadow: 0 0 0 1.5px var(--tnzi-ai-fill-secondary);
}
.t-segmented__option.is-icon.is-selected .t-segmented__dot {
  box-shadow: 0 0 0 1.5px var(--tnzi-ai-surface);
}
/* Going on: a 10px ring, thin, in the accent, a quarter of it lit and turning.
   After the label like the dot; on an icon alone, on the icon's corner (2px
   above its top, 3px past its right edge). With a
   dot there the ring is drawn around the dot instead (the dot's own ::after),
   and this element only carries the words. */
.t-segmented__running {
  position: relative;
  flex: none;
  width: 10px;
  height: 10px;
  box-sizing: border-box;
  border-radius: 50%;
  border: 1.5px solid color-mix(in srgb, var(--tnzi-ai-accent) 30%, transparent);
  border-top-color: var(--tnzi-ai-accent);
  animation: t-segmented-turn 0.9s linear infinite;
}
.t-segmented__running.is-around-dot {
  width: 0;
  height: 0;
  border: none;
  animation: none;
  margin-left: -6px;
}
.t-segmented__option.is-icon .t-segmented__running {
  position: absolute;
  top: calc(50% - var(--t-segmented-icon) / 2 - 2px);
  right: calc(50% - var(--t-segmented-icon) / 2 - 3px);
}
/* Over the icon: the group's fill around it keeps the ring off the glyph. */
.t-segmented__option.is-icon .t-segmented__running:not(.is-around-dot) {
  background: var(--tnzi-ai-hover);
}
.t-segmented__option.is-icon.is-selected .t-segmented__running:not(.is-around-dot) {
  background: var(--tnzi-ai-surface);
}
.t-segmented__dot.is-running::after {
  content: '';
  position: absolute;
  inset: -3px;
  border-radius: 50%;
  border: 1.5px solid transparent;
  border-top-color: var(--tnzi-ai-accent);
  border-right-color: var(--tnzi-ai-accent);
  animation: t-segmented-turn 0.9s linear infinite;
}
@keyframes t-segmented-turn { to { transform: rotate(360deg); } }
@media (prefers-reduced-motion: reduce) {
  .t-segmented__running,
  .t-segmented__dot.is-running::after {
    animation: none;
  }
}
.t-segmented__option:hover:not(:disabled):not(.is-selected) {
  color: var(--tnzi-ai-text);
}
.t-segmented__option.is-selected {
  color: var(--tnzi-ai-text);
}
/* On the dark canvas the surface is barely lighter than the group: the choice
   gets a ring too. */
:root.dark .t-segmented__thumb,
:root[data-theme='dark'] .t-segmented__thumb {
  background: var(--tnzi-ai-selected);
  box-shadow: inset 0 0 0 1px var(--tnzi-ai-border-strong);
}
.t-segmented__option:disabled {
  opacity: 0.5;
  cursor: default;
}
/* No offset: the 2px ring then fits in the group's 2px padding, which a
   toolbar scrolling sideways on a phone would otherwise clip. */
.t-segmented__option:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 0;
}
.t-segmented__option :deep(svg) {
  flex: none;
  width: var(--t-segmented-icon);
  height: var(--t-segmented-icon);
}
@media (prefers-reduced-motion: reduce) {
  .t-segmented__option,
  .t-segmented__thumb[data-sliding] {
    transition: none;
  }
}
/* overflow="scroll": the row scrolls inside itself (no bar), an arrow over
   each side that has more, on a fade of the group's own fill. That fill is a
   translucent grey, so the fade lays it over the surface the group sits on
   (`--tnzi-ai-segmented-surface`, the page's background by default) to hide
   the options passing under it. */
.t-segmented--scroll {
  position: relative;
  flex: 0 1 auto;
  min-width: 0;
  max-width: 100%;
  overflow-x: auto;
  overflow-y: hidden;
  scrollbar-width: none;
  overscroll-behavior-x: contain;
}
.t-segmented--scroll::-webkit-scrollbar {
  display: none;
}
.t-segmented__scroll {
  position: sticky;
  z-index: 2;
  display: inline-flex;
  flex: none;
  align-items: center;
  width: 28px;
  margin-block: calc(-1 * var(--t-segmented-pad));
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
}
.t-segmented__scroll .iconify {
  font-size: var(--tnzi-ai-font-size-md);
}
.t-segmented__scroll:hover {
  color: var(--tnzi-ai-text);
}
.t-segmented__scroll--start {
  left: calc(-1 * var(--t-segmented-pad));
  justify-content: flex-start;
  margin-left: calc(-1 * var(--t-segmented-pad));
  margin-right: -30px;
  padding-left: 4px;
  background:
    linear-gradient(to right, var(--tnzi-ai-fill-secondary) 60%, transparent),
    linear-gradient(to right, var(--tnzi-ai-segmented-surface, var(--tnzi-ai-bg)) 60%, transparent);
}
.t-segmented__scroll--end {
  right: calc(-1 * var(--t-segmented-pad));
  justify-content: flex-end;
  margin-left: -30px;
  margin-right: calc(-1 * var(--t-segmented-pad));
  padding-right: 4px;
  background:
    linear-gradient(to left, var(--tnzi-ai-fill-secondary) 60%, transparent),
    linear-gradient(to left, var(--tnzi-ai-segmented-surface, var(--tnzi-ai-bg)) 60%, transparent);
}

/* overflow="menu": the folded options leave the row; "More" closes it. */
.t-segmented--menu {
  max-width: 100%;
}
.t-segmented__option.is-folded {
  display: none;
}
.t-segmented__more-menu {
  display: inline-flex;
  flex: none;
}
.t-segmented__more {
  position: relative;
  padding-inline: 6px;
}
.t-segmented__more-dot {
  position: absolute;
  top: 3px;
  right: 3px;
  margin: 0;
}
.t-segmented__menu-count {
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
</style>
