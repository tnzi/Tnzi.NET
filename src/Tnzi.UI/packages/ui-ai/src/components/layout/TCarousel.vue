<script setup lang="ts" generic="T">
/**
 * TCarousel - a row of slides seen one at a time, moved by the reader: the
 * lead stories of a page, a project's screenshots.
 *
 * It never moves by itself (no autoplay): content that turns over while it is
 * being read is lost to whoever reads slowly, and a timer is the one part of a
 * carousel that cannot be made accessible without a pause button nobody uses.
 *
 * Each item of `items` is a slide, drawn by the `#slide` slot (`item`,
 * `index`, `active`); a picture in a slide is a `TImage`, which carries its
 * own `fit` and focus point (`position`). `v-model:index` is the slide shown.
 *
 * Reaching the slides:
 * - Arrows at either side and a dot per slide below; each is a button with a
 *   name ("Previous slide", "Slide 3"), the dot of the slide shown marked
 *   `aria-current`. With one slide there are none.
 * - Left / Right step, Home / End go to the ends, while focus is anywhere in
 *   the carousel except a field inside a slide.
 * - A finger (or pen) swipes sideways; the slides follow it and settle on the
 *   next one when the swipe went far or fast enough. The page still scrolls
 *   vertically under a finger moving up or down (`touch-action: pan-y`: the
 *   browser keeps vertical moves and hands the carousel only sideways ones).
 * - It stops at the ends: the button there is dimmed and does nothing (it
 *   stays focusable, so focus is not lost on reaching the end), and a swipe
 *   past an end gives a little and springs back.
 *
 * For screen readers it is a region named by `label` and announced as a
 * carousel, each slide a group announced as "3 of 5". Slides not shown are
 * `inert` (out of the tab order and hidden from screen readers); the change
 * of slide is announced politely. When the slide that holds focus moves away,
 * focus goes to the slide shown, not to the page. The slide moves with an animation, none
 * under `prefers-reduced-motion`.
 */
import { computed, nextTick, onMounted, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { fillText, useControlsText } from '../controls/controls-text'
import { carouselKeyTarget, clampSlide, followFinger, ownsKeys, swipeTarget } from './carousel'

const props = withDefaults(
  defineProps<{
    items: readonly T[]
    /** Names the carousel for screen readers ("Top stories"). */
    label: string
    /** A slide's key; its index by default. */
    itemKey?: (item: T, index: number) => string | number
    /** Hide the dots (the arrows and swipes remain). */
    hideDots?: boolean
  }>(),
  { itemKey: undefined, hideDots: false },
)

defineSlots<{ slide(props: { item: T; index: number; active: boolean }): unknown }>()

const index = defineModel<number>('index', { default: 0 })
const words = useControlsText()

const root = ref<HTMLElement | null>(null)
const viewport = ref<HTMLElement | null>(null)
const rtl = ref(false)
const count = computed(() => props.items.length)
const current = computed(() => clampSlide(index.value, count.value))
const keyOf = (item: T, i: number) => (props.itemKey ? props.itemKey(item, i) : i)

onMounted(() => {
  if (root.value && typeof getComputedStyle === 'function') rtl.value = getComputedStyle(root.value).direction === 'rtl'
})

function go(target: number): void {
  const next = clampSlide(target, count.value)
  if (next === index.value) return
  /* Focus inside the slide being hidden would fall to the page when it turns
     inert: it moves to the slide shown instead (a group that takes focus). */
  const active = typeof document === 'undefined' ? null : document.activeElement
  const inSlide = active?.closest?.('[data-carousel-slide]')
  index.value = next
  if (inSlide && root.value?.contains(inSlide)) {
    void nextTick(() => root.value?.querySelectorAll<HTMLElement>('[data-carousel-slide]')[next]?.focus({ preventScroll: true }))
  }
}

function onKeydown(event: KeyboardEvent): void {
  if (event.altKey || event.ctrlKey || event.metaKey || ownsKeys(event.target)) return
  const target = carouselKeyTarget(event.key, current.value, count.value, rtl.value)
  if (target === null) return
  event.preventDefault()
  go(target)
}

/* A finger or pen dragging the slides: where it started, how far it has gone. */
const drag = ref(0)
const dragging = ref(false)
let start: { id: number; x: number; y: number; time: number } | null = null
/* Set when a swipe ends: the click that follows the lifted finger is not a
   click on whatever is under it. Cleared by that click or the next task. */
let swallowClick = false

function onPointerDown(event: PointerEvent): void {
  if (event.pointerType === 'mouse' || count.value < 2 || start) return
  start = { id: event.pointerId, x: event.clientX, y: event.clientY, time: event.timeStamp }
}

function onPointerMove(event: PointerEvent): void {
  if (!start || event.pointerId !== start.id) return
  const dx = event.clientX - start.x
  /* Until it is plainly sideways, the move is the page's. */
  if (!dragging.value) {
    if (Math.abs(dx) < 8 || Math.abs(dx) < Math.abs(event.clientY - start.y)) return
    dragging.value = true
    viewport.value?.setPointerCapture?.(event.pointerId)
  }
  drag.value = followFinger(dx, current.value, count.value, rtl.value)
}

function endDrag(event: PointerEvent, cancelled: boolean): void {
  if (!start || event.pointerId !== start.id) return
  if (dragging.value && !cancelled) {
    const width = viewport.value?.clientWidth ?? 0
    go(swipeTarget(current.value, count.value, { dx: event.clientX - start.x, width, ms: event.timeStamp - start.time }, rtl.value))
    swallowClick = true
    setTimeout(() => (swallowClick = false), 0)
  }
  start = null
  dragging.value = false
  drag.value = 0
}

/* A click that ended a swipe is not a click on the slide under it. */
function onClickCapture(event: MouseEvent): void {
  if (!swallowClick) return
  swallowClick = false
  event.preventDefault()
  event.stopPropagation()
}

const trackStyle = computed(() => ({
  transform: `translateX(calc(${rtl.value ? 1 : -1} * ${current.value} * 100% + ${drag.value}px))`,
}))
</script>

<template>
  <section
    ref="root"
    class="t-carousel"
    :aria-roledescription="words.carousel"
    :aria-label="label"
    data-carousel
    @keydown="onKeydown"
  >
    <div
      ref="viewport"
      class="t-carousel__viewport"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="endDrag($event, false)"
      @pointercancel="endDrag($event, true)"
      @click.capture="onClickCapture"
    >
      <div class="t-carousel__track" :class="{ 'is-dragging': dragging }" :style="trackStyle" aria-live="polite">
        <div
          v-for="(item, i) in items"
          :key="keyOf(item, i)"
          class="t-carousel__slide"
          role="group"
          :aria-roledescription="words.slide"
          :aria-label="fillText(words.slideOf, { index: i + 1, total: count })"
          :aria-hidden="i !== current ? 'true' : undefined"
          :inert="i !== current"
          :data-active="i === current ? '' : undefined"
          tabindex="-1"
          data-carousel-slide
        >
          <slot name="slide" :item="item" :index="i" :active="i === current" />
        </div>
      </div>
      <template v-if="count > 1">
        <button
          type="button"
          class="t-carousel__arrow t-carousel__arrow--prev"
          :aria-label="words.previousSlide"
          :aria-disabled="current === 0 ? 'true' : undefined"
          data-carousel-prev
          @click="go(current - 1)"
        >
          <Icon :icon="rtl ? 'lucide:chevron-right' : 'lucide:chevron-left'" aria-hidden="true" />
        </button>
        <button
          type="button"
          class="t-carousel__arrow t-carousel__arrow--next"
          :aria-label="words.nextSlide"
          :aria-disabled="current === count - 1 ? 'true' : undefined"
          data-carousel-next
          @click="go(current + 1)"
        >
          <Icon :icon="rtl ? 'lucide:chevron-left' : 'lucide:chevron-right'" aria-hidden="true" />
        </button>
      </template>
    </div>
    <div v-if="count > 1 && !hideDots" class="t-carousel__dots">
      <button
        v-for="(item, i) in items"
        :key="keyOf(item, i)"
        type="button"
        class="t-carousel__dot"
        :aria-label="fillText(words.goToSlide, { index: i + 1 })"
        :aria-current="i === current ? 'true' : undefined"
        data-carousel-dot
        @click="go(i)"
      />
    </div>
  </section>
</template>

<style scoped>
.t-carousel {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-width: 0;
}
.t-carousel__viewport {
  position: relative;
  overflow: hidden;
  border-radius: var(--tnzi-ai-radius-surface);
  /* Vertical moves stay the page's scroll; sideways ones come to the script. */
  touch-action: pan-y;
}
.t-carousel__track {
  display: flex;
  transition: transform var(--tnzi-ai-duration-slow) var(--tnzi-ai-easing);
  will-change: transform;
}
.t-carousel__track.is-dragging {
  transition: none;
}
.t-carousel__slide {
  flex: 0 0 100%;
  min-width: 0;
}
/* Focused only by script (when the slide that held focus was moved away). */
.t-carousel__slide:focus {
  outline: none;
}
.t-carousel__slide:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -2px;
}
/* Round buttons on the slides' sides, on a surface so they read over a picture. */
.t-carousel__arrow {
  position: absolute;
  top: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-height-md);
  height: var(--tnzi-ai-height-md);
  padding: 0;
  border: none;
  border-radius: 50%;
  background: color-mix(in srgb, var(--tnzi-ai-surface) 88%, transparent);
  color: var(--tnzi-ai-text);
  box-shadow: var(--tnzi-ai-shadow-sm);
  transform: translateY(-50%);
  cursor: pointer;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-carousel__arrow--prev {
  inset-inline-start: 8px;
}
.t-carousel__arrow--next {
  inset-inline-end: 8px;
}
.t-carousel__arrow:hover:not([aria-disabled='true']) {
  background: var(--tnzi-ai-surface);
}
.t-carousel__arrow[aria-disabled='true'] {
  opacity: 0.35;
  cursor: default;
}
.t-carousel__arrow:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 2px;
}
.t-carousel__arrow :deep(svg) {
  width: 18px;
  height: 18px;
}
.t-carousel__dots {
  display: flex;
  justify-content: center;
  gap: 2px;
}
/* A 24px target around a 6px dot; the shown slide's dot is a 16px bar. */
.t-carousel__dot {
  position: relative;
  width: 24px;
  height: 24px;
  padding: 0;
  border: none;
  background: transparent;
  cursor: pointer;
}
.t-carousel__dot::before {
  content: '';
  position: absolute;
  top: 50%;
  left: 50%;
  width: 6px;
  height: 6px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-text-tertiary);
  opacity: 0.5;
  transform: translate(-50%, -50%);
  transition: width var(--tnzi-ai-duration-base) var(--tnzi-ai-easing), opacity var(--tnzi-ai-duration-base) var(--tnzi-ai-easing);
}
.t-carousel__dot[aria-current='true']::before {
  width: 16px;
  background: var(--tnzi-ai-text);
  opacity: 1;
}
.t-carousel__dot:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -4px;
  border-radius: var(--tnzi-ai-radius-control);
}
@media (prefers-reduced-motion: reduce) {
  .t-carousel__track,
  .t-carousel__arrow,
  .t-carousel__dot::before {
    transition: none;
  }
}
</style>
