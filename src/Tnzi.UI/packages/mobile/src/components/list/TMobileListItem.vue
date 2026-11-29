<script setup lang="ts">
/**
 * TMobileListItem - one row of a `TMobileList`.
 *
 * Text parts: `header`, `title`, `after` (trailing, muted), `subtitle`,
 * `text` (two lines in a media list), `footer`; each also a slot. `media`
 * slot for an avatar or icon. `link` makes the row tappable with a chevron
 * (a string navigates the view there). Swipe actions go in
 * `#actions-right` / `#actions-left` (`TMobileSwipeAction`).
 */
import { computed, useSlots } from 'vue';
import { EngineListItem, EngineSwipeoutActions } from '../../engine/components';

defineOptions({ name: 'TMobileListItem' });

const props = withDefaults(defineProps<{
  title?: string | number;
  subtitle?: string | number;
  text?: string | number;
  header?: string | number;
  footer?: string | number;
  after?: string | number;
  badge?: string | number;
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
  badge: undefined,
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
    :title="props.title"
    :subtitle="props.subtitle"
    :text="props.text"
    :header="props.header"
    :footer="props.footer"
    :after="props.after"
    :badge="props.badge"
    :badge-color="props.badgeColor"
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
    <template v-if="slots.title" #title><slot name="title" /></template>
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
