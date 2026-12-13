<script setup lang="ts">
/**
 * TContentPage - every content page of an AI product (docs/coding-standards/ui-ai-content-page.md).
 *
 * One column: the head (an optional title, then the toolbar row), then the body.
 * The toolbar's left (`#start`) holds what narrows the page (a `TSegmented`, a
 * filter); its right (`#end`) the page's actions (icon buttons, the primary
 * button). `#toolbar` replaces the whole row (a `TPageToolbar`, with its search
 * and folding on a phone). Most pages have no title of their own: the shell's
 * top bar (or a dialog's menu) already names them; `title` / `#title` is for a
 * page that must say it itself.
 *
 * The head sticks: it is one `position: sticky` block whose `top` is minus the
 * height above the toolbar (the title and its gap), so scrolling down takes the
 * title away and leaves the toolbar row at the top of the scroller, with no
 * script deciding when. It has an opaque background (the page's colour, behind
 * everything in the head), runs the full width of the scroller while its title
 * and toolbar keep to the page's column, and shows a hairline under it only
 * while it is stuck (an observer on a marker the size of the part that scrolls
 * away; the line fades in). In a dialog it sticks to the top of the dialog's
 * scrolling pane the same way (`TSettingsDialog` and `TDialog`'s body give the
 * pane's gutters and top space, so the background and line run edge to edge
 * and nothing shows above the toolbar). `sticky="false"` lets it scroll away.
 *
 * In a shell with a top bar (`TChatApp`), a main page whose head sticks lets the
 * shell's bar scroll away above it (`useContentPageShell`): the toolbar row then
 * pins to the very top of the content column. The shell moves where the head
 * sticks with its bar through `--t-content-page-stick-offset` on this element (a
 * length added to the sticky `top`; a table header inside follows).
 *
 * `width` is the page's tier: `default` (1040px) for lists of things, `narrow`
 * (640px) for a form or settings, `wide` (1240px) for a dashboard, `full` for a
 * mail client or a canvas; a number or a CSS length for the rare page between.
 * Switching the page's segments keeps its width. `fill` makes the body take the
 * height that is left without scrolling itself, for a page that lays out panes
 * which scroll on their own (a list beside a reading pane).
 *
 * `variant="dialog"` is the content area of a dialog (the right side of a
 * settings dialog): no width limit, no gutters of its own, a tighter toolbar
 * row, and what is inside packs tighter (a setting row keeps its label and
 * control on one line).
 *
 * A detail page (`backLabel`) starts its toolbar with a back button named after
 * the list it returns to; `back` is emitted (see `useListDetail`).
 *
 * Inside a narrow `TSectionPage` a main page starts its toolbar with the
 * section menu (`TSectionSwitcher`), before `#start`; a detail page shows its
 * back button there instead.
 *
 * `loading` / `empty` swap the body for the `#loading` / `#empty` slot, centred
 * in the height that is left. `#selection` is a bar pinned to the bottom of the
 * scroller while something is selected (`TSelectionBar`).
 *
 * It holds no data and fetches nothing.
 */
import { provideContentNarrow } from '../../headless/content-narrow'
import { Comment, Fragment, Text, computed, onActivated, onBeforeUnmount, onDeactivated, ref, useSlots, watch, type VNode } from 'vue'
import TButton from '../controls/TButton.vue'
import TIconButton from '../controls/TIconButton.vue'
import TSectionSwitcher from './TSectionSwitcher.vue'
import { useSectionPage } from '../../headless/section-page'
import { useViewportBelow } from '../../headless/useViewportBelow'
import {
  contentPageMaxWidth,
  provideContentPageVariant,
  useContentPageShell,
  type ContentPageVariant,
  type ContentPageWidth,
} from '../../headless/content-page'

const props = withDefaults(
  defineProps<{
    /** The page's width tier, or a number (px) / CSS length. Ignored in a dialog. */
    width?: ContentPageWidth | number | string
    variant?: ContentPageVariant
    /** A title over the toolbar, for a page the shell does not name. It scrolls away; the toolbar stays. */
    title?: string
    /** The head (title and toolbar) sticks to the top of the scroller. Default true. */
    sticky?: boolean
    /** The body takes the height that is left and does not add padding under it. */
    fill?: boolean
    loading?: boolean
    empty?: boolean
    /** A detail page: a back button named after the list it returns to (emits `back`). */
    backLabel?: string
    /** Space under the body (number = px). */
    bodyPaddingBottom?: number | string
    /** Viewport width (px) below which the phone gutters apply. Default 768. */
    narrowBreakpoint?: number
    /** Force the phone layout (`true`) or the wide one (`false`). */
    narrow?: boolean
  }>(),
  {
    width: 'default',
    variant: 'main',
    title: undefined,
    sticky: true,
    fill: false,
    loading: false,
    empty: false,
    backLabel: undefined,
    bodyPaddingBottom: undefined,
    narrowBreakpoint: 768,
    narrow: undefined,
  },
)

const emit = defineEmits<{ back: [] }>()

defineSlots<{
  title?: () => unknown
  start?: (props: { narrow: boolean }) => unknown
  end?: (props: { narrow: boolean }) => unknown
  toolbar?: (props: { narrow: boolean }) => unknown
  default?: () => unknown
  loading?: () => unknown
  empty?: () => unknown
  selection?: () => unknown
}>()

const slots = useSlots()
provideContentPageVariant(() => props.variant)

const viewportNarrow = useViewportBelow(() => props.narrowBreakpoint)
const isNarrow = computed(() => props.narrow ?? viewportNarrow.value)
provideContentNarrow(isNarrow)

/* Whether a slot renders anything, asked on every render: the slots object is
   not reactive, so a slot that appears later (a toolbar shown once accounts
   have loaded) or a slot whose content is behind a `v-if` is only seen this way. */
function rendersSomething(nodes: readonly VNode[]): boolean {
  return nodes.some((node) => {
    if (node.type === Comment) return false
    if (node.type === Text) return String(node.children ?? '').trim() !== ''
    if (node.type === Fragment) return Array.isArray(node.children) && rendersSomething(node.children as VNode[])
    return true
  })
}
function filled(name: 'title' | 'start' | 'end' | 'toolbar' | 'selection'): boolean {
  const slot = slots[name] as ((props: { narrow: boolean }) => VNode[]) | undefined
  return Boolean(slot && rendersSomething(slot({ narrow: isNarrow.value })))
}
const hasTitle = () => Boolean(props.title) || filled('title')
/* In a narrow section page the section menu leads a main page's toolbar (a detail's back button takes its place). */
const sectionPage = useSectionPage()
const showsSectionMenu = computed(() => Boolean(sectionPage?.narrow.value) && props.variant === 'main' && !props.backLabel)
const hasToolbar = () => showsSectionMenu.value || Boolean(props.backLabel) || filled('toolbar') || filled('start') || filled('end')

const columnStyle = computed(() => {
  const style: Record<string, string> = {}
  if (props.variant === 'main') style['--t-content-page-width'] = contentPageMaxWidth(props.width)
  const bottom = props.bodyPaddingBottom
  if (bottom !== undefined && bottom !== '') style['--t-content-page-bottom'] = typeof bottom === 'number' ? `${bottom}px` : bottom
  if (toolbarHeight.value && props.sticky) style['--t-content-page-stuck-height'] = `${toolbarHeight.value}px`
  return style
})

/* Stuck: the marker (as tall as what scrolls away above the toolbar) has left
   the scroller. An IntersectionObserver against the viewport sees that too,
   since a scroller clips what it scrolls out. */
const marker = ref<HTMLElement | null>(null)
const stuck = ref(false)
let observer: IntersectionObserver | null = null

watch(
  [marker, () => props.sticky],
  ([el, sticky]) => {
    observer?.disconnect()
    observer = null
    stuck.value = false
    if (!el || !sticky || typeof IntersectionObserver === 'undefined') return
    observer = new IntersectionObserver((entries) => {
      const entry = entries[entries.length - 1]
      if (entry) stuck.value = !entry.isIntersecting
    })
    observer.observe(el)
  },
  { flush: 'post' },
)
onBeforeUnmount(() => observer?.disconnect())

/* The toolbar row's real height while it wraps (a right side too wide for a
   phone): what sticks inside the body (a table's header) sticks under it. */
const toolbar = ref<HTMLElement | null>(null)
const toolbarHeight = ref<number | null>(null)
let sizer: ResizeObserver | null = null
watch(
  toolbar,
  (el) => {
    sizer?.disconnect()
    sizer = null
    toolbarHeight.value = null
    if (!el || typeof ResizeObserver === 'undefined') return
    sizer = new ResizeObserver(() => {
      toolbarHeight.value = el.offsetHeight || null
    })
    sizer.observe(el)
  },
  { flush: 'post' },
)
onBeforeUnmount(() => sizer?.disconnect())

/* The shell's top bar may scroll away above a main page whose head sticks: the
   page claims its root while it is mounted and on screen (a page kept by
   <KeepAlive> lets go while it is away). The shell decides whether it takes it
   over (it must be the page scrolling in the shell's view area). */
const shell = useContentPageShell()
const root = ref<HTMLElement | null>(null)
const onScreen = ref(true)
onActivated(() => (onScreen.value = true))
onDeactivated(() => (onScreen.value = false))
let releaseClaim: (() => void) | null = null
if (shell) {
  watch(
    () => (onScreen.value && props.variant === 'main' && props.sticky && !props.fill && marker.value ? root.value : null),
    (el) => {
      releaseClaim?.()
      releaseClaim = el ? shell.claim(el) : null
    },
    { flush: 'post' },
  )
  onBeforeUnmount(() => releaseClaim?.())
}
</script>

<template>
  <div
    ref="root"
    class="t-content-page"
    :class="[
      `t-content-page--${variant}`,
      {
        't-content-page--narrow': isNarrow,
        't-content-page--fill': fill,
        't-content-page--titled': hasTitle(),
        't-content-page--unstuck': !sticky || !hasToolbar(),
      },
    ]"
    :style="columnStyle"
    data-content-page
  >
    <div v-if="(hasTitle() || hasToolbar()) && sticky" ref="marker" class="t-content-page__marker" aria-hidden="true" />
    <div
      v-if="hasTitle() || hasToolbar()"
      class="t-content-page__head"
      :class="{ 'is-sticky': sticky, 'is-stuck': stuck }"
      data-content-page-head
    >
      <div class="t-content-page__head-column">
        <h1 v-if="hasTitle()" class="t-content-page__title">
          <slot name="title">{{ title }}</slot>
        </h1>
        <div v-if="hasToolbar()" ref="toolbar" class="t-content-page__toolbar">
          <!-- Outside the toolbar slot, so a page's own toolbar (TPageToolbar) keeps it too. -->
          <div v-if="showsSectionMenu" class="t-content-page__lead t-content-page__section-menu">
            <TSectionSwitcher />
          </div>
          <slot name="toolbar" :narrow="isNarrow">
            <div v-if="backLabel" class="t-content-page__lead">
              <TIconButton v-if="isNarrow" icon="lucide:arrow-left" :label="backLabel" data-content-page-back @click="emit('back')" />
              <TButton v-else variant="ghost" icon="lucide:arrow-left" data-content-page-back @click="emit('back')">{{ backLabel }}</TButton>
            </div>
            <div class="t-content-page__start t-ai-scroll">
              <slot name="start" :narrow="isNarrow" />
            </div>
            <div v-if="filled('end')" class="t-content-page__end">
              <slot name="end" :narrow="isNarrow" />
            </div>
          </slot>
        </div>
      </div>
    </div>

    <div class="t-content-page__body">
      <div v-if="loading" class="t-content-page__state" role="status" aria-busy="true">
        <slot name="loading">
          <div class="t-content-page__skeleton" />
          <div class="t-content-page__skeleton" />
          <div class="t-content-page__skeleton" />
        </slot>
      </div>
      <div v-else-if="empty" class="t-content-page__state">
        <slot name="empty" />
      </div>
      <slot v-else />
    </div>

    <div v-if="filled('selection')" class="t-content-page__selection">
      <slot name="selection" />
    </div>
  </div>
</template>

<style scoped>
.t-content-page {
  /* The page's column: its width tier and gutters. */
  --t-content-page-gutter: var(--tnzi-ai-page-padding-x);
  /* What sits behind the sticky head: the page's own colour. */
  --t-content-page-bg: var(--tnzi-ai-bg);
  /* Space above the head, and the title's line and gap: together what scrolls
     away before the toolbar sticks. */
  --t-content-page-head-pad: var(--tnzi-ai-space-2xs);
  --t-content-page-title-block: 0px;
  /* How far the head reaches past the page into the scroller's own padding (a
     dialog's pane), so its background and hairline run edge to edge. */
  --t-content-page-bleed: 0px;
  /* How tall the stuck head is (its toolbar row): what sticks inside the body
     (a table's header) sticks under it. Not set when the head does not stick. */
  --t-content-page-stuck-height: calc(var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm)) + 2 * var(--tnzi-ai-space-sm));
  position: relative;
  display: flex;
  flex-direction: column;
  min-height: 100%;
}
.t-content-page--titled {
  --t-content-page-head-pad: var(--tnzi-ai-space-3xl);
  --t-content-page-title-block: calc(var(--tnzi-ai-type-page-title-line-height) + var(--tnzi-ai-gap-lg));
}
.t-content-page--narrow {
  --t-content-page-gutter: var(--tnzi-ai-page-padding-x-narrow);
}
.t-content-page--narrow.t-content-page--titled {
  --t-content-page-head-pad: var(--tnzi-ai-space-lg);
}
.t-content-page--dialog {
  --t-content-page-gutter: 0px;
  --t-content-page-width: none;
  --t-content-page-head-pad: 0px;
  --t-content-page-bg: var(--t-content-page-dialog-bg, var(--tnzi-ai-surface));
  --t-content-page-bleed: var(--t-content-page-dialog-bleed, 0px);
}
.t-content-page--unstuck {
  --t-content-page-stuck-height: 0px;
}
.t-content-page--fill {
  height: 100%;
  min-height: 0;
}

/* -- The head: sticky, full width, opaque, a hairline once it is stuck -- */
.t-content-page__marker {
  position: absolute;
  top: 0;
  left: 0;
  width: 1px;
  height: calc(var(--t-content-page-head-pad) + var(--t-content-page-title-block) + 1px);
  pointer-events: none;
  visibility: hidden;
}
.t-content-page__head {
  position: relative;
  flex: none;
  margin: 0 calc(-1 * var(--t-content-page-bleed));
  padding: var(--t-content-page-head-pad) var(--t-content-page-bleed) 0;
}
.t-content-page__head.is-sticky {
  position: sticky;
  /* `--t-content-page-stick-offset`: set by a shell whose top bar scrolls away
     above the page (see the comment at the top). */
  top: calc(var(--t-content-page-stick-offset, 0px) - (var(--t-content-page-head-pad) + var(--t-content-page-title-block)));
  z-index: var(--tnzi-ai-z-sticky);
  transition: top var(--t-content-page-inset-transition, 0s) var(--tnzi-ai-easing);
}
/* The background: behind the head's content, the page's colour, no blur. */
.t-content-page__head::before {
  content: '';
  position: absolute;
  inset: 0;
  z-index: -1;
  background: var(--t-content-page-bg);
}
/* The hairline under the head, across the whole scroller: only while stuck. */
.t-content-page__head::after {
  content: '';
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  height: var(--tnzi-ai-border-width);
  background: var(--tnzi-ai-neutral-border);
  opacity: 0;
  visibility: hidden;
  transition:
    opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    visibility 0s linear var(--tnzi-ai-duration-fast);
}
.t-content-page__head.is-stuck::after {
  opacity: 1;
  visibility: visible;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}

/* Head column, body and selection bar share one column and its gutters, so the
   toolbar's last button lines up with the right edge of the list under it. */
.t-content-page__head-column,
.t-content-page__body,
.t-content-page__selection {
  box-sizing: border-box;
  width: 100%;
  max-width: var(--t-content-page-width, none);
  margin: 0 auto;
  padding-left: var(--t-content-page-gutter);
  padding-right: var(--t-content-page-gutter);
}
.t-content-page__title {
  margin: 0 0 var(--tnzi-ai-gap-lg);
  overflow: hidden;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-type-page-title-size);
  font-weight: var(--tnzi-ai-font-weight-heading);
  line-height: var(--tnzi-ai-type-page-title-line-height);
  text-overflow: ellipsis;
  white-space: nowrap;
}
/* The toolbar row: the controls' height and 8px above and below (44px at sm).
   Nothing in it covers anything else: the back button never shrinks, the left
   side gives way first (it scrolls sideways), and a right side that does not
   fit beside the back button wraps to a row of its own, right-aligned. */
.t-content-page__toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  min-height: var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm));
  padding: var(--tnzi-ai-space-sm) 0;
}
/* The standard toolbar takes the whole row. */
.t-content-page__toolbar > :slotted(.t-page-toolbar) {
  flex: 1 1 auto;
}
/* A detail page's back button, first and always whole. */
.t-content-page__lead {
  display: flex;
  flex: none;
  align-items: center;
}
/* The section menu may give way to a long name, never below a short one. */
.t-content-page__section-menu {
  flex: 0 1 auto;
  min-width: 96px;
  max-width: 60%;
}
/* The left side may scroll sideways (many segments on a phone). Its basis is 0,
   so its content never pushes the right side onto another row: it takes the
   room that is left. */
.t-content-page__start {
  position: relative;
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  flex: 1 1 0;
  min-width: 0;
  overflow-x: auto;
  scrollbar-width: none;
}
.t-content-page__end {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  flex: none;
  max-width: 100%;
  margin-left: auto;
}
.t-content-page__body {
  flex: 1;
  min-height: 0;
  padding-top: var(--tnzi-ai-space-sm);
  padding-bottom: var(--t-content-page-bottom, var(--tnzi-ai-page-padding-bottom));
}
/* The space the dialog leaves above its pane (`--t-content-page-dialog-top`)
   becomes the toolbar row's top padding. A page that starts its container
   reaches its head up into that space, so the toolbar's controls start where
   the pane's content would; a page further down (after a field, say) starts
   below what is above it and reaches into nothing. A titled head starts below
   it too. While stuck, the head's background also covers that much above it,
   so a scroller that keeps the space as padding shows no rows above the
   toolbar.
   A browser sticks an element inside the scroller's padding, so where that
   space is the scroller's own padding (`TDialog`'s body), the dialog says so
   with `--t-content-page-dialog-scroller-top` and the head sticks that much
   higher, at the scroller's edge. The marker reaches up with the head, so the
   hairline shows as soon as anything scrolls under it. */
.t-content-page--dialog .t-content-page__toolbar {
  padding-top: var(--t-content-page-dialog-top, var(--tnzi-ai-space-sm));
}
.t-content-page--dialog:first-child:not(.t-content-page--titled) .t-content-page__head {
  margin-top: calc(-1 * var(--t-content-page-dialog-top, 0px));
}
.t-content-page--dialog:first-child:not(.t-content-page--titled) .t-content-page__marker {
  top: calc(-1 * var(--t-content-page-dialog-top, 0px));
}
.t-content-page--dialog .t-content-page__head.is-sticky {
  top: calc(
    var(--t-content-page-stick-offset, 0px) - (var(--t-content-page-head-pad) + var(--t-content-page-title-block))
      - var(--t-content-page-dialog-scroller-top, 0px)
  );
}
.t-content-page--dialog .t-content-page__head.is-stuck::before {
  top: calc(-1 * var(--t-content-page-dialog-top, 0px));
}
.t-content-page--dialog .t-content-page__body {
  padding-top: var(--tnzi-ai-space-2xs);
  padding-bottom: var(--t-content-page-bottom, 0px);
}
.t-content-page--fill .t-content-page__body {
  display: flex;
  flex-direction: column;
  padding-bottom: var(--t-content-page-bottom, 0px);
}
/* Pinned to the bottom of the scroller while it shows; it never covers the
   list's last row, which scrolls up above it. */
.t-content-page__selection {
  position: sticky;
  bottom: 0;
  z-index: var(--tnzi-ai-z-sticky);
  padding-top: var(--tnzi-ai-space-sm);
  padding-bottom: var(--tnzi-ai-space-lg);
}
.t-content-page__state {
  min-height: 320px;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: var(--tnzi-ai-gap-md);
}
.t-content-page__skeleton {
  width: min(520px, 100%);
  height: 56px;
  border-radius: var(--tnzi-ai-radius-surface);
  background: var(--tnzi-ai-fill-card);
  animation: t-content-page-pulse 1.4s ease-in-out infinite;
}
.t-content-page__skeleton:nth-child(2) { animation-delay: 0.15s; }
.t-content-page__skeleton:nth-child(3) { animation-delay: 0.3s; }
@keyframes t-content-page-pulse {
  0%, 100% { opacity: 1; }
  50% { opacity: 0.45; }
}
@media (prefers-reduced-motion: reduce) {
  .t-content-page__skeleton {
    animation: none;
  }
  .t-content-page__head.is-sticky {
    transition: none;
  }
}
</style>
