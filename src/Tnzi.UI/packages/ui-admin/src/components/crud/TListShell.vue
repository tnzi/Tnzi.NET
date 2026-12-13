<template>
  <div class="t-list-shell" :class="`t-list-shell--${mode}`">
    <!-- 桌面搜索簇（关键字框 + 搜索 + 高级搜索）只定义这一次，挂在三处之一：
         头部在时挂进头部卡右侧；头部关掉、身处 TTabsPage 某个页签且是该页签唯一的
         可搜索列表时，传送进 TTabsPage 的页头栏右侧；其余头部关掉的情形挂进列表卡
         工具栏左侧。各处同一份按钮类型、图标与尺寸，用户看到的是同一个入口，而不是
         几套控件。没有外层元素，所以在工具栏里它的成员与其余过滤项同属一行，窄时一起换行。 -->
    <DefineDesktopSearch>
      <!-- showDefaultSearch=false 只隐藏关键词框(后端无自由文本查询的页面),
           searchFields 驱动的 Advanced 仍保留 -->
      <template v-if="showDefaultSearch">
        <NInput
          v-model:value="simpleQuery"
          size="small"
          clearable
          :placeholder="searchPlaceholder ?? t('admin.crud.searchPlaceholder')"
          class="t-list-shell__search-input"
          @keydown.enter="onSimpleSearch"
          @clear="onSimpleClear"
        >
          <template #prefix><TSvgIcon icon="mdi:magnify" :size="16" /></template>
        </NInput>
        <NButton size="small" type="primary" class="t-list-shell__search-submit" @click="onSimpleSearch">
          {{ t('admin.crud.search') }}
        </NButton>
      </template>
      <NButton
        v-if="hasAdvanced"
        size="small"
        tertiary
        class="t-list-shell__adv-toggle"
        @click="advancedOpen = true"
      >
        <template #icon><TSvgIcon icon="mdi:filter-variant" :size="16" /></template>
        {{ t('admin.crud.advancedSearch') }}
      </NButton>
    </DefineDesktopSearch>
    <!-- 手机端搜索开关与下展面板各定义一次，与桌面搜索簇挂在同样的三处之一，
         各处同一份表单与行为。 -->
    <DefineMobileToggles>
      <div class="t-list-shell__search t-list-shell__search--mobile">
        <NButton
          v-if="showDefaultSearch"
          size="small"
          :type="mobilePanel === 'keyword' ? 'primary' : 'default'"
          :tertiary="mobilePanel !== 'keyword'"
          circle
          class="t-list-shell__search-icon"
          :aria-label="t('admin.crud.search')"
          @click="toggleMobilePanel('keyword')"
        >
          <template #icon><TSvgIcon icon="mdi:magnify" :size="18" /></template>
        </NButton>
        <NButton
          v-if="hasAdvanced"
          size="small"
          :type="mobilePanel === 'advanced' ? 'primary' : 'default'"
          :tertiary="mobilePanel !== 'advanced'"
          class="t-list-shell__adv-toggle"
          @click="toggleMobilePanel('advanced')"
        >
          <template #icon><TSvgIcon icon="mdi:filter-variant" :size="16" /></template>
          {{ t('admin.crud.advancedSearch') }}
        </NButton>
      </div>
    </DefineMobileToggles>
    <DefineMobilePanel v-slot="{ placement }">
      <div class="t-list-shell__mobile-search" :class="`t-list-shell__mobile-search--${placement}`">
        <template v-if="mobilePanel === 'keyword'">
          <NInput
            ref="mobileKeywordRef"
            v-model:value="simpleQuery"
            clearable
            :placeholder="searchPlaceholder ?? t('admin.crud.searchPlaceholder')"
            class="t-list-shell__mobile-field"
            @keydown.enter="onSimpleSearch"
            @clear="onSimpleClear"
          >
            <template #prefix><TSvgIcon icon="mdi:magnify" :size="16" /></template>
          </NInput>
          <div class="t-list-shell__mobile-actions">
            <NButton type="primary" class="t-list-shell__mobile-submit" @click="onSimpleSearch">
              {{ t('admin.crud.search') }}
            </NButton>
          </div>
        </template>
        <template v-else>
          <TCrudSearchAdvanced
            ref="mobileAdvRef"
            :state="props.state"
            :search-fields="searchFields"
            :translate="translate"
            hide-submit
            labeled
          />
          <div class="t-list-shell__mobile-actions">
            <NButton class="t-list-shell__mobile-reset" @click="onMobileAdvReset">
              {{ t('admin.crud.reset') }}
            </NButton>
            <NButton type="primary" class="t-list-shell__mobile-submit" @click="onMobileAdvSearch">
              {{ t('admin.crud.search') }}
            </NButton>
          </div>
        </template>
      </div>
    </DefineMobilePanel>

    <!-- ── WHITE page-header card ──
         Left: icon + title + ⓘ help. Right (#actions): the keyword search
         (small) + Advanced toggle. The advanced grid drops below the bar,
         still inside this white card. Consumers can replace the whole
         header via the #header slot, or drop it entirely with
         `:show-header="false"` (e.g. when the shell is embedded inside a
         page that already owns the single title bar). -->
    <slot v-if="props.showHeader && $slots.header" name="header" />
    <NCard
      v-else-if="props.showHeader"
      :bordered="false"
      size="small"
      class="t-list-shell__header-card t-surface-card"
    >
      <TPageHeader
        :title="props.title"
        :icon="props.icon"
        :help="props.titleHelp"
        :help-title="props.titleHelpTitle"
        :inline-actions="bp.isSm.value"
        :translate="props.translate"
      >
        <template v-if="showSearchUi && !hideSimpleMode" #actions>
          <!-- Desktop / tablet: inline keyword input + Advanced opens a right
               drawer. -->
          <div v-if="!bp.isSm.value" class="t-list-shell__search">
            <ReuseDesktopSearch />
          </div>

          <!-- Phone: title stays left; the right shows a 🔍 toggle (+ an
               Advanced toggle when there are advanced fields). Tapping either
               expands its form downward inside this white card. -->
          <ReuseMobileToggles v-else />
        </template>
      </TPageHeader>

      <!-- Phone downward-expanding search panel - one field per row, the
           action buttons pinned to the right of their own row. -->
      <ReuseMobilePanel v-if="bp.isSm.value && mobilePanel !== 'none'" placement="header" />

      <!-- Desktop advanced drawer (phones use the inline panel above). -->
      <TCrudSearchDrawer
        v-if="hasAdvanced && !bp.isSm.value"
        v-model:show="advancedOpen"
        :state="props.state"
        :search-fields="searchFields"
        :translate="translate"
      />
    </NCard>

    <!-- 搜索在 TTabsPage 页头时传送过去：桌面是搜索簇，手机是图标开关，
         展开的表单进页头栏下方（仍在页头卡内）。 -->
    <Teleport v-if="searchInTabsHeader && tabsHeaderActions" :to="tabsHeaderActions">
      <ReuseMobileToggles v-if="bp.isSm.value" />
      <div v-else class="t-list-shell__search"><ReuseDesktopSearch /></div>
    </Teleport>
    <Teleport
      v-if="searchInTabsHeader && tabsHeaderPanel && bp.isSm.value && mobilePanel !== 'none'"
      :to="tabsHeaderPanel"
    >
      <ReuseMobilePanel placement="tabs-header" />
    </Teleport>

    <!-- 头部关掉时抽屉挂在外层：它原本嵌在头部卡里，会随头部一起消失。 -->
    <TCrudSearchDrawer
      v-if="showInlineSearch && hasAdvanced && !bp.isSm.value"
      v-model:show="advancedOpen"
      :state="props.state"
      :search-fields="searchFields"
      :translate="translate"
    />

    <!-- Consumer custom search area (full replacement). -->
    <NCard
      v-if="$slots.search"
      :bordered="false"
      size="small"
      class="t-list-shell__search-card t-surface-card"
    >
      <slot name="search" />
    </NCard>

    <!-- Optional KPI strip - sits between the white header card and the list
         card (content-page standard: header → KPI row → list). Typically a
         `TKpiRow` of `TKpiCard`s. -->
    <div v-if="$slots.kpis" class="t-list-shell__kpis">
      <slot name="kpis" />
    </div>

    <slot
      v-if="props.state.error.value"
      name="error"
      :error="props.state.error.value"
      :retry="() => props.state.refresh()"
      :dismiss="() => props.state.dismissError()"
    >
      <NAlert
        type="error"
        class="t-list-shell__error"
        :title="t('admin.crud.fetchError')"
        closable
        @close="props.state.dismissError"
      >
        <div class="t-list-shell__error-body">
          <span class="t-list-shell__error-msg">{{ props.state.error.value.message }}</span>
          <NButton size="small" tertiary @click="() => props.state.refresh()">
            {{ t('admin.crud.retry') }}
          </NButton>
        </div>
      </NAlert>
    </slot>

    <!-- ── LIST card ──
         Toolbar (#header-extra): create / refresh / export / import /
         column-settings (#toolbar) - these stay in the list container.
         Optional left filters via #toolbarLeft. -->
    <NCard
      :bordered="false"
      size="small"
      class="t-list-shell__list-card t-surface-card"
    >
      <!-- Toolbar row inside the list container: left filters + right
           action buttons (create / refresh / export / import / columns).
           Rendered in the card content (not the NCard header) so it shows
           reliably even without a card title. Only rendered when it has
           something to show - a list with no actions/filters skips it
           entirely (no empty gap above the table). -->
      <div v-if="hasToolbar" class="t-list-shell__toolbar">
        <div class="t-list-shell__toolbar-left">
          <!-- 头部关掉、又没有 TTabsPage 页头可去时（不在页签里，或页签里有不止一个
               可搜索列表），搜索入口补到工具栏里：否则 `searchFields` 会随头部一起消失，
               而那是框架承诺过的能力。手机上换成与头部同一套图标开关，表单在工具栏
               下方展开；桌面仍是内联关键字框 + Advanced 抽屉。 -->
          <ReuseMobileToggles v-if="searchInToolbar && bp.isSm.value" />
          <ReuseDesktopSearch v-else-if="searchInToolbar" />
          <slot name="toolbarLeft" />
        </div>
        <div class="t-list-shell__actions">
          <slot name="primary">
            <NButton
              v-if="showCreate && props.state.canCreate !== false"
              type="primary"
              tertiary
              size="small"
              class="t-list-shell__action t-list-shell__create"
              @click="props.state.openCreate"
            >
              <template #icon><TSvgIcon icon="mdi:plus" :size="16" /></template>
              {{ createLabel }}
            </NButton>
          </slot>
          <NButton v-if="showExport" tertiary size="small" class="t-list-shell__action" @click="onExport">
            <template #icon><TSvgIcon icon="mdi:download-outline" :size="16" /></template>
            {{ t('admin.crud.export') }}
          </NButton>
          <NButton v-if="showImport" tertiary size="small" class="t-list-shell__action" @click="onImport">
            <template #icon><TSvgIcon icon="mdi:upload-outline" :size="16" /></template>
            {{ t('admin.crud.import') }}
          </NButton>
          <slot name="toolbarRight" />
          <NTooltip v-if="showRefresh" placement="top" :delay="600">
            <template #trigger>
              <NButton
                tertiary
                size="small"
                class="t-list-shell__action t-list-shell__refresh t-crud-toolbar__refresh t-list-shell__trailing-icon"
                :aria-label="t('admin.crud.refresh')"
                @click="onRefresh"
              >
                <template #icon><TSvgIcon icon="mdi:refresh" :size="16" /></template>
              </NButton>
            </template>
            {{ t('admin.crud.refresh') }}
          </NTooltip>
          <slot name="toolbar" />
        </div>
      </div>

      <ReuseMobilePanel
        v-if="searchInToolbar && bp.isSm.value && mobilePanel !== 'none'"
        placement="toolbar"
      />

      <div class="t-list-shell__body">
        <slot name="renderer" />
      </div>

      <div class="t-list-shell__footer">
        <div class="t-list-shell__footer-left">
          <template v-if="showBatch && !batchSelectionEmpty">
            <slot name="batchActions" :selected-ids="props.state.batchActions.selectedIds.value" />
            <NPopconfirm v-if="props.state.canDelete !== false" @positive-click="onBatchDelete">
              <template #trigger>
                <NButton type="error" size="small" ghost>
                  <template #icon><TSvgIcon icon="mdi:trash-can-outline" :size="14" /></template>
                  {{ t('admin.crud.batchDelete') }} ({{ props.state.batchActions.selectedCount.value }})
                </NButton>
              </template>
              {{ batchDeleteConfirmText }}
            </NPopconfirm>
            <NButton size="small" @click="props.state.batchActions.clear">
              <template #icon><TSvgIcon icon="mdi:close-circle-outline" :size="14" /></template>
              {{ t('admin.crud.unselectAll') }}
            </NButton>
          </template>
        </div>
        <TListPager
          v-if="showPagination"
          :page="props.state.query.value.pageIndex"
          :page-size="props.state.query.value.pageSize"
          :item-count="props.state.total.value"
          :cursor="props.state.paging === 'cursor'"
          :has-next="props.state.hasNextPage?.value ?? false"
          :translate="t"
          @update:page="props.state.setPage"
          @update:page-size="props.state.setPageSize"
        />
      </div>
    </NCard>

    <!-- Mounted whenever it can open on something: create, edit, or a view.
         View is not permission-gated and, without a #detail slot, renders the
         #form slot read-only here, so a page with #form needs the modal even
         for a reader who may neither create nor update. -->
    <TFormModal
      v-if="props.state.canCreate !== false || props.state.canUpdate !== false || !!$slots.detail || !!$slots.form"
      :state="formModalState"
      :title="modalTitle"
      :translate="props.translate"
      :width="formModalWidth"
      :skip-view-mode="!!$slots.detail"
      :footer-switch="props.state.formFooterSwitch"
      @submit="props.state.submit"
    >
      <template #default="{ formData, mode: m }">
        <slot name="form" :form-data="castFormData(formData)" :mode="m" />
      </template>
      <template #footer><slot name="formFooter" /></template>
    </TFormModal>

    <!-- Read-only VIEW drawer. Same `formModal` open-state as create/edit (so it
         is deep-linkable + Back-closeable for free), but a different chrome:
         `view` action → this right drawer with the page's `#detail` body;
         create/edit → the modal above. Rendered only when the page supplies a
         `#detail` slot - otherwise `view` stays in the form modal (back-compat). -->
    <TDrawerShell
      v-if="$slots.detail"
      :show="props.state.formModal.visible.value && renderedDetail.mode.value === 'view'"
      :width="detailWidth"
      :title="detailTitleText"
      @update:show="(v: boolean) => { if (!v) props.state.formModal.close() }"
    >
      <slot
        name="detail"
        :data="castFormData(renderedDetail.formData.value)"
        :mode="renderedDetail.mode.value"
      />
      <template v-if="$slots.detailFooter" #footer>
        <slot name="detailFooter" :data="castFormData(renderedDetail.formData.value)" />
      </template>
    </TDrawerShell>
  </div>
</template>

<script setup lang="ts" generic="T, TId extends string | number = string | number">
import { computed, inject, nextTick, onBeforeUnmount, provide, ref, useSlots, watch } from 'vue'
import { NAlert, NButton, NCard, NInput, NPopconfirm, NTooltip } from 'naive-ui'
import TListPager from '../data/TListPager.vue'
import { TSvgIcon } from '@tnzi/ui'
import { downloadBlob } from '@tnzi/core/utils'
import TFormModal from './TFormModal.vue'
import TDrawerShell from '../overlay/TDrawerShell.vue'
import type { DrawerWidth, OverlayWidth } from '../overlay/overlay-width'
import TCrudSearchDrawer from './TCrudSearchDrawer.vue'
import TCrudSearchAdvanced from './TCrudSearchAdvanced.vue'
import TPageHeader from '../layout/TPageHeader.vue'
import { TABS_PAGE_PANE } from '../layout/tabs-page-search'
import type { UseCrudPageReturn } from '../../headless/useCrudPage'
import { useRetainedFormState } from '../../headless/useFormModal'
import type { UseFormModalReturn, FormModalMode } from '../../headless/useFormModal'
import type { FormSchemaItem } from '../forms/TSchemaForm'
import { useBreakpoint } from '../../headless/useBreakpoint'
import { createReusableTemplate } from '@vueuse/core'
import { maybeTranslateKey } from '../../i18n/translate'
import { LIST_CREATE_TEXT_KEY } from '../../headless/useEmptyCreateCta'

export interface TListShellProps<T, TId extends string | number = string | number> {
  state: UseCrudPageReturn<T, TId>
  title?: string
  icon?: string
  /** `page` (default) flex-fills the page height; `container` is content-sized for embedding. */
  mode?: 'page' | 'container'
  /** When false the whole white header card (TPageHeader + search) is not
      rendered - for shells nested inside a page that already owns the single
      title bar (otherwise TPageHeader falls back to the route meta title and
      renders a duplicate bar). Default true. */
  showHeader?: boolean
  showSearch?: boolean
  showDefaultSearch?: boolean
  searchFields?: FormSchemaItem[]
  searchPlaceholder?: string
  /** When true (and searchFields exist), opens the advanced-search drawer immediately on mount. */
  defaultAdvancedMode?: boolean
  hideSimpleMode?: boolean
  showCreate?: boolean
  /**
   * The create button's label, naming what it creates ("New application"),
   * already translated. Also the label of the empty list's create button.
   * Default the generic "New".
   */
  createText?: string
  showExport?: boolean
  showImport?: boolean
  showRefresh?: boolean
  showBatch?: boolean
  showPagination?: boolean
  formModalWidth?: OverlayWidth
  /** Width of the read-only view drawer (the `#detail` slot). Default 640.
      Accepts a string (e.g. `'100vw'`) for responsive full-screen on phones. */
  detailWidth?: DrawerWidth
  /** Title for the view drawer, derived from the viewed record. */
  detailTitle?: (data: T) => string
  titleHelp?: string
  titleHelpTitle?: string
  translate?: (key: string) => string
}

const props = withDefaults(defineProps<TListShellProps<T, TId>>(), {
  title: undefined,
  icon: undefined,
  mode: 'page',
  showHeader: true,
  showSearch: true,
  showDefaultSearch: true,
  searchFields: undefined,
  searchPlaceholder: undefined,
  defaultAdvancedMode: false,
  hideSimpleMode: false,
  showCreate: true,
  createText: undefined,
  showExport: false,
  showImport: false,
  showRefresh: true,
  showBatch: true,
  showPagination: true,
  formModalWidth: 560,
  detailWidth: 640,
  detailTitle: undefined,
  titleHelp: undefined,
  titleHelpTitle: undefined,
  translate: undefined,
})

defineSlots<{
  header?: () => unknown
  kpis?: () => unknown
  search?: () => unknown
  primary?: () => unknown
  toolbar?: () => unknown
  toolbarLeft?: () => unknown
  toolbarRight?: () => unknown
  batchActions?: (props: { selectedIds: TId[] }) => unknown
  renderer?: () => unknown
  error?: (props: { error: Error; retry: () => Promise<void>; dismiss: () => void }) => unknown
  form?: (props: { formData: Partial<T> | null; mode: FormModalMode | null }) => unknown
  formFooter?: () => unknown
  detail?: (props: { data: Partial<T> | null; mode: FormModalMode | null }) => unknown
  detailFooter?: (props: { data: Partial<T> | null }) => unknown
}>()

const bp = useBreakpoint()
const slots = useSlots()
const [DefineDesktopSearch, ReuseDesktopSearch] = createReusableTemplate()
const [DefineMobileToggles, ReuseMobileToggles] = createReusableTemplate()
const [DefineMobilePanel, ReuseMobilePanel] = createReusableTemplate<{
  placement: 'header' | 'toolbar' | 'tabs-header'
}>()

function t(key: string): string {
  return props.translate ? props.translate(key) : key
}

const createLabel = computed(() => props.createText || t('admin.crud.create'))
provide(LIST_CREATE_TEXT_KEY, () => props.createText || undefined)

// The list-card toolbar renders only when it has at least one action or
// filter - otherwise it's skipped so the table doesn't get an empty gap
// above it. The card content owns its own top inset (CSS), independent of
// whether this toolbar exists.
/**
 * 头部被关掉（`showHeader=false`，tab 内嵌列表的标准用法）时，搜索入口要另找位置：
 * TTabsPage 的页头（`searchInTabsHeader`）或本列表的工具栏（`searchInToolbar`）。
 * 头部在时不另找：那会渲染出两个搜索框。
 */
const showInlineSearch = computed(
  () => !props.showHeader && props.showSearch !== false && (props.showDefaultSearch !== false || hasAdvanced.value),
)

const hasToolbar = computed(
  () =>
    searchInToolbar.value ||
    !!slots.toolbarLeft ||
    !!slots.primary ||
    !!slots.toolbar ||
    !!slots.toolbarRight ||
    (props.showCreate && props.state.canCreate !== false) ||
    props.showRefresh ||
    props.showExport ||
    props.showImport,
)

// ── Search (in the white header card) ──────────────────────────────
const showSearchUi = computed(() => props.showSearch && (!!props.searchFields || props.showDefaultSearch))
const hasAdvanced = computed(() => !!props.searchFields?.length)

// ── Search in the enclosing TTabsPage's header (see layout/tabs-page-search.ts) ──
// A header-less list in a tab pane registers as searchable; when it is the only
// one in its pane it claims the page header, and the search goes there while
// its tab is active. Otherwise (no pane, an overlay, several searchable lists
// in the pane) the search stays in this list's toolbar.
const tabsPane = inject(TABS_PAGE_PANE, null)
const tabsSearchToken = Symbol('t-list-shell-search')
if (tabsPane) {
  watch(
    showInlineSearch,
    (searchable) => (searchable ? tabsPane.register(tabsSearchToken) : tabsPane.unregister(tabsSearchToken)),
    { immediate: true },
  )
  onBeforeUnmount(() => tabsPane.unregister(tabsSearchToken))
}
const claimsTabsHeader = computed(() => !!tabsPane && tabsPane.owner() === tabsSearchToken)
/** The search renders in the TTabsPage header (only while this list's tab is the active one). */
const searchInTabsHeader = computed(() => claimsTabsHeader.value && !!tabsPane?.isActive())
/** The search renders at the left of this list's own toolbar. */
const searchInToolbar = computed(() => showInlineSearch.value && !claimsTabsHeader.value)
const tabsHeaderActions = computed(() => tabsPane?.actionsTarget() ?? null)
const tabsHeaderPanel = computed(() => tabsPane?.panelTarget() ?? null)

const simpleQuery = ref<string>(props.state.query.value.searchText ?? '')
const advancedOpen = ref(props.defaultAdvancedMode && !!props.searchFields?.length)
// Phone search panel state: 'none' | 'keyword' | 'advanced'. When
// `defaultAdvancedMode` is set (and fields exist) the advanced panel opens
// immediately, mirroring the desktop drawer's auto-open.
const mobilePanel = ref<'none' | 'keyword' | 'advanced'>(
  props.defaultAdvancedMode && !!props.searchFields?.length ? 'advanced' : 'none',
)
const mobileAdvRef = ref<{ apply: () => void; reset: () => void } | null>(null)
// The mobile keyword NInput - focused when the user taps 🔍 so the keyboard
// pops immediately (this is a user-initiated expand, not an auto-open surprise).
const mobileKeywordRef = ref<{ focus: () => void } | null>(null)
function toggleMobilePanel(mode: 'keyword' | 'advanced'): void {
  mobilePanel.value = mobilePanel.value === mode ? 'none' : mode
  if (mode === 'keyword' && mobilePanel.value === 'keyword') {
    void nextTick(() => mobileKeywordRef.value?.focus())
  }
}
function onMobileAdvSearch(): void {
  mobileAdvRef.value?.apply()
}
function onMobileAdvReset(): void {
  mobileAdvRef.value?.reset()
}
// Collapse the phone panel when widening back to desktop, so returning to a
// narrow width starts from the icon toggles again.
watch(
  () => bp.isSm.value,
  (narrow) => {
    if (!narrow) mobilePanel.value = 'none'
  },
)
function onSimpleSearch(): void {
  props.state.setSearch(simpleQuery.value)
  void props.state.refresh()
}
function onSimpleClear(): void {
  simpleQuery.value = ''
  props.state.setSearch('')
  void props.state.refresh()
}

const formModalState = computed(
  () => props.state.formModal as unknown as UseFormModalReturn<unknown>,
)

// The overlay chrome owned by THIS component (the view drawer + both titles)
// renders the retained pair rather than the live refs, so closing does not
// repaint the body from a null record while the leave transition is still
// running. See `useRetainedFormState`; identical to the live refs while open.
// (`TFormModal` retains its own - it owns the create/edit body.)
const renderedDetail = useRetainedFormState(props.state.formModal)
function castFormData(data: unknown): Partial<T> | null {
  return data as Partial<T> | null
}

// The view drawer renders only when the page supplies a `#detail` body - gated
// in the template via the reactive `$slots.detail` (a `computed(() => slots.x)`
// would NOT re-evaluate when a conditional slot appears, so use `$slots`
// directly). Its title is derived from the viewed record via `detailTitle`.
const detailTitleText = computed(() => {
  const d = renderedDetail.formData.value
  return props.detailTitle && d ? props.detailTitle(d as T) : ''
})

function onRefresh(): void {
  void props.state.refresh()
}
async function onExport(): Promise<void> {
  let blob: Blob | null
  try {
    blob = await props.state.exportAll()
  } catch {
    // `exportAll` runs the bridge through runWithErrorHandling, which has
    // already toasted the server's reason (row cap, "narrow the filter", 403)
    // and re-thrown. Nothing else listens for the rejection, so stop it here.
    return
  }
  // Named after the title as the header shows it: a page passes a locale key
  // there, and the file used to be saved as "title.csv".
  const name = props.title ? maybeTranslateKey(props.translate, props.title, props.title) : 'export'
  if (blob) downloadBlob(blob, `${name}.csv`)
}
const DEFAULT_IMPORT_ACCEPT = '.csv,.xlsx,.json'
async function importPicked(file: File): Promise<void> {
  try {
    await props.state.importFile(file)
  } catch {
    // `importFile` runs the bridge through runWithErrorHandling, which has
    // already toasted the server's reason and re-thrown. Nothing else listens
    // for the rejection, so stop it here (same as onExport above).
  }
}
function onImport(): void {
  if (typeof document === 'undefined') return
  const input = document.createElement('input')
  input.type = 'file'
  // What the page's importData reads (`importAccept`), else the historical set.
  input.accept = props.state.importAccept || DEFAULT_IMPORT_ACCEPT
  input.onchange = (e: Event) => {
    const file = (e.target as HTMLInputElement).files?.[0]
    if (file) void importPicked(file)
  }
  input.click()
}

const batchSelectionEmpty = computed(() => props.state.batchActions.selectedCount.value === 0)
const batchDeleteConfirmText = computed(() => {
  const count = props.state.batchActions.selectedCount.value
  const tpl = t('admin.crud.confirmBatchDelete')
  if (tpl && tpl !== 'admin.crud.confirmBatchDelete') return tpl.replace('{n}', String(count))
  return t('admin.crud.confirmDelete')
})
async function onBatchDelete(): Promise<void> {
  const ids = props.state.batchActions.selectedIds.value
  if (ids.length === 0) return
  try {
    await props.state.handleDelete(ids as TId[])
  } catch {
    // handleDelete reports a refusal itself (toast or the page's onError) and
    // then rethrows; the popconfirm that fired this has nothing to add.
  }
}

const modalTitle = computed(() => {
  const mode = renderedDetail.mode.value
  return mode ? t(`admin.crud.${mode}Title`) : ''
})

// The footer pager itself lives in `TListPager` so pages that do not ride this
// shell get the same one instead of reproducing it from a bare NPagination.
</script>

<style scoped>
/* Spacing convention: ONE 12px scale. Cards carry a single uniform 12px
   inset; vertical rhythm comes from flex-column `gap` (gap-y), NOT per-child
   padding/margin; cards are separated by the root `gap`. */
.t-list-shell {
  /* One width for the keyword box, in the header and in the toolbar alike. */
  --t-list-shell-keyword-width: 260px;
  display: flex;
  flex-direction: column;
  gap: 12px;
  width: 100%;
}
.t-list-shell--page {
  height: 100%;
  min-height: 0;
  /* `clip` rather than `hidden` so the clip region can be pushed out by the
     card gutter. A card's chrome - the hairline, the selection ring, the drop
     shadow - lives OUTSIDE its border box, and these cards are exactly as wide
     as this element, so `hidden` cropped all of it flush at the left and right
     edges: the hairline that is supposed to separate the card from the page
     canvas was the first casualty. `overflow-clip-margin` moves the boundary
     without moving anything (measured: identical box heights, no page
     overflow), which padding here could not do - padding would inset all three
     cards and put list pages out of line with every other page. */
  overflow: clip;
  overflow-clip-margin: var(--tnzi-surface-card-gutter);
}
.t-list-shell--container {
  height: auto;
}

/* Card chrome shared by every card in the shell. */
.t-list-shell__header-card,
.t-list-shell__search-card,
.t-list-shell__list-card {
  border-radius: var(--tnzi-admin-radius-md, 8px);
  /* Card tier - one pair for every container that sits on the page canvas.
     See the surface tiers in `@tnzi/ui/styles/variables.css`. */
  border: var(--tnzi-surface-card-border);
  box-shadow: var(--tnzi-surface-card-shadow);
}
.t-list-shell__header-card,
.t-list-shell__search-card { flex-shrink: 0; }

/* One uniform 12px inset for every card in the shell. */
.t-list-shell__header-card :deep(.n-card-content),
.t-list-shell__search-card :deep(.n-card-content),
.t-list-shell__list-card :deep(.n-card-content) {
  padding: 12px;
}
/* The list card's content is a flex column whose vertical rhythm is owned by
   `gap` (gap-y) - toolbar / body / footer add no padding or margin of their
   own. */
.t-list-shell__list-card :deep(.n-card-content) {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

/* List card fills the page; its content scrolls internally (table owns the
   scroll, footer stays pinned). */
.t-list-shell--page .t-list-shell__list-card {
  flex: 1 1 auto;
  min-height: 0;
  overflow: hidden;
  display: flex;
  flex-direction: column;
}
.t-list-shell--page .t-list-shell__list-card :deep(.n-card-content) {
  flex: 1 1 auto;
  min-height: 0;
  overflow: hidden;
}
.t-list-shell--page .t-list-shell__body {
  flex: 1 1 auto;
  min-height: 0;
  display: flex;
  flex-direction: column;
  overflow: hidden;
}

.t-list-shell__kpis { flex-shrink: 0; }

.t-list-shell__error { flex-shrink: 0; }
.t-list-shell__error-body { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
.t-list-shell__error-msg { word-break: break-word; flex: 1 1 auto; }

/* Toolbar + footer carry no own padding/margin - card inset + flex gap space them. */
.t-list-shell__toolbar {
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
}
.t-list-shell__toolbar-left { display: flex; flex: 1 1 auto; align-items: center; gap: 8px; min-width: 0; }
.t-list-shell__footer {
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.t-list-shell__footer-left { display: flex; align-items: center; gap: 8px; min-height: 28px; min-width: 0; }
.t-list-shell__actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; justify-content: flex-end; }
.t-list-shell__action { font-weight: 400; }
/* naive 的 primary + tertiary 按钮把主色原样当字色画在浅灰底上，浅色主色（亮黄之类）
   几乎看不见。字色换成主题给的「主色作文字」令牌，它保证在浅/深表面上 4.5:1 可读，
   本来就够深的主色取值不变。 */
.t-list-shell__create :deep(.n-button__content),
.t-list-shell__create :deep(.n-button__icon) { color: var(--tnzi-primary-text, var(--tnzi-primary)); }
/* Trailing icon-only buttons (Refresh / Columns) keep the same `tertiary`
   background as the adjacent text buttons (Export / Import) - they are NOT
   bare icons. A slightly tighter horizontal padding makes them read as
   compact square buttons while still carrying the button surface. */
.t-list-shell__trailing-icon { padding-inline: 8px; }

/* Header-card search cluster (right of the page header bar). */
.t-list-shell__search { display: flex; align-items: center; gap: 8px; flex-wrap: nowrap; }
.t-list-shell__search--mobile { gap: 6px; }
/* 关键字框在头部与工具栏同一宽度，放得下一句正常的提示语（如「搜索应用名、项目、域名」）；
   所在行变窄时先收缩它（下限 140px），再让按钮换行。 */
.t-list-shell__search-input {
  flex: 0 1 var(--t-list-shell-keyword-width);
  width: var(--t-list-shell-keyword-width);
  min-width: 140px;
  max-width: 100%;
}
.t-list-shell__adv-toggle :deep(.n-button__content) { color: var(--tnzi-base-text-muted, #6b7280); }
.t-list-shell__adv-toggle:hover :deep(.n-button__content) { color: var(--tnzi-primary-text, var(--tnzi-primary)); }

/* Phone downward-expanding search panel - one field per row, action buttons
   pinned right on their own row. Sits below the page-header bar, separated by
   a hairline so it reads as a distinct zone of the white header card. */
.t-list-shell__mobile-search {
  display: flex;
  flex-direction: column;
  gap: 12px;
  margin-top: 12px;
  padding-top: 12px;
  border-top: 1px solid var(--tnzi-border, #eef0f3);
}
/* 在列表卡里时由卡片内容的 gap 负责与工具栏的间距，不再叠一层 margin。 */
.t-list-shell__mobile-search--toolbar { flex-shrink: 0; margin-top: 0; }
/* 在 TTabsPage 页头卡里时，页头自身的纵向 gap(8px) 已经隔开了一段，补足到与列表页头部相同的 12px。 */
.t-list-shell__mobile-search--tabs-header { margin-top: 4px; }
.t-list-shell__mobile-field { width: 100%; }
.t-list-shell__mobile-actions {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
}
.t-list-shell__mobile-submit { min-width: 88px; }

@media (max-width: 640px) {
  .t-list-shell__footer { flex-direction: column; align-items: stretch; gap: 12px; }
  .t-list-shell__footer-left { justify-content: center; flex-wrap: wrap; }
  .t-list-shell__actions { flex-wrap: nowrap; overflow-x: auto; -webkit-overflow-scrolling: touch; scrollbar-width: none; }
  .t-list-shell__actions::-webkit-scrollbar { display: none; }
  .t-list-shell__search { flex-wrap: wrap; }
}
</style>
