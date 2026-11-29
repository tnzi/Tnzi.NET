<script setup lang="ts" generic="Row extends object">
/**
 * TTable - a table list: rows of things compared by their columns (name, size,
 * owner, last change). Read like text: no outline and no column lines, a
 * hairline under the header and between rows, the header semi-bold. For
 * thousands of rows edited like a spreadsheet, `TDataGrid` instead.
 *
 * `columns` name the columns (`key`, `label`, `width`, `align`, `sortable`, and
 * `wide` for a column hidden while the table is narrower than 640px, so a phone
 * keeps the name and the one figure that matters); `#cell-<key>` draws a cell
 * (`{ row, value }`). `clickable` rows emit `row-click` (Enter or Space on a
 * focused row too). `selectable` puts a checkbox first in every row and one in
 * the header that selects them all (`v-model:selected`, the row keys).
 * `stickyHeader` keeps the header in view, under a content page's sticky toolbar.
 * `v-model:sort` is the sorted column and direction; the table only reports
 * it: sorting is the page's (a server sorts what it pages).
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'

export interface TableColumn {
  key: string
  label: string
  /** A CSS width (`'40%'`, `120`). */
  width?: number | string
  align?: 'left' | 'right' | 'center'
  sortable?: boolean
  /** Hidden while the table is narrow (a phone): a column the list can do without. */
  wide?: boolean
}

export interface TableSort {
  key: string
  direction: 'asc' | 'desc'
}

const props = withDefaults(
  defineProps<{
    columns: readonly TableColumn[]
    rows: readonly Row[]
    /** The field that identifies a row, or a function of the row. */
    rowKey?: string | ((row: Row) => string)
    clickable?: boolean
    selectable?: boolean
    /** The accessible name of the table. */
    label?: string
    /** The header stays in view while the page scrolls. */
    stickyHeader?: boolean
  }>(),
  { rowKey: 'id', clickable: false, selectable: false, label: undefined, stickyHeader: false },
)

const emit = defineEmits<{ 'row-click': [row: Row] }>()
const selected = defineModel<readonly string[]>('selected', { default: () => [] })
const sort = defineModel<TableSort | null>('sort', { default: null })

defineSlots<{
  [key: `cell-${string}`]: (props: { row: Row; value: unknown }) => unknown
  empty?: () => unknown
}>()

const field = (row: Row, key: string): unknown => (row as Record<string, unknown>)[key]
const keyOf = (row: Row): string => (typeof props.rowKey === 'function' ? props.rowKey(row) : String(field(row, props.rowKey)))
const isSelected = (row: Row) => selected.value.includes(keyOf(row))
const allSelected = computed(() => props.rows.length > 0 && props.rows.every(isSelected))
const someSelected = computed(() => !allSelected.value && props.rows.some(isSelected))

function toggle(row: Row, on: boolean): void {
  const key = keyOf(row)
  selected.value = on ? [...selected.value.filter((k) => k !== key), key] : selected.value.filter((k) => k !== key)
}
function toggleAll(on: boolean): void {
  const keys = props.rows.map(keyOf)
  selected.value = on ? [...new Set([...selected.value, ...keys])] : selected.value.filter((k) => !keys.includes(k))
}

function sortBy(column: TableColumn): void {
  if (!column.sortable) return
  const current = sort.value
  sort.value =
    current?.key !== column.key ? { key: column.key, direction: 'asc' }
    : current.direction === 'asc' ? { key: column.key, direction: 'desc' }
    : null
}
function ariaSort(column: TableColumn): 'ascending' | 'descending' | 'none' | undefined {
  if (!column.sortable) return undefined
  if (sort.value?.key !== column.key) return 'none'
  return sort.value.direction === 'asc' ? 'ascending' : 'descending'
}

const width = (column: TableColumn) =>
  column.width === undefined ? undefined : typeof column.width === 'number' ? `${column.width}px` : column.width

function onRowKey(event: KeyboardEvent, row: Row): void {
  if (!props.clickable || (event.key !== 'Enter' && event.key !== ' ')) return
  if ((event.target as HTMLElement).closest('input, button, a')) return
  event.preventDefault()
  emit('row-click', row)
}
</script>

<template>
  <div class="t-table-wrap t-ai-scroll" data-table>
    <table class="t-table" :class="{ 't-table--clickable': clickable, 't-table--sticky': stickyHeader }" :aria-label="label">
      <thead>
        <tr>
          <th v-if="selectable" class="t-table__check" scope="col">
            <input
              type="checkbox"
              :checked="allSelected"
              :indeterminate="someSelected"
              :aria-label="label ?? 'all'"
              data-table-select-all
              @change="toggleAll(($event.target as HTMLInputElement).checked)"
            />
          </th>
          <th
            v-for="column in columns"
            :key="column.key"
            scope="col"
            :class="[`is-${column.align ?? 'left'}`, { 'is-wide': column.wide }]"
            :style="{ width: width(column) }"
            :aria-sort="ariaSort(column)"
          >
            <button v-if="column.sortable" type="button" class="t-table__sort" data-table-sort @click="sortBy(column)">
              {{ column.label }}
              <Icon
                v-if="sort?.key === column.key"
                :icon="sort.direction === 'asc' ? 'lucide:arrow-up' : 'lucide:arrow-down'"
                aria-hidden="true"
              />
            </button>
            <template v-else>{{ column.label }}</template>
          </th>
        </tr>
      </thead>
      <tbody>
        <tr
          v-for="row in rows"
          :key="keyOf(row)"
          :class="{ 'is-selected': selectable && isSelected(row) }"
          :tabindex="clickable ? 0 : undefined"
          data-table-row
          @click="clickable && emit('row-click', row)"
          @keydown="onRowKey($event, row)"
        >
          <td v-if="selectable" class="t-table__check" @click.stop>
            <input type="checkbox" :checked="isSelected(row)" :aria-label="keyOf(row)" @change="toggle(row, ($event.target as HTMLInputElement).checked)" />
          </td>
          <td v-for="column in columns" :key="column.key" :class="[`is-${column.align ?? 'left'}`, { 'is-wide': column.wide }]">
            <slot :name="`cell-${column.key}`" :row="row" :value="field(row, column.key)">{{ field(row, column.key) ?? '' }}</slot>
          </td>
        </tr>
      </tbody>
    </table>
    <div v-if="rows.length === 0 && $slots.empty" class="t-table__empty"><slot name="empty" /></div>
  </div>
</template>

<style scoped>
.t-table-wrap {
  position: relative;
  container-type: inline-size;
  overflow-x: auto;
}
.t-table {
  width: 100%;
  border-collapse: separate;
  border-spacing: 0;
  font-size: var(--tnzi-ai-font-size-sm);
  font-variant-numeric: tabular-nums;
}
.t-table th,
.t-table td {
  padding: var(--tnzi-ai-pad-sm) var(--tnzi-ai-pad-md) var(--tnzi-ai-pad-sm) 0;
  text-align: left;
  vertical-align: middle;
}
.t-table th:last-child,
.t-table td:last-child {
  padding-right: 0;
}
.t-table th {
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: var(--tnzi-ai-font-weight-heading);
  white-space: nowrap;
  box-shadow: inset 0 calc(-1 * var(--tnzi-ai-border-width)) 0 var(--tnzi-ai-divider-soft);
}
.t-table--sticky th {
  position: sticky;
  /* Under a content page's sticky toolbar, when there is one (and under the
     offset a shell whose top bar scrolls away gives the page). */
  top: calc(var(--t-content-page-stuck-height, 0px) + var(--t-content-page-stick-offset, 0px));
  transition: top var(--t-content-page-inset-transition, 0s) var(--tnzi-ai-easing);
  z-index: 1;
  background: var(--tnzi-ai-bg);
}
.t-table tbody tr + tr td {
  box-shadow: inset 0 var(--tnzi-ai-border-width) 0 var(--tnzi-ai-divider-soft);
}
.t-table .is-right { text-align: right; }
.t-table .is-center { text-align: center; }
.t-table--clickable tbody tr {
  cursor: pointer;
}
.t-table--clickable tbody tr:hover td {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-table tbody tr.is-selected td {
  background: var(--tnzi-ai-fill-ghost-selected);
}
.t-table tbody tr:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset-inset);
}
.t-table__check {
  width: var(--tnzi-ai-height-sm);
  padding-left: var(--tnzi-ai-pad-xs);
}
.t-table__check input {
  width: 16px;
  height: 16px;
  margin: 0;
  accent-color: var(--tnzi-ai-accent);
}
.t-table__sort {
  display: inline-flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  padding: 0;
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  cursor: pointer;
}
.t-table__sort:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
  border-radius: var(--tnzi-ai-radius-inner);
}
.t-table__empty {
  padding: var(--tnzi-ai-pad-xl) 0;
  text-align: center;
}
/* A narrow table (a phone) keeps the columns the list cannot do without. */
@container (max-width: 640px) {
  .t-table .is-wide {
    display: none;
  }
}
</style>
