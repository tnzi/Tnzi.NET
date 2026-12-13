<template>
  <div class="t-detail-layout" :class="[`t-detail-layout--${layout}`, { 't-detail-layout--card': card && layout === 'tabs' }]" :style="rootStyle">
    <!-- `level="page"` is explicit because this component ALSO provides the
         section tier to everything below it (including, by the render tree,
         this very header). The prop wins; see `TITLE_LEVEL`. -->
    <TPageHeader v-if="showHeader" surface level="page" :title="title" :title-is-text="titleIsText" :icon="icon" :back="back" :translate="translate">
      <template v-if="$slots.title" #title><slot name="title" /></template>
      <template v-if="$slots.actions" #actions><slot name="actions" /></template>
      <template v-if="$slots.extra" #extra><slot name="extra" /></template>
    </TPageHeader>

    <!-- tabs: horizontal section nav above a single body.

         `NTab`, NOT `NTabPane`: this layout renders the body itself (see
         `.t-detail-layout__body` below), so the tab strip declares tabs only -
         which is exactly what naive's `NTab` is for. Childless `NTabPane`s also
         emitted a dead `.n-tab-pane` element per section.

         It is also the shape that WORKS. Naive maps each pane onto its internal
         `Tab` with `normalizeSlots(paneVNode.children ? { default: children.tab } : void 0)`,
         and `normalizeSlots(undefined)` does not mean "no slots" - it synthesises
         a `default` slot rendering a Comment node. `Tab` prefers that slot over
         `label ?? tab`, so a self-closing `<NTabPane :tab="..." />` renders a tab
         whose label is an empty comment (verified against naive-ui 2.45.1). Panes
         WITH children are unaffected, which is why `TTabsPage` never showed it. -->
    <NTabs
      v-if="layout === 'tabs' && sections.length"
      :value="activeSection ?? undefined"
      type="line"
      class="t-detail-layout__tabs"
      @update:value="onSection"
    >
      <NTab v-for="s in sections" :key="s.key" :name="s.key" :tab="tabLabel(s)" :disabled="s.disabled" />
    </NTabs>

    <!-- side: left vertical menu | right panel -->
    <div v-if="layout === 'side'" class="t-detail-layout__split">
      <div class="t-detail-layout__nav-col">
        <div class="t-detail-layout__nav-card t-surface-card">
          <!-- Optional header INSIDE the nav container (e.g. a filter/search
               box) - integrated at the top of the menu card, divided from the
               menu by a hairline. Hidden on the collapsed phone rail where the
               60px width can't fit it. -->
          <div v-if="$slots['nav-header']" class="t-detail-layout__nav-header">
            <slot name="nav-header" />
          </div>
          <NMenu
            ref="navRef"
            :value="activeSection ?? undefined"
            :options="menuOptions"
            mode="vertical"
            :indent="14"
            :collapsed="isSm"
            :collapsed-width="60"
            :collapsed-icon-size="20"
            :theme-overrides="NAV_THEME"
            class="t-detail-layout__nav"
            @update:value="onSection"
          />
        </div>
      </div>
      <div ref="panelRef" class="t-detail-layout__panel t-surface-card">
        <slot :section="activeSection" :section-icon="activeSectionIcon" />
      </div>
    </div>

    <!-- plain + tabs share the single body region -->
    <div v-else ref="bodyRef" class="t-detail-layout__body">
      <slot :section="activeSection" :section-icon="activeSectionIcon" />
    </div>

    <div v-if="$slots.footer" class="t-detail-layout__footer">
      <slot name="footer" />
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, h, nextTick, onMounted, provide, ref, watch, type CSSProperties, type ComponentPublicInstance, type VNodeChild } from 'vue'
import { NTabs, NTab, NMenu } from 'naive-ui'
import { TSvgIcon } from '@tnzi/ui'
import TPageHeader from '../layout/TPageHeader.vue'
import { TITLE_LEVEL } from '../layout/title-level'
import { navBadgeExtra, navBadgeIcon } from '../layout/nav-badge'
import { maybeTranslateKey } from '../../i18n/translate'
import { useBreakpoint } from '../../headless/useBreakpoint'
import type { DetailSection, DetailLayout } from '../../headless/useDetail'

interface Props {
  layout?: DetailLayout
  sections?: DetailSection[]
  activeSection?: string | null
  title?: string
  /** `title` is display text (a record name), never an i18n key. Forwarded to `TPageHeader`. */
  titleIsText?: boolean
  icon?: string
  /** Back affordance forwarded to the in-layout `TPageHeader` - `true` (history),
   *  a string (static push), or `{ fallback }` (smart back). See {@link BackTarget}. */
  back?: boolean | string | { fallback?: string }
  translate?: (key: string) => string
  /** Render the in-layout TPageHeader. Set false when an overlay (modal/drawer) already provides the title chrome. */
  showHeader?: boolean
  /**
   * Cap the width of constrained content (wrapped in `.t-detail-content`) so
   * form inputs don't stretch edge-to-edge on ultrawide displays. Writes the
   * `--tnzi-detail-content-max` CSS var onto the layout root; descendants that
   * opt in via the `.t-detail-content` utility inherit it. Data tables stay
   * full-width by simply not opting in. A number is treated as px; a string
   * (e.g. '1100px', '80ch', 'none') is used verbatim - `none` lets content
   * fill again. When omitted, `.t-detail-content` falls back to its 920px
   * default.
   */
  contentMaxWidth?: number | string
  /** `tabs` layout: the tab strip and the body on one card, like the side layout's panel. */
  card?: boolean
}

const props = withDefaults(defineProps<Props>(), {
  layout: 'plain',
  sections: () => [],
  activeSection: null,
  title: undefined,
  titleIsText: false,
  icon: undefined,
  back: undefined,
  translate: undefined,
  showHeader: true,
  contentMaxWidth: undefined,
  card: false,
})

/**
 * Everything this layout renders below its own header is ONE REGION of the
 * page, not the page. A `TListShell` (or a bare `TPageHeader`) dropped into the
 * panel therefore titles itself at the same tier as a `TDetailSection` beside
 * it in the same menu - which is exactly the position a `side` layout puts them
 * both in - with no prop at the call site.
 *
 * This reaches slot content: Vue resolves `inject` along the RENDER tree, so
 * content passed into `<slot />` inherits what the slot-rendering component
 * provides. (`DETAIL_ACTIVE_SECTION_ICON` is provided by the PAGE instead, and
 * its comment claims a provide from here could never reach a slotted
 * `TDetailSection`. That claim is not correct - verified by mounting - though
 * providing from the page works too, so nothing there is broken.)
 */
provide(TITLE_LEVEL, 'section')

const rootStyle = computed<CSSProperties | undefined>(() => {
  if (props.contentMaxWidth == null) return undefined
  const value = typeof props.contentMaxWidth === 'number' ? `${props.contentMaxWidth}px` : props.contentMaxWidth
  return { '--tnzi-detail-content-max': value } as CSSProperties
})

const emit = defineEmits<{ 'update:activeSection': [key: string] }>()

defineSlots<{
  title?: () => unknown
  actions?: () => unknown
  /**
   * Secondary particulars for the record (number, type, related party, …) as
   * their own row UNDER the title bar, inside the header card - the same
   * `#extra` region `TContentPage` / `TTabsPage` already forward.
   *
   * Put a meta line HERE, not in `#title`: the title bar sizes itself on the
   * left group's own content (`flex: 1 1 auto`, deliberately - see TPageHeader),
   * so a meta line inside `#title` contributes ITS max-content width to that
   * row and pushes `#actions` down onto a line of their own, even though the
   * meta line already wrapped inside the group. `#extra` is a sibling of the
   * bar, so it cannot displace the actions.
   */
  extra?: () => unknown
  footer?: () => unknown
  /** Rendered inside the left nav card, above the menu, in `side` layout (e.g. a section search box). */
  'nav-header'?: () => unknown
  default?: (props: { section: string | null; sectionIcon?: string }) => unknown
}>()

function label(s: DetailSection): string {
  return maybeTranslateKey(props.translate, s.label, s.label)
}

/**
 * Tab strip label: the section's own `icon` ahead of the text, its count chip
 * after it. Both read the SAME `DetailSection` fields the `side` NMenu reads,
 * at the same size, so moving a page between the two layouts does not silently
 * change what a section declares - `layout` picks a shape, it does not pick
 * which fields mean something.
 *
 * Still a plain string when there is neither, so the common tab keeps exactly
 * the text node naive built before; `NTab.tab` accepts both (naive's `render()`
 * helper calls a function and text-nodes a string).
 *
 * `navBadgeExtra` returns `undefined` for "nothing to show", which is the same
 * question `normalizeNavBadge` answers - asking once keeps the two from drifting.
 */
function tabLabel(s: DetailSection): string | (() => VNodeChild) {
  const text = label(s)
  const extra = navBadgeExtra(s.badge)
  if (!s.icon && !extra) return text
  return () =>
    h('span', { class: 't-detail-layout__tab-label' }, [
      s.icon ? h(TSvgIcon, { icon: s.icon, size: 14, class: 't-detail-layout__tab-icon' }) : null,
      text,
      extra?.(),
    ])
}

// Icon of the currently-active section (from the nav `sections` metadata) so a
// side/tabs panel header can mirror the menu icon. undefined when the section
// carries no icon (or none is active).
const activeSectionIcon = computed<string | undefined>(
  () => props.sections.find((s) => s.key === props.activeSection)?.icon,
)

function onSection(key: string): void {
  emit('update:activeSection', key)
}

/**
 * Row height of the `side` section nav, read from the consumer token in
 * styles/variables.css. It goes through naive's theme overrides rather than a
 * stylesheet rule because naive writes `--n-item-height` inline on the menu
 * root (the content area renders without `inline-theme-disabled`), and an
 * inline declaration beats any selector. The row gap and the group caption
 * height have no naive variable and are set in the scoped styles below.
 */
const NAV_THEME = { itemHeight: 'var(--tnzi-admin-section-nav-item-height, 34px)' } as const

// Phone (<768px, isSm): the side menu collapses to a narrow icon rail (see
// NMenu `:collapsed`) instead of stacking on top of the panel, so it reclaims
// width without eating vertical space.
const { isSm } = useBreakpoint()

// Template refs backing the scrollToSection public API.
const navRef = ref<ComponentPublicInstance | null>(null)
const bodyRef = ref<HTMLElement | null>(null)
const panelRef = ref<HTMLElement | null>(null)

/**
 * Activate a section and scroll it into view - the public replacement for
 * consumers reaching into the layout's private DOM (e.g. `.t-detail-layout__nav`).
 * For `side` layout it brings the selected nav item into view; for every layout
 * it returns the content region to the top so the section starts at the top.
 */
async function scrollToSection(key: string): Promise<void> {
  emit('update:activeSection', key)
  await nextTick()
  revealActiveNavItem()
  bodyRef.value?.scrollTo?.({ top: 0 })
  panelRef.value?.scrollTo?.({ top: 0 })
}

/**
 * Bring the selected `side` nav item into view within the nav's own scroll box, by the shortest distance and
 * without animation. Nothing moves when the item is already fully visible, so a click on a visible item leaves
 * the list where it was. Deliberately not `scrollIntoView`: that also scrolls every scrollable ancestor, which on
 * a deep link jumps the page.
 */
function revealActiveNavItem(): void {
  const nav = navRef.value?.$el as HTMLElement | undefined
  const item = nav?.querySelector?.('.n-menu-item-content--selected')
  if (!nav || !item) return
  const box = nav.getBoundingClientRect()
  const at = item.getBoundingClientRect()
  if (at.top < box.top) nav.scrollTop -= box.top - at.top
  else if (at.bottom > box.bottom) nav.scrollTop += at.bottom - box.bottom
}

// exposed for unit testing the section handler without simulating naive events
defineExpose({ onSection, scrollToSection })

/**
 * Badge text for a section that has no `icon`. Used only on the collapsed
 * phone rail (60px) where NMenu shows the icon slot alone - without a fallback
 * an icon-less section would render as an indistinguishable blank dot. Prefer
 * the first character of the (translated) label; fall back to the 1-based
 * ordinal when the label is empty so every section stays tellable apart.
 */
function sectionBadge(s: DetailSection, index: number): string {
  const text = label(s).trim()
  // First code point, not first code unit: an emoji label would otherwise show half a character.
  if (text) return (Array.from(text)[0] ?? '').toUpperCase()
  return String(index + 1)
}

/** Group sections into NMenu option groups when any section declares a `group`. */
const menuOptions = computed(() => {
  const hasGroups = props.sections.some((s) => s.group)
  // On the collapsed phone rail, icon-less sections fall back to a letter /
  // ordinal badge instead of an empty icon slot. Desktop (expanded, with text
  // labels) keeps the original behaviour: no badge when there's no icon.
  const phone = isSm.value
  const toItem = (s: DetailSection, index: number) => {
    const icon = s.icon
      ? () => h(TSvgIcon, { icon: s.icon as string, size: 14 })
      : phone
        ? () => h('span', { class: 't-detail-layout__nav-badge' }, sectionBadge(s, index))
        : undefined
    // The collapsed phone rail hides the row's trailing `extra` region, so the
    // count rides the icon there (the letter/ordinal chip included - it stands
    // in for the icon). Expanded rows keep it at the trailing edge.
    const item: {
      key: string
      label: string
      disabled?: boolean
      icon?: () => VNodeChild
      extra?: () => VNodeChild
    } = { key: s.key, label: label(s), disabled: s.disabled }
    if (phone) {
      const withBadge = navBadgeIcon(s.badge, icon)
      if (withBadge) item.icon = withBadge
    } else {
      if (icon) item.icon = icon
      const extra = navBadgeExtra(s.badge)
      if (extra) item.extra = extra
    }
    return item
  }
  if (!hasGroups) return props.sections.map((s, i) => toItem(s, i))
  const order: string[] = []
  const byGroup = new Map<string, DetailSection[]>()
  for (const s of props.sections) {
    const g = s.group ?? ''
    if (!byGroup.has(g)) {
      byGroup.set(g, [])
      order.push(g)
    }
    byGroup.get(g)!.push(s)
  }
  return order.map((g) => ({
    type: 'group' as const,
    key: `group:${g || 'default'}`,
    label: g ? maybeTranslateKey(props.translate, g, g) : '',
    // Badge ordinal tracks the section's position in the flat list so numbers
    // stay stable and unique across groups.
    children: (byGroup.get(g) ?? []).map((s) => toItem(s, props.sections.indexOf(s))),
  }))
})

// A deep link, a query change or a cleared search can select an item outside the nav's visible area (a long list
// with the target near the bottom); the reader must still see which item is selected. `post` so the selected class
// is in the DOM; sections arriving late (async groups) re-reveal too.
watch([() => props.activeSection, menuOptions], revealActiveNavItem, { flush: 'post' })
onMounted(revealActiveNavItem)
</script>

<style scoped>
.t-detail-layout { display: flex; flex-direction: column; gap: 12px; height: 100%; min-height: 0; }
.t-detail-layout__tabs { flex-shrink: 0; }
/* `card`: one surface from the tab strip to the end of the body. The strip is
   the card's top edge (its line under the tabs is the divider), the body its
   padded content; the root's gap between them is taken back. */
.t-detail-layout--card .t-detail-layout__tabs,
.t-detail-layout--card .t-detail-layout__body {
  background: var(--tnzi-surface-card-bg);
  border: var(--tnzi-surface-card-border);
  box-shadow: var(--tnzi-surface-card-shadow);
}
.t-detail-layout--card .t-detail-layout__tabs {
  padding: 0 var(--tnzi-admin-detail-card-padding, 16px);
  border-bottom: none;
  border-radius: var(--tnzi-admin-radius, 6px) var(--tnzi-admin-radius, 6px) 0 0;
  clip-path: inset(-12px -12px 0 -12px);
}
.t-detail-layout--card .t-detail-layout__body {
  margin-top: -12px;
  padding: var(--tnzi-admin-detail-card-padding, 16px);
  border-top: none;
  border-radius: 0 0 var(--tnzi-admin-radius, 6px) var(--tnzi-admin-radius, 6px);
  clip-path: inset(0 -12px -12px -12px);
}
/* `.t-detail-layout__tab-label` / `__tab-icon` are styled in styles/polish.css,
   NOT here. `tabLabel()` builds those vnodes but naive's `Tab` renders them, so
   Vue stamps ITS scope id on them (none) rather than ours - a scoped rule never
   matches. Same reason `.t-nav-badge` lives there, and the same trap: a rule
   written here still compiles, still ships, and simply never applies. */
.t-detail-layout__body { flex: 1 1 auto; min-height: 0; overflow: auto; }
.t-detail-layout__split { flex: 1 1 auto; min-height: 0; display: flex; gap: 12px; }
.t-detail-layout__nav-col {
  width: 220px; flex-shrink: 0; min-height: 0;
  display: flex; flex-direction: column;
}
/* The search header + menu share ONE bordered card so the search box reads as
   an integrated top bar of the navigation container rather than a floating box
   above it. The card is a clipping flex column: header pinned, menu scrolls.
   No divider under the search + a tight gap so it sits close to the menu. */
.t-detail-layout__nav-card {
  flex: 1 1 auto; min-height: 0;
  display: flex; flex-direction: column; overflow: hidden;
  background: var(--tnzi-surface-card-bg);
  border: var(--tnzi-surface-card-border); box-shadow: var(--tnzi-surface-card-shadow);
  border-radius: var(--tnzi-admin-radius, 6px);
}
.t-detail-layout__nav-header {
  flex-shrink: 0; padding: 8px 8px 0;
}
.t-detail-layout__nav {
  width: 100%; flex: 1 1 auto; min-height: 0; overflow-y: auto;
  background: transparent; border: none; border-radius: 0; padding: 6px 0;
}
/* Section nav density. naive's vertical menu spaces rows for a primary app
   sidebar (42px rows, 6px apart, 36px group captions); a section list inside a
   content page reads as a denser index. The three consumer tokens live in
   styles/variables.css; `.n-menu-item-group` is in the caption selector only
   to outrank naive's own `.n-menu .n-menu-item-group .n-menu-item-group-title`. */
.t-detail-layout__nav :deep(.n-menu-item) {
  margin-top: var(--tnzi-admin-section-nav-item-gap, 2px);
}
.t-detail-layout__nav :deep(.n-menu-item-group .n-menu-item-group-title) {
  margin-top: var(--tnzi-admin-section-nav-item-gap, 2px);
  height: var(--tnzi-admin-section-nav-group-height, 28px);
}
/* The panel owns no scroll of its own - like BotDetail's `.panel`, it's a
   clipping flex column so the slotted section can pin a fixed header bar and
   let only its body scroll / a flex-height table fill the residual space.
   Slot content is expected to be a full-height flex child (the single
   `layout="side"` consumer, UserCenter, satisfies this). */
.t-detail-layout__panel {
  flex: 1 1 auto; min-width: 0; min-height: 0; overflow: hidden;
  display: flex; flex-direction: column;
  background: var(--tnzi-surface-card-bg);
  border: var(--tnzi-surface-card-border); box-shadow: var(--tnzi-surface-card-shadow);
  border-radius: var(--tnzi-admin-radius, 6px);
}
.t-detail-layout__footer {
  flex-shrink: 0; display: flex; justify-content: flex-end; gap: 8px;
  padding-top: 12px; border-top: 1px solid var(--tnzi-border);
}
/* Fallback badge for icon-less sections on the collapsed phone rail - a small
   letter/ordinal chip that reads like an icon so each section stays distinct.
   Only produced when `isSm` is true (see `menuOptions`), so desktop is unaffected. */
.t-detail-layout__nav-badge {
  display: inline-flex; align-items: center; justify-content: center;
  width: 20px; height: 20px;
  border-radius: var(--tnzi-admin-radius-sm, 3px);
  background: var(--tnzi-layout-bg);
  color: var(--tnzi-base-text);
  font-size: 12px; font-weight: 600; line-height: 1;
}
@media (max-width: 767px) {
  /* Phone: keep the LEFT/RIGHT split (do NOT stack) and collapse the menu to
     a narrow icon rail. Stacking is what used to eat ~40% of the screen height;
     staying side-by-side removes that entirely. The panel's section header
     names the active section, so the icon-only rail stays legible. Width tracks
     the NMenu `:collapsed-width` (60). */
  .t-detail-layout__nav-col { width: 60px; }
  /* The 60px rail can't fit a search box - hide the nav header on phones. */
  .t-detail-layout__nav-header { display: none; }
  .t-detail-layout__nav { width: 60px; padding: 6px 0; }
  /* The 60px rail can't fit group titles like "Setup" / "Operations", so they
     clip to "Setu" / "Oper". Hide the text but keep a small gap so the group
     boundary still reads as a subtle separation between icon clusters.
     Same selector shape as the density rule above so this one, coming later,
     wins over its caption height. */
  .t-detail-layout__nav :deep(.n-menu-item-group .n-menu-item-group-title) {
    height: 10px;
    min-height: 10px;
    padding: 0;
    font-size: 0;
    overflow: hidden;
  }
  /* Center the glyph in the 60px rail. naive's collapsed grouped item is a CSS
     grid whose (hidden) label cell still reserves width, pinning the icon to
     the left ~22px off centre. Force the row to flex, remove the label element
     entirely, and center the lone icon that remains. */
  .t-detail-layout__nav :deep(.n-menu-item-content) {
    display: flex !important;
    align-items: center !important;
    justify-content: center !important;
    padding-left: 0 !important;
    padding-right: 0 !important;
  }
  .t-detail-layout__nav :deep(.n-menu-item-content__icon) {
    margin: 0 !important;
  }
  .t-detail-layout__nav :deep(.n-menu-item-content-header) {
    display: none !important;
  }
}
</style>
