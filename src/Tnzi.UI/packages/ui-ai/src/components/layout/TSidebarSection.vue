<script setup lang="ts">
/**
 * @experimental
 * TSidebarSection - a titled list in the expanded sidebar: the heading, its
 * actions and the list below it. `TThreadList` (Recents) is built on it, and a
 * list of the application's own in the same sidebar (sessions, jobs) uses it to
 * look and behave the same.
 *
 * - The heading is the sidebar's shared heading style. With `collapsible` (the
 *   default) it is a button that folds the list away, with a chevron that shows
 *   on hover, keyboard focus, or while folded. The fold is remembered under
 *   `storageKey` (one key per list), or held by the page through
 *   `v-model:collapsed`.
 * - Its actions show on hover or keyboard focus (always on a touch screen):
 *   View all (`view-all`), Search, which opens a search field under the heading
 *   and emits `search` as the person types (debounced), Filter, a menu the page
 *   fills (`filterItems`, `filter-select` with the item's id; `filterActive`
 *   shows it applied, with the engaged fill and a dot, even while its menu is
 *   closed and the pointer is elsewhere), the page's own
 *   icon buttons (`actions`, `action`) and New (`add`).
 * - The default slot is the list. It is not rendered while the section is
 *   folded; `#after` is, below it.
 *
 * Opening Search unfolds a folded section. Escape in the field clears and closes it.
 *
 * @example
 * ```vue
 * <TSidebarSection
 *   label="Sessions" storage-key="app:sessions-collapsed" searchable show-view-all
 *   :filter-items="filterItems" @filter-select="applyFilter" @search="find" @view-all="openAll"
 * >
 *   <MySessionRow v-for="s in sessions" :key="s.id" :session="s" />
 * </TSidebarSection>
 * ```
 */
import { computed, nextTick, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { useDebounced } from '@tnzi/core/headless'
import { isImeComposing } from '@tnzi/core/utils'
import { useAiI18n } from '../../i18n/index'
import { vTooltip } from '../../headless/tooltip'
import { readSectionCollapsed, writeSectionCollapsed } from '../../headless/section-fold'
import TActionMenu, { type ActionMenuItem } from '../overlay/TActionMenu.vue'
import type { MenuWidth } from '../overlay/menu-width'

/** An icon button of the page's own among the heading's actions. `label` is its accessible name and tooltip. */
export interface SidebarSectionAction {
  readonly id: string
  readonly icon: string
  readonly label: string
  /** Shown pressed (`aria-pressed`, the engaged fill), for an action that toggles something. */
  readonly pressed?: boolean
}

const props = withDefaults(
  defineProps<{
    /** The heading. `''` for none (the actions still show when there are any). */
    label?: string
    /** The heading folds the list away. */
    collapsible?: boolean
    /** Whether the list is folded. Optional `v-model:collapsed`; unset, the section keeps it (and remembers it under `storageKey`). */
    collapsed?: boolean
    /** Folded at first, when nothing is remembered. */
    defaultCollapsed?: boolean
    /** localStorage key the fold is remembered under: one per list. Unset or `null` keeps it in memory. */
    storageKey?: string | null
    /** A View all action (`view-all`). */
    showViewAll?: boolean
    /** A Search action that opens a search field (`search`). */
    searchable?: boolean
    /** The search field's placeholder and name. Defaults to the locale's "Search conversations". */
    searchPlaceholder?: string
    /** A Filter action opening a menu of these items (`filter-select`); unset, no Filter action. */
    filterItems?: ReadonlyArray<ActionMenuItem>
    /** The Filter action's name and the menu's label. Defaults to the locale's "Filter and group". */
    filterLabel?: string
    /** The Filter menu's width. */
    filterWidth?: MenuWidth
    /**
     * A filter applies (the list is narrowed or rearranged): the Filter action shows
     * engaged, with a dot, at rest too, and its name and tooltip say so.
     */
    filterActive?: boolean
    /** Icon buttons of the page's own, after Filter (`action`). */
    actions?: ReadonlyArray<SidebarSectionAction>
    /** A New action at the end (`add`). */
    showAddButton?: boolean
    /** The New action's name. Defaults to the locale's "New chat". */
    addLabel?: string
  }>(),
  {
    label: '',
    collapsible: true,
    collapsed: undefined,
    defaultCollapsed: false,
    storageKey: null,
    showViewAll: false,
    searchable: false,
    searchPlaceholder: undefined,
    filterItems: undefined,
    filterLabel: undefined,
    filterWidth: 'lg',
    filterActive: false,
    actions: () => [],
    showAddButton: false,
    addLabel: undefined,
  },
)

const emit = defineEmits<{
  'update:collapsed': [collapsed: boolean]
  'view-all': []
  /** The search text changed (trimmed; `''` when cleared or closed). Debounced while typing. */
  search: [keyword: string]
  /** The search field opened or closed. */
  'search-toggle': [open: boolean]
  /** An item of the Filter menu was chosen: its id. */
  'filter-select': [id: string]
  /** One of `actions` was clicked: its id. */
  action: [id: string]
  add: []
}>()

const t = useAiI18n()

// ---------------------------------------------------------------- folding

const localCollapsed = ref(readSectionCollapsed(props.storageKey) ?? props.defaultCollapsed)
const isCollapsed = computed(() => props.collapsible && (props.collapsed ?? localCollapsed.value))

function setCollapsed(next: boolean): void {
  localCollapsed.value = next
  writeSectionCollapsed(props.storageKey, next)
  emit('update:collapsed', next)
}

function toggleCollapsed(): void {
  setCollapsed(!isCollapsed.value)
}

// ---------------------------------------------------------------- search

const searchOpen = ref(false)
const keyword = ref('')
const searchInput = ref<HTMLInputElement | null>(null)
const emitSearch = useDebounced((value: string) => emit('search', value.trim()), 300)

function onSearchInput(event: Event): void {
  const value = (event.target as HTMLInputElement).value
  keyword.value = value
  emitSearch(value)
}

function clearSearch(): void {
  const had = keyword.value !== ''
  keyword.value = ''
  emitSearch.cancel()
  if (had) emit('search', '')
}

async function openSearch(): Promise<void> {
  if (!searchOpen.value) {
    searchOpen.value = true
    emit('search-toggle', true)
  }
  if (isCollapsed.value) setCollapsed(false)
  await nextTick()
  searchInput.value?.focus()
}

function closeSearch(): void {
  clearSearch()
  if (!searchOpen.value) return
  searchOpen.value = false
  emit('search-toggle', false)
}

function toggleSearch(): void {
  if (searchOpen.value) closeSearch()
  else void openSearch()
}

function onSearchKeydown(event: KeyboardEvent): void {
  if (event.key !== 'Escape' || isImeComposing(event)) return
  /* A field that handles Escape claims it, so an overlay under the sidebar does not close too. */
  event.preventDefault()
  closeSearch()
}

// ---------------------------------------------------------------- heading

const filterMenuOpen = ref(false)
const filterText = computed(() => props.filterLabel ?? t.value.recents.filterAndGroup)
const filterName = computed(() => (props.filterActive ? `${filterText.value}, ${t.value.recents.filterApplied}` : filterText.value))
const filterTip = computed(() => (props.filterActive ? `${filterText.value}\n${t.value.recents.filterApplied}` : filterText.value))
const placeholder = computed(() => props.searchPlaceholder ?? t.value.chat.searchThreads)
const hasHead = computed(
  () => Boolean(props.label) || props.showViewAll || props.searchable || props.filterItems !== undefined
    || props.actions.length > 0 || props.showAddButton,
)

defineExpose({
  /** Whether the list is folded. */
  collapsed: isCollapsed,
  /** Folds or unfolds the list, as a click on the heading does. */
  toggle: toggleCollapsed,
  /** Opens the search field (unfolding the list) and focuses it. */
  openSearch,
  /** Clears and closes the search field. */
  closeSearch,
})
</script>

<template>
  <div class="t-sidebar-section" :class="{ 'is-collapsed': isCollapsed }">
    <div
      v-if="hasHead"
      class="t-sidebar-section__head t-sidebar-heading"
      :class="{ 'is-engaged': filterMenuOpen || searchOpen }"
    >
      <button
        v-if="collapsible"
        type="button"
        class="t-sidebar-section__label t-sidebar-heading__label"
        :aria-expanded="!isCollapsed"
        @click="toggleCollapsed"
      >
        <span>{{ label }}</span>
        <Icon
          icon="lucide:chevron-down"
          class="t-sidebar-section__chevron t-sidebar-heading__chevron"
          :class="{ 'is-collapsed': isCollapsed }"
          aria-hidden="true"
        />
      </button>
      <span v-else class="t-sidebar-section__label t-sidebar-heading__label"><span>{{ label }}</span></span>

      <div class="t-sidebar-section__actions">
        <button
          v-if="showViewAll"
          v-tooltip="t.recents.viewAll"
          type="button"
          class="t-sidebar-section__act"
          :aria-label="t.recents.viewAll"
          data-section-action="view-all"
          @click="emit('view-all')"
        >
          <Icon icon="lucide:arrow-up-right" aria-hidden="true" />
        </button>
        <button
          v-if="searchable"
          v-tooltip="t.recents.search"
          type="button"
          class="t-sidebar-section__act"
          :class="{ 'is-on': searchOpen }"
          :aria-label="t.recents.search"
          :aria-pressed="searchOpen"
          data-section-action="search"
          @click="toggleSearch"
        >
          <Icon icon="lucide:search" aria-hidden="true" />
        </button>
        <TActionMenu
          v-if="filterItems"
          v-model:open="filterMenuOpen"
          :items="filterItems"
          :label="filterText"
          :width="filterWidth"
          @select="(id) => emit('filter-select', id)"
        >
          <template #trigger="{ toggle, attrs }">
            <button
              v-tooltip="{ text: filterTip, disabled: filterMenuOpen }"
              type="button"
              class="t-sidebar-section__act"
              :class="{ 'is-on': filterMenuOpen || filterActive, 'is-applied': filterActive }"
              v-bind="attrs"
              :aria-label="filterName"
              data-section-action="filter"
              :data-filter-active="filterActive ? '' : undefined"
              @click="toggle"
            >
              <Icon icon="lucide:sliders-horizontal" aria-hidden="true" />
              <span v-if="filterActive" class="t-sidebar-section__dot" aria-hidden="true" />
            </button>
          </template>
        </TActionMenu>
        <button
          v-for="action in actions"
          :key="action.id"
          v-tooltip="action.label"
          type="button"
          class="t-sidebar-section__act"
          :class="{ 'is-on': action.pressed }"
          :aria-label="action.label"
          :aria-pressed="action.pressed === undefined ? undefined : action.pressed"
          :data-section-action="action.id"
          @click="emit('action', action.id)"
        >
          <Icon :icon="action.icon" aria-hidden="true" />
        </button>
        <button
          v-if="showAddButton"
          v-tooltip="addLabel ?? t.chat.newChat"
          type="button"
          class="t-sidebar-section__act"
          :aria-label="addLabel ?? t.chat.newChat"
          data-section-action="add"
          @click="emit('add')"
        >
          <Icon icon="lucide:plus" aria-hidden="true" />
        </button>
      </div>
    </div>

    <template v-if="!isCollapsed">
      <div v-if="searchable && searchOpen" class="t-sidebar-section__search">
        <Icon icon="lucide:search" class="t-sidebar-section__search-icon" aria-hidden="true" />
        <input
          ref="searchInput"
          :value="keyword"
          type="search"
          class="t-sidebar-section__search-input"
          :placeholder="placeholder"
          :aria-label="placeholder"
          @input="onSearchInput"
          @keydown="onSearchKeydown"
        />
      </div>
      <slot :search-keyword="keyword" />
    </template>

    <slot name="after" />
  </div>
</template>

<style scoped>
.t-sidebar-section {
  display: flex;
  flex-direction: column;
  gap: 1px;
  /* The nav groups' column inset (`.t-sidebar-nav__group`), so rows below a
     heading start at the x of the nav's rows. The space above the heading is
     the sidebar's section gap, the same as above a titled nav group. */
  padding: 0 8px 4px;
  padding-top: var(--tnzi-ai-sidebar-section-gap, 12px);
}
/* First in the sidebar's content area, right under the pinned nav, the
   section opens with the smaller lead gap: the nav's seam already sets it
   apart. Directly first (TChatApp's own list), or first in a wrapper that is
   itself first (a page's `#sidebar-content`). Sections further down, and a
   section under titled nav groups, keep the section gap. */
.t-collapsible-sidebar__content > .t-sidebar-section:first-child,
.t-collapsible-sidebar__content > :first-child > .t-sidebar-section:first-child {
  padding-top: var(--tnzi-ai-sidebar-lead-gap, 4px);
}
/* The heading box, label and chevron are the shared `.t-sidebar-heading`
   style (styles/index.css). The actions are hidden until the heading is
   hovered or holds keyboard focus, so the section does not read as a row of
   buttons; an applied filter stays in view, the reason rows may be missing. */
.t-sidebar-section__actions {
  display: flex;
  align-items: center;
  gap: 2px;
  flex-shrink: 0;
}
.t-sidebar-section__act {
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-sidebar-section__head:hover .t-sidebar-section__act,
.t-sidebar-section__head:has(:focus-visible) .t-sidebar-section__act,
.t-sidebar-section__head.is-engaged .t-sidebar-section__act,
.t-sidebar-section__act.is-applied {
  opacity: 1;
}
@media (hover: none) {
  .t-sidebar-section__act {
    opacity: 1;
  }
}
.t-sidebar-section__act {
  position: relative;
  width: 24px;
  height: 24px;
  border: none;
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  border-radius: var(--tnzi-ai-control-radius-tiny);
  cursor: pointer;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
.t-sidebar-section__act:hover,
.t-sidebar-section__act.is-on {
  background: var(--tnzi-ai-sidebar-hover);
  color: var(--tnzi-ai-text);
}
/* The applied filter's dot, at the icon's top right. */
.t-sidebar-section__dot {
  position: absolute;
  top: 3px;
  right: 3px;
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--tnzi-ai-accent);
  box-shadow: 0 0 0 1.5px var(--tnzi-ai-sidebar-bg);
  pointer-events: none;
}
.t-sidebar-section__search {
  position: relative;
  margin: 2px 0 6px;
}
.t-sidebar-section__search-icon {
  position: absolute;
  left: 10px;
  top: 50%;
  transform: translateY(-50%);
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  pointer-events: none;
}
.t-sidebar-section__search-input {
  width: 100%;
  height: 32px;
  padding: 0 10px 0 30px;
  border-radius: var(--tnzi-ai-radius-control);
  border: 1px solid var(--tnzi-ai-border);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  outline: none;
}
.t-sidebar-section__search-input:focus {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}
</style>
