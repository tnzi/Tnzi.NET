<script setup lang="ts">
/**
 * TMobileListItem - one row of a `TMobileList`.
 *
 * Text parts: `header`, `title`, `after` (trailing, muted), `subtitle`,
 * `text` (two lines in a media list), `footer`; each also a slot. `media`
 * slot for an avatar or icon. `link` makes the row tappable with a chevron
 * (a string navigates the view there). `tip` puts an ⓘ right after the
 * title that opens a note in a popover (`TMobileInfoTip`); a tap on it does
 * not tap the row, and the row's end (`after`, a switch) stays in line with
 * the rows without one. Swipe actions go in
 * `#actions-right` / `#actions-left` (`TMobileSwipeAction`).
 *
 * `badge` is a count or a short word at the row's end. Its colour comes from
 * `badgeTone` (`accent`, `danger`, `neutral`; colours from
 * `--tnzi-mobile-badge-<tone>-bg` / `-text`), or `quiet`: the number alone,
 * muted, without a pill (`--tnzi-mobile-badge-quiet-text`), for a count that
 * matters little (items in a folder); `badgeColor` still takes one of
 * the engine's named colours and loses to `badgeTone` when both are given.
 */
import { computed, useSlots } from 'vue';
import { EngineListItem, EngineSwipeoutActions } from '../../engine/components';
import TMobileInfoTip from '../overlay/TMobileInfoTip.vue';
import type { MobileBadgeTone } from '../types';

defineOptions({ name: 'TMobileListItem' });

const props = withDefaults(defineProps<{
  title?: string | number;
  subtitle?: string | number;
  text?: string | number;
  header?: string | number;
  footer?: string | number;
  after?: string | number;
  /** A note behind an ⓘ right after the title (`TMobileInfoTip`). */
  tip?: string;
  badge?: string | number;
  /** The badge's tone: `accent` (the primary colour), `danger`, `neutral`, `quiet` (muted number, no pill). */
  badgeTone?: MobileBadgeTone;
  /** One of the engine's named colours (`red`, `blue`); `badgeTone` wins. */
  badgeColor?: string;
  link?: boolean | string;
  selected?: boolean;
  noChevron?: boolean;
  disabled?: boolean;
  /** The data item, when the row is rendered by `TMobileList :items` (for replacements). */
  item?: unknown;
}>(), {
  title: undefined,
  subtitle: undefined,
  text: undefined,
  header: undefined,
  footer: undefined,
  after: undefined,
  tip: undefined,
  badge: undefined,
  badgeTone: undefined,
  badgeColor: undefined,
  link: undefined,
  selected: false,
  noChevron: false,
  disabled: false,
  item: undefined,
});

const emit = defineEmits<{
  (e: 'click', event: Event): void;
  /** The swipe actions finished opening / closing. */
  (e: 'swipe-opened'): void;
  (e: 'swipe-closed'): void;
  /** A `delete` swipe action removed the row (remove it from your data now). */
  (e: 'deleted'): void;
}>();

const slots = useSlots();
defineSlots<{
  default?: () => unknown;
  media?: () => unknown;
  title?: () => unknown;
  subtitle?: () => unknown;
  text?: () => unknown;
  header?: () => unknown;
  footer?: () => unknown;
  after?: () => unknown;
  'actions-left'?: () => unknown;
  'actions-right'?: () => unknown;
}>();

const swipeout = computed(() => !!slots['actions-left'] || !!slots['actions-right']);
const tappable = computed(() => props.link !== undefined && props.link !== false);
</script>

<template>
  <EngineListItem
    class="tnzi-mobile-list-item"
    :class="[
      props.badgeTone ? `tnzi-mobile-list-item--badge-${props.badgeTone}` : undefined,
      props.tip ? 'tnzi-mobile-list-item--tip' : undefined,
    ]"
    :title="props.tip ? undefined : props.title"
    :subtitle="props.subtitle"
    :text="props.text"
    :header="props.header"
    :footer="props.footer"
    :after="props.after"
    :badge="props.badge"
    :badge-color="props.badgeTone ? undefined : props.badgeColor"
    :link="tappable ? props.link : undefined"
    :selected="props.selected"
    :no-chevron="props.noChevron"
    :disabled="props.disabled"
    :swipeout="swipeout"
    @click="(e: Event) => emit('click', e)"
    @swipeout:opened="emit('swipe-opened')"
    @swipeout:closed="emit('swipe-closed')"
    @swipeout:deleted="emit('deleted')"
  >
    <template v-if="slots.media" #media><slot name="media" /></template>
    <template v-if="props.tip" #title>
      <span class="tnzi-mobile-list-item__title-text"><slot name="title">{{ props.title }}</slot></span>
      <TMobileInfoTip class="tnzi-mobile-list-item__tip" :text="props.tip" />
    </template>
    <template v-else-if="slots.title" #title><slot name="title" /></template>
    <template v-if="slots.subtitle" #subtitle><slot name="subtitle" /></template>
    <template v-if="slots.text" #text><slot name="text" /></template>
    <template v-if="slots.header" #header><slot name="header" /></template>
    <template v-if="slots.footer" #footer><slot name="footer" /></template>
    <template v-if="slots.after" #after><slot name="after" /></template>
    <template v-if="slots.default" #inner><slot /></template>
    <template v-if="swipeout" #default>
      <EngineSwipeoutActions v-if="slots['actions-left']" left>
        <slot name="actions-left" />
      </EngineSwipeoutActions>
      <EngineSwipeoutActions v-if="slots['actions-right']" right>
        <slot name="actions-right" />
      </EngineSwipeoutActions>
    </template>
  </EngineListItem>
</template>
