<script setup lang="ts">
/**
 * TMobileList - a grouped list (iOS settings style with `inset`).
 *
 * Fill the default slot with `TMobileListItem`s (or your own `<li>`s), or
 * pass `items` to render one `ListItem` part per item, each item's fields
 * bound as props (`title`, `after`, `link`, ...); `#item="{ item, index }"`
 * renders a row yourself. `title` / `#title` is the caption above the list,
 * `footer` / `#footer` the note below it. `tip` puts an ⓘ beside the title
 * that opens the note in a popover (`TMobileInfoTip`): a supplementary note
 * belongs there rather than in a footer that is always on screen.
 *
 * `sortable`: each row gets a drag handle on its right, and dropping a row
 * emits `reorder({ from, to })` (indexes among the rows). The list does not
 * move the rows itself: apply the move to your array (`moveItem(rows, from,
 * to)` returns the reordered copy) and the rows follow. A row passing
 * `sortable: false` (on `TMobileListItem`) stays where it is.
 */
import { EngineBlockTitle, EngineList } from '../../engine/components';
import { ENGINE_LIST_FOOTER_CLASS } from '../../engine/shell';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileListItem from './TMobileListItem.vue';
import TMobileInfoTip from '../overlay/TMobileInfoTip.vue';

defineOptions({ name: 'TMobileList' });

const props = withDefaults(defineProps<{
  title?: string;
  footer?: string;
  /** A note behind an ⓘ beside the title (`TMobileInfoTip`). */
  tip?: string;
  /** Rounded block inset from the screen edges. */
  inset?: boolean;
  /** Solid background (the default list is transparent in some themes). */
  strong?: boolean;
  /** Dividers between items. */
  dividers?: boolean;
  /** Rows with media, title and multi-line text. */
  mediaList?: boolean;
  items?: ReadonlyArray<Record<string, unknown>>;
  /** Item field used as the row key (`items` mode). */
  itemKey?: string;
  /** Rows can be reordered by dragging their handles (see `reorder`). */
  sortable?: boolean;
}>(), {
  title: undefined,
  footer: undefined,
  tip: undefined,
  inset: false,
  strong: false,
  dividers: false,
  mediaList: false,
  items: undefined,
  itemKey: 'id',
  sortable: false,
});

const emit = defineEmits<{
  (e: 'item-click', item: Record<string, unknown>, index: number): void;
  /** A row was dragged from `from` to `to` (indexes among the rows). */
  (e: 'reorder', move: { from: number; to: number }): void;
}>();

function onSort(data: { from?: number; to?: number } | undefined): void {
  if (typeof data?.from !== 'number' || typeof data.to !== 'number' || data.from === data.to) return;
  emit('reorder', { from: data.from, to: data.to });
}

defineSlots<{
  default?: () => unknown;
  item?: (scope: { item: Record<string, unknown>; index: number }) => unknown;
  title?: () => unknown;
  footer?: () => unknown;
}>();

const ListItem = useMobileComponent('ListItem', TMobileListItem);

const ROW_FIELDS = ['tip', 'title', 'subtitle', 'text', 'header', 'footer', 'after', 'badge', 'badgeTone', 'badgeColor', 'link', 'selected', 'noChevron', 'disabled'] as const;

/** The item's fields that are row props (an `id` must not land on the row as an attribute). */
function rowProps(item: Record<string, unknown>): Record<string, unknown> {
  return Object.fromEntries(ROW_FIELDS.filter(f => item[f] !== undefined).map(f => [f, item[f]]));
}

function keyOf(item: Record<string, unknown>, index: number): PropertyKey {
  const key = item[props.itemKey];
  return typeof key === 'string' || typeof key === 'number' ? key : index;
}
</script>

<template>
  <div class="tnzi-mobile-list">
    <EngineBlockTitle v-if="props.title || $slots.title" class="tnzi-mobile-list__title">
      <slot name="title">{{ props.title }}</slot>
      <TMobileInfoTip v-if="props.tip" class="tnzi-mobile-list__tip" :text="props.tip" />
    </EngineBlockTitle>
    <EngineList
      :inset="props.inset"
      :strong="props.strong || props.inset"
      :dividers="props.dividers"
      :media-list="props.mediaList"
      :sortable="props.sortable"
      :sortable-enabled="props.sortable"
      :sortable-move-elements="false"
      @sortable:sort="onSort"
    >
      <template #list>
        <template v-if="props.items">
          <template v-for="(item, index) in props.items" :key="keyOf(item, index)">
            <slot name="item" :item="item" :index="index">
              <component :is="ListItem" v-bind="rowProps(item)" :item="item" @click="emit('item-click', item, index)" />
            </slot>
          </template>
        </template>
        <slot />
      </template>
    </EngineList>
    <div v-if="props.footer || $slots.footer" :class="[ENGINE_LIST_FOOTER_CLASS, 'tnzi-mobile-list__footer']">
      <slot name="footer">{{ props.footer }}</slot>
    </div>
  </div>
</template>
