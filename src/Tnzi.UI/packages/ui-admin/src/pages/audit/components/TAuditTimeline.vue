<template>
  <div class="t-audit-timeline">
    <!-- Filter toolbar - flush on the parent card surface (Logs/Operations
         wrap this in a `TContentPage card scroll="fill"`, so the white surface
         and fill-height come from the shell; this component just fills it). -->
    <div class="t-audit-timeline__filters">
      <TUserSelector
        :value="filters.userId ?? null"
        :fetcher="userFetcher"
        :placeholder="t('filters.userName')"
        size="small"
        class="!w-190px max-w-full"
        @update:value="onUserFilterChange"
      />
      <NInput
        v-model:value="filters.functionName"
        :placeholder="t('filters.functionName')"
        clearable
        size="small"
        class="!w-190px max-w-full"
        @keyup.enter="loadFirst"
      />
      <NSelect
        v-model:value="filters.resultType"
        :options="resultOptions"
        :placeholder="t('filters.resultType')"
        clearable
        size="small"
        class="!w-150px max-w-full"
      />
      <NDatePicker
        v-model:value="dateRange"
        type="daterange"
        clearable
        size="small"
        class="!w-260px max-w-full"
      />
      <NButton type="primary" size="small" :loading="loading" @click="loadFirst">
        <template #icon><TSvgIcon icon="mdi:magnify" :size="14" /></template>
        {{ t('filters.search') }}
      </NButton>
      <NButton v-if="hasActiveFilter" size="small" tertiary @click="resetFilters">
        {{ t('filters.reset') }}
      </NButton>
      <!-- Export the ACTIVE filter (never one page of it). The backend refuses
           an oversized export with "narrow the filter"; that reason surfaces
           through the same toast as a failed load. -->
      <NDropdown v-if="exportOptions.length" trigger="click" :options="exportOptions" @select="onExportSelect">
        <NButton size="small" tertiary :loading="exporting">
          <template #icon><TSvgIcon icon="mdi:download-outline" :size="14" /></template>
          {{ t('actions.export') }}
        </NButton>
      </NDropdown>
      <span class="t-audit-timeline__count">{{ t('summary', { n: total }) }}</span>
    </div>

    <!-- Timeline grouped by day - scrolls inside the filled card -->
    <div class="t-audit-timeline__scroll">
      <NSpin :show="loading && groups.length === 0">
        <TEmpty
          v-if="!groups.length && !loading"
          :text="t('empty')"
          icon="mdi:clipboard-text-clock-outline"
        />

        <div v-for="group in groups" :key="group.date" class="t-audit-timeline__day">
          <div class="t-audit-timeline__day-title">
            <TSvgIcon icon="mdi:calendar-blank-outline" :size="13" />
            <span>{{ group.date }}</span>
            <span class="t-audit-timeline__day-count">{{ group.items.length }}</span>
          </div>
          <NTimeline size="medium">
            <NTimelineItem
              v-for="item in group.items"
              :key="item.id ?? `${item.userId}-${item.startTime}`"
              :type="typeFor(item)"
              :time="timeLabel(item.startTime)"
              line-type="dashed"
            >
              <div
                class="t-audit-timeline__item"
                role="button"
                tabindex="0"
                @click="openDetail(item)"
                @keydown="onRowKeydown($event, item)"
              >
                <div class="t-audit-timeline__item-main">
                  <strong class="t-audit-timeline__user">{{ item.userName ?? item.userId ?? t('anonymous') }}</strong>
                  <span class="t-audit-timeline__action">{{ item.functionName ?? item.url ?? EMPTY_DASH }}</span>
                  <NTag size="small" :bordered="false" :type="typeFor(item)">{{ resultLabel(item.resultType) }}</NTag>
                  <span v-if="item.elapsed != null" class="t-audit-timeline__elapsed">{{ item.elapsed }}ms</span>
                  <TSvgIcon class="t-audit-timeline__chevron" icon="mdi:chevron-right" :size="16" />
                </div>
                <div v-if="item.httpMethod || item.url || item.ip" class="t-audit-timeline__item-sub">
                  <code v-if="item.httpMethod || item.url" class="t-audit-timeline__route">
                    {{ item.httpMethod }} {{ item.url }}
                  </code>
                  <span v-if="item.ip" class="t-audit-timeline__ip">{{ item.ip }}</span>
                </div>
              </div>
            </NTimelineItem>
          </NTimeline>
        </div>

        <div v-if="hasMore && groups.length" class="t-audit-timeline__more">
          <NButton size="small" :loading="loading" @click="loadMore">{{ t('loadMore') }}</NButton>
        </div>
      </NSpin>
    </div>

    <!-- Detail drawer. `TDrawerShell` rather than a bare NDrawer: naive does not
         clamp a fixed px width to the viewport, so `:width="520"` left 145px of
         the panel off-screen on a 375px phone (28% of the content clipped). The
         shell caps the width and resets the overlay theme. -->
    <TDrawerShell v-model:show="detailOpen" :title="t('detail.title')" :width="520">
        <template v-if="detailItem">
          <NDescriptions :column="1" label-placement="left" size="small" bordered>
            <NDescriptionsItem :label="t('detail.user')">
              {{ detailItem.userName ?? detailItem.userId ?? EMPTY_DASH }}
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.action')">
              {{ detailItem.functionName ?? EMPTY_DASH }}
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.url')">
              <code>{{ detailItem.httpMethod }} {{ detailItem.url }}</code>
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.ip')">
              {{ detailItem.ip ?? EMPTY_DASH }}
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.result')">
              <NTag size="small" :type="typeFor(detailItem)">{{ resultLabel(detailItem.resultType) }}</NTag>
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.elapsed')">
              {{ detailItem.elapsed != null ? `${detailItem.elapsed} ms` : EMPTY_DASH }}
            </NDescriptionsItem>
            <NDescriptionsItem :label="t('detail.time')">
              {{ formatDateTime(detailItem.startTime, { fallback: EMPTY_DASH }) }}
            </NDescriptionsItem>
            <NDescriptionsItem v-if="detailItem.httpStatusCode != null" :label="t('detail.statusCode')">
              {{ detailItem.httpStatusCode }}
            </NDescriptionsItem>
            <NDescriptionsItem v-if="detailItem.permissionName" :label="t('detail.permission')">
              <code>{{ detailItem.permissionName }}</code>
            </NDescriptionsItem>
          </NDescriptions>

          <details v-if="detailItem.message" class="t-audit-timeline__details">
            <summary>{{ t('detail.message') }}</summary>
            <pre>{{ detailItem.message }}</pre>
          </details>
          <details v-if="detailItem.exception" class="t-audit-timeline__details">
            <summary>{{ t('detail.exception') }}</summary>
            <pre>{{ detailItem.exception }}</pre>
          </details>
          <details v-if="detailItem.requestParameters" class="t-audit-timeline__details">
            <summary>{{ t('detail.requestParameters') }}</summary>
            <pre>{{ detailItem.requestParameters }}</pre>
          </details>
          <!-- Captured only when the deployment turns request-body capture on (Settings
               Center), and redacted before it is stored; the response is the recorded
               result, e.g. a sandbox command's output. -->
          <details v-if="detailItem.requestBody" class="t-audit-timeline__details">
            <summary>{{ t('detail.requestBody') }}</summary>
            <pre>{{ detailItem.requestBody }}</pre>
          </details>
          <details v-if="detailItem.responseResult" class="t-audit-timeline__details">
            <summary>{{ t('detail.responseResult') }}</summary>
            <pre>{{ detailItem.responseResult }}</pre>
          </details>

          <!-- Entity-level changes (fetched via fetchDetail - list rows carry no entityEntries) -->
          <NSpin v-if="detailLoading" size="small" class="t-audit-timeline__entities-spin" />
          <details v-else-if="detailItem.entityEntries?.length" class="t-audit-timeline__details" open>
            <summary>{{ t('detail.entityChanges', { n: detailItem.entityEntries.length }) }}</summary>
            <div
              v-for="entry in detailItem.entityEntries"
              :key="entry.id"
              class="t-audit-timeline__entity"
            >
              <div class="t-audit-timeline__entity-head">
                <NTag size="small" :bordered="false" :type="changeTagType(entry.operationType)">
                  {{ changeLabel(entry.operationType) }}
                </NTag>
                <span class="t-audit-timeline__entity-name" :title="entry.entityTypeFullName ?? ''">
                  {{ entry.entityTypeName }}
                </span>
                <code v-if="entry.entityId" class="t-audit-timeline__entity-id">{{ entry.entityId }}</code>
              </div>
              <table v-if="entry.propertyEntries?.length" class="t-audit-timeline__props">
                <thead>
                  <tr>
                    <th>{{ t('detail.property') }}</th>
                    <th>{{ t('detail.oldValue') }}</th>
                    <th>{{ t('detail.newValue') }}</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="p in entry.propertyEntries" :key="p.id">
                    <td class="t-audit-timeline__prop-name">{{ p.propertyName }}</td>
                    <td><code>{{ p.originalValue ?? EMPTY_DASH }}</code></td>
                    <td><code>{{ p.newValue ?? EMPTY_DASH }}</code></td>
                  </tr>
                </tbody>
              </table>
            </div>
          </details>
        </template>
    </TDrawerShell>
  </div>
</template>

<script setup lang="ts">
import { EMPTY_DASH } from '../../../utils/placeholders'
import { dayRangeBounds } from '../../../utils/day-range'
import { computed, ref, onMounted } from 'vue'
import {
  NButton, NDropdown, NInput, NSelect, NDatePicker, NSpin, NTimeline, NTimelineItem,
  NTag, NDescriptions, NDescriptionsItem,
} from 'naive-ui'
import { TSvgIcon } from '@tnzi/ui'
import { formatDate, formatDateOnly, formatDateTime } from '@tnzi/core'
import { downloadBlob } from '@tnzi/core/utils'
import { TEmpty } from '@tnzi/ui'
import TUserSelector from '../../../components/forms/TUserSelector.vue'
import { TDrawerShell } from '../../../components/overlay'
import type { SelectorOption } from '../../../components/forms/_selector-factory'
import { useSafeMessage } from '../../../headless/useSafeMessage'
// 0.2.72+ (B4): Re-routed through the bridge so the page stays clean
// under the `no-restricted-imports` guard against direct
// `@tnzi/core/services/*` value imports from `pages/**`.
import type { AuditOperationDto, AuditOperationQueryDto } from '../../../services/bridges/audit-bridge'
import { AuditResultType, EntityChangeType } from '../../../services/bridges/audit-bridge'
import { createIdentityBridge } from '../../../services/bridges/identity-bridge'
import { useAdminClient } from '../../../plugin/client'
import type { CrudPageQuery, CrudPageResult } from '../../../services/types'

interface Props {
  /** Title shown in the parent card / page title; passed through translate(). */
  pageId: string
  /** Bridge fetcher - returns CrudPageResult so we can drive pagination. */
  fetch: (query: CrudPageQuery) => Promise<CrudPageResult<AuditOperationDto>>
  /**
   * Full-detail fetcher (bridge `detail`) - list rows carry no entityEntries;
   * when provided, opening the drawer re-fetches the operation by id so the
   * entity-level change tree (entityEntries → propertyEntries) can render.
   */
  fetchDetail?: (id: string) => Promise<AuditOperationDto>
  /**
   * Bridge exporters (`logs` / `operations` `.exportCsv` / `.exportJson`). When
   * either is provided the toolbar shows an Export menu that sends the ACTIVE
   * filter - not the current page - and writes the returned Blob. The bridge
   * rejects a refused export with the server's reason (row cap: "narrow the
   * filter"), which lands in the same toast as a failed load.
   */
  exportCsv?: (query: Partial<AuditOperationQueryDto>) => Promise<Blob>
  exportJson?: (query: Partial<AuditOperationQueryDto>) => Promise<Blob>
  /** translate helper from the parent page (interpolation-aware). */
  translate: (key: string, params?: Record<string, unknown>) => string
}

const props = defineProps<Props>()
const t = props.translate

const message = useSafeMessage()

// Identity bridge powers the user-filter selector (remote keyword search →
// userId). Kept local to the component so both Logs/Operations reuse it.
const idBridge = createIdentityBridge({ client: useAdminClient() })

const userFetcher = async (keyword: string): Promise<SelectorOption[]> => {
  try {
    const res = await idBridge.users.fetch({
      pageIndex: 1,
      pageSize: 20,
      searchText: keyword.trim(),
      sortField: undefined,
      sortOrder: null,
      filters: {},
    })
    return res.items.map((u) => ({
      label: u.email ? `${u.userName} (${u.email})` : u.userName,
      value: u.id,
    }))
  } catch {
    // A failed lookup should not spam the message center - the selector just
    // shows no options. The audit list itself surfaces its own errors.
    return []
  }
}

interface Filters {
  /** Backend `AuditOperationQueryDto.UserId` (Guid) - set from the selector. */
  userId?: string
  functionName?: string
  resultType?: AuditResultType
}
const filters = ref<Filters>({})
const dateRange = ref<[number, number] | null>(null)
const pageSize = 30
const pageIndex = ref(1)
const items = ref<AuditOperationDto[]>([])
const total = ref(0)
const loading = ref(false)

// Result type is wired as a PascalCase member-name string (backend global
// JsonStringEnumConverter). AuditResultType is a string-valued enum so the
// option values and comparisons below match the response strings directly.
const resultOptions = computed(() => [
  { label: t('results.success'), value: AuditResultType.Success },
  { label: t('results.failed'), value: AuditResultType.Failed },
  { label: t('results.warning'), value: AuditResultType.Warning },
])

const hasActiveFilter = computed(
  () =>
    Boolean(filters.value.userId) ||
    Boolean(filters.value.functionName) ||
    filters.value.resultType != null ||
    dateRange.value != null,
)

function onUserFilterChange(v: unknown): void {
  filters.value.userId = (v as string | null) ?? undefined
}

function resultLabel(rt: AuditResultType | undefined | null): string {
  if (rt === AuditResultType.Success) return t('results.success')
  if (rt === AuditResultType.Failed) return t('results.failed')
  if (rt === AuditResultType.Warning) return t('results.warning')
  return EMPTY_DASH
}

const hasMore = computed(() => items.value.length < total.value)

interface DayGroup {
  date: string
  items: AuditOperationDto[]
}
const groups = computed<DayGroup[]>(() => {
  const out = new Map<string, AuditOperationDto[]>()
  for (const it of items.value) {
    const day = dayLabel(it.startTime)
    if (!out.has(day)) out.set(day, [])
    out.get(day)!.push(it)
  }
  return [...out.entries()].map(([date, items]) => ({ date, items }))
})

// startTime is a real timestamp (not a date-only field), so render the local
// calendar date / time - no `utc` normalization.
function dayLabel(v?: string | Date | null): string {
  return formatDateOnly(v, { fallback: EMPTY_DASH })
}

function timeLabel(v?: string | Date | null): string {
  if (!v) return ''
  return formatDate(v, 'HH:mm:ss')
}

function typeFor(item: AuditOperationDto): 'success' | 'error' | 'default' | 'warning' | 'info' {
  if (item.resultType === AuditResultType.Success) return 'success'
  if (item.resultType === AuditResultType.Failed) return 'error'
  if (item.resultType === AuditResultType.Warning) return 'warning'
  return 'info'
}

/** The filter inputs as backend `AuditOperationQueryDto` fields. */
function buildFilter(): Partial<AuditOperationQueryDto> {
  const filt: Partial<AuditOperationQueryDto> = { ...filters.value }
  if (dateRange.value) {
    // Backend `AuditOperationQueryDto.StartDate` / `EndDate`, both inclusive.
    // The picker gives midnight for both ends; widen the end to cover its day.
    const { start, end } = dayRangeBounds(dateRange.value)
    filt.startDate = start
    filt.endDate = end
  }
  return filt
}

// The inputs are bound live but only Search applies them, so the list on screen
// belongs to the filter captured at the last search, not to whatever the inputs
// hold now. Load more and Export read this capture: reading the live inputs
// appended the next page of a different query under the current list and
// exported a set other than the one shown.
let appliedFilter: Partial<AuditOperationQueryDto> = {}

function buildQuery(): CrudPageQuery {
  return {
    pageIndex: pageIndex.value,
    pageSize,
    sortField: 'startTime',
    sortOrder: 'desc' as const,
    searchText: '',
    filters: { ...appliedFilter } as Record<string, unknown>,
  }
}

// ── Export ──────────────────────────────────────────────────────────────
type ExportFormat = 'csv' | 'json'
const exporting = ref(false)
const exportOptions = computed(() => {
  const out: Array<{ key: ExportFormat; label: string }> = []
  if (props.exportCsv) out.push({ key: 'csv', label: t('export.csv') })
  if (props.exportJson) out.push({ key: 'json', label: t('export.json') })
  return out
})

async function onExportSelect(key: string): Promise<void> {
  const format = key as ExportFormat
  const exporter = format === 'csv' ? props.exportCsv : props.exportJson
  if (!exporter || exporting.value) return
  exporting.value = true
  try {
    // The whole filtered set, never one page of it: the export carries no
    // pageIndex / pageSize. The backend refuses a set above its row cap with
    // a message that names the count and asks to narrow the filter.
    const blob = await exporter({ ...appliedFilter })
    const stamp = new Date().toISOString().slice(0, 10).replace(/-/g, '')
    downloadBlob(blob, `audit-${props.pageId.replace(/^audit\./, '')}-${stamp}.${format}`)
  } catch (e) {
    message.error(e instanceof Error ? e.message : String(e))
  } finally {
    exporting.value = false
  }
}

async function loadFirst(): Promise<void> {
  appliedFilter = buildFilter()
  pageIndex.value = 1
  items.value = []
  total.value = 0
  await loadInternal()
}

async function loadMore(): Promise<void> {
  pageIndex.value += 1
  const loaded = await loadInternal(true)
  // A failed page is asked for again on retry instead of being skipped.
  if (!loaded) pageIndex.value -= 1
}

function resetFilters(): void {
  filters.value = {}
  dateRange.value = null
  void loadFirst()
}

// Monotonic token guarding stale responses - repeated Search-button clicks
// and back-to-back Load-more taps must not let an older page overwrite a
// newer one (especially since the filter row sits above the list).
let fetchToken = 0

/** Resolves false only when this request failed (a superseded one resolves true: a newer load owns the state). */
async function loadInternal(append = false): Promise<boolean> {
  const myToken = ++fetchToken
  loading.value = true
  try {
    const result = await props.fetch(buildQuery())
    if (myToken !== fetchToken) return true
    items.value = append ? [...items.value, ...result.items] : result.items
    total.value = result.totalCount
    return true
  } catch (e) {
    if (myToken !== fetchToken) return true
    message.error(e instanceof Error ? e.message : String(e))
    if (!append) items.value = []
    return false
  } finally {
    if (myToken === fetchToken) loading.value = false
  }
}

const detailOpen = ref(false)
const detailItem = ref<AuditOperationDto | null>(null)
const detailLoading = ref(false)

function changeLabel(type: EntityChangeType | undefined | null): string {
  if (type === EntityChangeType.Added) return t('detail.changes.added')
  if (type === EntityChangeType.Modified) return t('detail.changes.modified')
  if (type === EntityChangeType.Deleted) return t('detail.changes.deleted')
  return String(type ?? EMPTY_DASH)
}

function changeTagType(type: EntityChangeType | undefined | null): 'success' | 'warning' | 'error' | 'default' {
  if (type === EntityChangeType.Added) return 'success'
  if (type === EntityChangeType.Modified) return 'warning'
  if (type === EntityChangeType.Deleted) return 'error'
  return 'default'
}

function onRowKeydown(event: KeyboardEvent, item: AuditOperationDto): void {
  if (event.key === 'Enter' || event.key === ' ') {
    // Space would otherwise scroll the page; both keys "activate" the row.
    // Same rule as TItemCard - a row is a container-type clickable, not a button.
    event.preventDefault()
    openDetail(item)
  }
}

function openDetail(item: AuditOperationDto): void {
  detailItem.value = item
  detailOpen.value = true
  // Enrich with the full record (entityEntries) - the list row is shown
  // immediately, the change tree streams in when the by-id fetch resolves.
  if (props.fetchDetail && item.id) {
    const requestedId = item.id
    detailLoading.value = true
    props
      .fetchDetail(String(requestedId))
      .then((full) => {
        if (detailItem.value?.id === requestedId) detailItem.value = full
      })
      .catch((e: unknown) => {
        // Keep the basic row info; surface the enrich failure explicitly.
        message.error(e instanceof Error ? e.message : String(e))
      })
      .finally(() => {
        if (detailItem.value?.id === requestedId) detailLoading.value = false
      })
  }
}

onMounted(() => {
  void loadFirst()
})
</script>

<style scoped>
.t-audit-timeline {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
}

/* Filter toolbar - flush, wraps gracefully; the count is pushed to the far
   right of the first row (or wraps below on narrow widths). */
.t-audit-timeline__filters {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  flex-shrink: 0;
  padding-bottom: 12px;
  margin-bottom: 12px;
  border-bottom: 1px solid var(--tnzi-border, #e5e7eb);
}
.t-audit-timeline__count {
  margin-left: auto;
  font-size: 12px;
  color: var(--tnzi-base-text-muted, #888);
  white-space: nowrap;
}

/* Scroll region claims the residual height and scrolls internally. */
.t-audit-timeline__scroll {
  flex: 1 1 auto;
  min-height: 0;
  overflow-y: auto;
}

.t-audit-timeline__day {
  margin-bottom: 20px;
}
.t-audit-timeline__day:last-child {
  margin-bottom: 0;
}
.t-audit-timeline__day-title {
  display: flex;
  align-items: center;
  gap: 6px;
  margin: 0 0 12px;
  font-size: 12px;
  font-weight: 600;
  color: var(--tnzi-base-text-muted, #888);
}
.t-audit-timeline__day-count {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 18px;
  height: 18px;
  padding: 0 6px;
  border-radius: 9px;
  background: var(--tnzi-layout-bg, #f2f3f5);
  color: var(--tnzi-base-text-2, #666);
  font-size: 11px;
  font-weight: 500;
}

/* Whole timeline item is a button that opens the detail drawer. */
.t-audit-timeline__item {
  cursor: pointer;
  border-radius: 6px;
  padding: 4px 8px;
  margin: -4px -8px;
  transition: background-color 0.15s ease;
}
.t-audit-timeline__item:hover {
  background: var(--tnzi-hover-color, rgb(var(--tnzi-base-text-rgb) / 4%));
}
.t-audit-timeline__item:focus-visible {
  outline: 2px solid var(--tnzi-primary, #6d5ce7);
  outline-offset: 1px;
}
.t-audit-timeline__item-main {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}
.t-audit-timeline__user {
  font-size: 13px;
  color: var(--tnzi-base-text);
}
.t-audit-timeline__action {
  color: var(--tnzi-base-text-2, #666);
  font-size: 13px;
}
.t-audit-timeline__elapsed {
  color: var(--tnzi-base-text-muted, #888);
  font-size: 12px;
}
.t-audit-timeline__chevron {
  margin-left: auto;
  color: var(--tnzi-base-text-muted, #bbb);
  opacity: 0;
  transition: opacity 0.15s ease;
  flex-shrink: 0;
}
.t-audit-timeline__item:hover .t-audit-timeline__chevron {
  opacity: 1;
}
.t-audit-timeline__item-sub {
  font-size: 12px;
  color: var(--tnzi-base-text-muted, #888);
  margin-top: 3px;
  display: flex;
  gap: 12px;
  align-items: baseline;
  flex-wrap: wrap;
}
.t-audit-timeline__route {
  font-family: var(--tnzi-font-mono, ui-monospace, SFMono-Regular, Menlo, Consolas, monospace);
  font-size: 12px;
  word-break: break-all;
}
.t-audit-timeline__ip {
  white-space: nowrap;
}
.t-audit-timeline__more {
  text-align: center;
  margin-top: 12px;
}

.t-audit-timeline__details {
  margin-top: 12px;
}
.t-audit-timeline__details summary {
  cursor: pointer;
  color: var(--tnzi-primary-text, var(--tnzi-primary));
  font-size: 13px;
  margin-bottom: 4px;
}
.t-audit-timeline__details pre {
  background: var(--tnzi-layout-bg);
  padding: 8px;
  border-radius: 4px;
  font-size: 12px;
  overflow: auto;
  max-height: 240px;
  white-space: pre-wrap;
  word-break: break-word;
}

/* Entity-level changes inside the detail drawer */
.t-audit-timeline__entities-spin {
  margin-top: 12px;
}
.t-audit-timeline__entity {
  margin-top: 8px;
  border: 1px solid var(--tnzi-border, #e5e7eb);
  border-radius: 6px;
  padding: 8px;
}
.t-audit-timeline__entity-head {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}
.t-audit-timeline__entity-name {
  font-size: 13px;
  font-weight: 600;
  color: var(--tnzi-base-text);
}
.t-audit-timeline__entity-id {
  font-family: var(--tnzi-font-mono, ui-monospace, SFMono-Regular, Menlo, Consolas, monospace);
  font-size: 11px;
  color: var(--tnzi-base-text-muted, #888);
  word-break: break-all;
}
.t-audit-timeline__props {
  width: 100%;
  margin-top: 8px;
  border-collapse: collapse;
  font-size: 12px;
  table-layout: fixed;
}
.t-audit-timeline__props th {
  text-align: left;
  font-weight: 600;
  color: var(--tnzi-base-text-muted, #888);
  padding: 4px 6px;
  border-bottom: 1px solid var(--tnzi-border, #e5e7eb);
}
.t-audit-timeline__props th:first-child {
  width: 32%;
}
.t-audit-timeline__props td {
  padding: 4px 6px;
  border-bottom: 1px dashed var(--tnzi-border, #eef0f2);
  vertical-align: top;
}
.t-audit-timeline__props tr:last-child td {
  border-bottom: none;
}
.t-audit-timeline__prop-name {
  color: var(--tnzi-base-text-2, #666);
  word-break: break-all;
}
.t-audit-timeline__props code {
  font-family: var(--tnzi-font-mono, ui-monospace, SFMono-Regular, Menlo, Consolas, monospace);
  font-size: 11px;
  white-space: pre-wrap;
  word-break: break-all;
}
</style>
