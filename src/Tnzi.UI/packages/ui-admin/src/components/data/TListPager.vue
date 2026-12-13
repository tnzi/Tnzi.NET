<template>
  <!-- Cursor paging: the page count is unknown, so Previous / Next around the
       current page number, the size picker on desktop, and the total only
       when the server sent one. -->
  <nav v-if="props.cursor" class="t-list-pager t-list-pager--cursor" :aria-label="t('admin.crud.list')">
    <span v-if="!bp.isSm.value && props.itemCount > 0" class="t-list-pager__total">
      {{ t('admin.crud.total') }} {{ props.itemCount }}
    </span>
    <NButton
      size="small"
      quaternary
      :disabled="props.page <= 1"
      :aria-label="t('admin.crud.prevPage')"
      :title="t('admin.crud.prevPage')"
      @click="emit('update:page', props.page - 1)"
    >
      <template #icon><TSvgIcon icon="mdi:chevron-left" :size="18" /></template>
    </NButton>
    <span class="t-list-pager__page" aria-live="polite">{{ interpolate(t('admin.crud.page'), { n: props.page }) }}</span>
    <NButton
      size="small"
      quaternary
      :disabled="!props.hasNext"
      :aria-label="t('admin.crud.nextPage')"
      :title="t('admin.crud.nextPage')"
      @click="emit('update:page', props.page + 1)"
    >
      <template #icon><TSvgIcon icon="mdi:chevron-right" :size="18" /></template>
    </NButton>
    <NSelect
      v-if="!bp.isSm.value && props.showSizePicker"
      class="t-list-pager__size"
      size="small"
      :value="props.pageSize"
      :options="sizeOptions"
      :consistent-menu-width="false"
      @update:value="(v: number) => emit('update:pageSize', v)"
    />
  </nav>
  <NPagination
    v-else
    v-bind="config"
    @update:page="(v: number) => emit('update:page', v)"
    @update:page-size="(v: number) => emit('update:pageSize', v)"
  />
</template>

<script setup lang="ts">
/**
 * The admin list footer pager: a "Total N" prefix plus a page-size picker,
 * collapsing to naive's `simple` mode on phones.
 *
 * `TListShell` renders this for every page that rides it. It exists as its own
 * component so a page that does NOT ride the shell - an embedded table, a
 * drawer list, a tab pane with its own layout - gets the same footer instead of
 * reproducing it from a bare `NPagination` (which is how footers drift into
 * `size="small"` here and medium there, with and without the total).
 *
 * Controlled: bind `page` / `pageSize` and handle both update events.
 *
 * `cursor` is the pager of a cursor-paged list (`useCrudPage({ paging:
 * 'cursor' })`): Previous / Next and the page number, Next enabled by
 * `hasNext`; `itemCount` is shown only when it is above 0.
 */
import { computed } from 'vue'
import { NButton, NPagination, NSelect } from 'naive-ui'
import { TSvgIcon } from '@tnzi/ui'
import { useBreakpoint } from '../../headless/useBreakpoint'
import { translatePageKey } from '../../i18n'
import { interpolate } from '../../i18n/translate'

const props = withDefaults(
  defineProps<{
    page: number
    pageSize: number
    itemCount: number
    /** Page-size choices. Default `[10, 20, 50, 100]`. */
    pageSizes?: number[]
    /** Hide the size picker even on desktop (fixed-size lists). */
    showSizePicker?: boolean
    /** Override the label resolver; defaults to the admin i18n layer. */
    translate?: (key: string) => string
    /** Cursor paging: Previous / Next instead of page numbers. */
    cursor?: boolean
    /** Cursor paging: whether a page follows this one. */
    hasNext?: boolean
  }>(),
  {
    pageSizes: () => [10, 20, 50, 100],
    showSizePicker: true,
    translate: undefined,
    cursor: false,
    hasNext: false,
  },
)

const emit = defineEmits<{
  (e: 'update:page', value: number): void
  (e: 'update:pageSize', value: number): void
}>()

const bp = useBreakpoint()
const t = (key: string) => props.translate?.(key) ?? translatePageKey('', key)

const sizeOptions = computed(() =>
  props.pageSizes.map((n) => ({ value: n, label: interpolate(t('admin.crud.perPage'), { n }) })),
)

const config = computed(() => {
  const base = {
    page: props.page,
    pageSize: props.pageSize,
    itemCount: props.itemCount,
  }
  // Phones: naive's `simple` mode. A size picker plus a total plus page
  // buttons does not fit, and the one people reach for is the page buttons.
  if (bp.isSm.value) return { ...base, simple: true, showSizePicker: false }
  return {
    ...base,
    showSizePicker: props.showSizePicker,
    pageSizes: props.pageSizes,
    prefix: ({ itemCount }: { itemCount: number | undefined }) =>
      `${t('admin.crud.total')} ${itemCount ?? 0}`,
  }
})
</script>

<style scoped>
.t-list-pager--cursor {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 4px;
  min-width: 0;
}
.t-list-pager__total {
  margin-right: 8px;
  color: var(--tnzi-base-text-muted);
}
.t-list-pager__page {
  min-width: 56px;
  text-align: center;
  font-variant-numeric: tabular-nums;
}
.t-list-pager__size {
  width: 110px;
  margin-left: 8px;
}
</style>
