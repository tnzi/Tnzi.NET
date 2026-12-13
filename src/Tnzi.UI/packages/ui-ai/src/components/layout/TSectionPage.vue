<script setup lang="ts">
/**
 * TSectionPage - a page made of sections: an object's home with many areas (a
 * project's activity, environments, database, members ...) or an app whose
 * areas are its navigation (a ledger's invoices, receipts, reports)
 * (docs/coding-standards/ui-ai-content-page.md, "Section pages").
 *
 * Wide, the sections are a list down the left, in groups that may have a
 * heading (`groupLabels`), each entry with its icon and a badge for what waits
 * in it; the open section fills the rest and scrolls on its own. Narrow (the
 * page itself narrower than `narrowWidth`, whatever the window), the list
 * folds into a button at the start of the open section's toolbar that opens it
 * as a menu (`TContentPage` draws it; a button-dot tells when another section
 * has a badge).
 *
 * Each section is a content page of its own: the slot named after its id
 * (or the default slot, given `{ section }`) holds a `TContentPage` with its
 * own toolbar (`#start`, `#end`), sticky head, width tier and, through
 * `useListDetail`, a detail with a back button. The section page fetches
 * nothing and keeps no state but which section is open: `v-model` (bind it to
 * `useSectionAddress` to keep it in the address; the first section is open
 * when it names none). Moving to another section starts it at the top.
 *
 * Picking the section that is already open (in the list or the folded menu)
 * does not change `v-model`; it emits `reselect` with its id. A section that
 * opens records inside itself (an invoice under Invoices) answers it by going
 * back to its list: `useListDetail().close()`, or its own route. The open
 * section's entry stays clickable for that reason.
 *
 * It fills the height of its container (in `TChatApp`'s view area it claims
 * the whole area, `useChatViewFill`). `#rail-header` / `#rail-footer` go above
 * and under the list (an object's name and picture, a "Leave project" link).
 * Narrow, the rail header stays: it heads the open section's pane, above its
 * toolbar, and scrolls away with the page while the toolbar sticks (so a
 * phone keeps the object's name). It gets `{ section, narrow }` to draw
 * itself more compactly there; the sections' slots get `narrow` too. The rail footer goes with the rail.
 */
import { computed, nextTick, ref, toRef, useId, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { useElementSize } from '../../headless/useElementSize'
import { useChatViewFill } from '../../headless/useChatViewFill'
import { useViewportBelow } from '../../headless/useViewportBelow'
import {
  groupSections,
  hasSectionBadge,
  provideSectionPage,
  type SectionPageSection,
} from '../../headless/section-page'
import { useAiI18n } from '../../i18n/index'

const props = withDefaults(
  defineProps<{
    sections: readonly SectionPageSection[]
    /** The open section's id (`v-model`); the first section when unset or unknown. */
    modelValue?: string
    /** Headings of the groups, keyed by the sections' `group`. */
    groupLabels?: Readonly<Record<string, string>>
    /** The accessible name of the section list ("Project"). Defaults to the catalogue's "Sections". */
    label?: string
    /** The page's own width (px) below which the list folds into the toolbar. Default 720. */
    narrowWidth?: number
    /** Force the folded list (`true`) or the list beside (`false`). */
    narrow?: boolean
  }>(),
  {
    modelValue: undefined,
    groupLabels: () => ({}),
    label: '',
    narrowWidth: 720,
    narrow: undefined,
  },
)

const emit = defineEmits<{
  'update:modelValue': [id: string]
  /** The open section was picked again: go back to its start (its list, out of a record). */
  reselect: [id: string]
}>()

defineSlots<{
  [section: string]: ((props: { section: SectionPageSection; narrow: boolean }) => unknown) | undefined
  default?: (props: { section: SectionPageSection; narrow: boolean }) => unknown
  /** `section` is the open one; `narrow` while it heads the pane instead of the rail. */
  'rail-header'?: (props: { section: SectionPageSection; narrow: boolean }) => unknown
  'rail-footer'?: () => unknown
}>()

const t = useAiI18n()
useChatViewFill()

const sections = toRef(() => props.sections)
const active = computed<SectionPageSection | null>(
  () => props.sections.find((s) => s.id === props.modelValue) ?? props.sections[0] ?? null,
)
const groups = computed(() => groupSections(props.sections, props.groupLabels))
const listLabel = computed(() => props.label || t.value.common.sections)

/* Narrow by the page's own width: beside a wide sidebar a 1024px window leaves
   it as little room as a tablet. Until it is measured, the window decides. */
const root = ref<HTMLElement | null>(null)
const { width } = useElementSize(root, { box: 'border-box' })
const viewportNarrow = useViewportBelow(() => props.narrowWidth)
const isNarrow = computed(() => props.narrow ?? (width.value > 0 ? width.value < props.narrowWidth : viewportNarrow.value))

function select(id: string): void {
  if (!props.sections.some((s) => s.id === id)) return
  if (id === active.value?.id) emit('reselect', id)
  else emit('update:modelValue', id)
}

provideSectionPage({
  narrow: isNarrow,
  sections: computed(() => sections.value),
  groups,
  active,
  label: listLabel,
  select,
})

/* A new section starts at its top. */
const pane = ref<HTMLElement | null>(null)
watch(
  () => active.value?.id,
  async () => {
    await nextTick()
    if (pane.value) pane.value.scrollTop = 0
  },
)

const uid = useId()
const headingId = (key: string) => `t-section-page-${uid}-${key}`
</script>

<template>
  <div
    ref="root"
    class="t-section-page"
    :class="{ 't-section-page--narrow': isNarrow }"
    data-section-page
  >
    <div v-if="!isNarrow" class="t-section-page__rail t-ai-scroll">
      <slot v-if="active" name="rail-header" :section="active" :narrow="false" />
      <nav class="t-section-page__nav" :aria-label="listLabel">
        <div
          v-for="group in groups"
          :key="group.key"
          class="t-section-page__group"
          :role="group.label ? 'group' : undefined"
          :aria-labelledby="group.label ? headingId(group.key) : undefined"
        >
          <div v-if="group.label" :id="headingId(group.key)" class="t-section-page__group-title" data-section-group-title>
            {{ group.label }}
          </div>
          <button
            v-for="section in group.sections"
            :key="section.id"
            type="button"
            class="t-section-page__item"
            :class="{ 'is-active': section.id === active?.id }"
            :aria-current="section.id === active?.id ? 'page' : undefined"
            :data-section-id="section.id"
            @click="select(section.id)"
          >
            <Icon v-if="section.icon" :icon="section.icon" class="t-section-page__item-icon" aria-hidden="true" />
            <span class="t-section-page__item-label">{{ section.label }}</span>
            <span
              v-if="hasSectionBadge(section)"
              class="t-section-page__badge"
              :class="section.badgeTone ? `t-section-page__badge--${section.badgeTone}` : null"
              :data-badge-tone="section.badgeTone"
              data-section-badge
            >
              <span aria-hidden="true">{{ section.badge }}</span>
              <span v-if="section.badgeLabel" class="sr-only">{{ section.badgeLabel }}</span>
            </span>
          </button>
        </div>
      </nav>
      <slot name="rail-footer" />
    </div>

    <section
      v-if="active"
      ref="pane"
      class="t-section-page__pane t-ai-scroll"
      :aria-label="active.label"
      :data-section-pane="active.id"
    >
      <div v-if="isNarrow && $slots['rail-header']" class="t-section-page__narrow-header" data-section-narrow-header>
        <slot name="rail-header" :section="active" :narrow="true" />
      </div>
      <slot v-if="$slots.default" :section="active" :narrow="isNarrow" />
      <slot v-else :name="active.id" :section="active" :narrow="isNarrow" />
    </section>
  </div>
</template>

<style scoped>
.t-section-page {
  display: flex;
  height: 100%;
  min-height: 0;
  min-width: 0;
}
.t-section-page__rail {
  position: relative;
  display: flex;
  flex-direction: column;
  flex: none;
  width: var(--tnzi-ai-section-rail-width, 220px);
  min-height: 0;
  overflow-y: auto;
  border-right: var(--tnzi-ai-border-width, 1px) solid var(--tnzi-ai-border);
}
/* On the content page's gutters (its phone gutters below its 768px default), so
   the header lines up with the toolbar under it. */
.t-section-page__narrow-header {
  padding: var(--tnzi-ai-space-lg) var(--tnzi-ai-page-padding-x, 32px) 0;
}
@media (max-width: 767.98px) {
  .t-section-page__narrow-header {
    padding: var(--tnzi-ai-space-sm) var(--tnzi-ai-page-padding-x-narrow, 16px) 0;
  }
}
.t-section-page__nav {
  display: flex;
  flex-direction: column;
  gap: 14px;
  padding: var(--tnzi-ai-space-sm) 10px 16px;
}
.t-section-page__group {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.t-section-page__group-title {
  padding: 4px 10px 2px;
  overflow: hidden;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: 500;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-section-page__item {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 32px;
  padding: 5px 10px;
  box-sizing: border-box;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: none;
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  text-align: left;
  cursor: pointer;
}
.t-section-page__item:hover {
  background: var(--tnzi-ai-hover);
}
.t-section-page__item.is-active {
  background: var(--tnzi-ai-selected);
  font-weight: 500;
}
.t-section-page__item:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -2px;
}
.t-section-page__item-icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-section-page__item-label {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-section-page__badge {
  position: relative;
  flex: none;
  font-size: var(--tnzi-ai-font-size-2xs);
  color: var(--tnzi-ai-text-tertiary);
  font-weight: 500;
  font-variant-numeric: tabular-nums;
}
.t-section-page__badge--warning,
.t-section-page__badge--danger {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  box-sizing: border-box;
  border-radius: var(--tnzi-ai-radius-pill);
  font-weight: 600;
  line-height: 1;
}
.t-section-page__badge--warning {
  background: var(--tnzi-ai-badge-warning);
  color: var(--tnzi-ai-on-badge-warning);
}
.t-section-page__badge--danger {
  background: var(--tnzi-ai-badge-danger);
  color: var(--tnzi-ai-on-badge-danger);
}
/* The open section: a scroller of its own, so its content page's head sticks to its top. */
.t-section-page__pane {
  position: relative;
  flex: 1;
  min-width: 0;
  min-height: 0;
  overflow-y: auto;
}
</style>
