<script setup lang="ts">
/**
 * TMobileNavbar - the bar on top of a page: title, optional large title
 * that collapses on scroll, back link, left and right items.
 *
 * Inside `TMobilePage` give it through the page's `#navbar` slot (or just
 * set the page's `title`): the navbar belongs above the scrolling content.
 *
 * The bar follows what it shows: items in `left` / `right` that appear or
 * disappear later (behind a `v-if`) show and hide, a side with nothing in it
 * takes no room and draws nothing (no empty pill), and the title is centred again whenever the
 * title, the subtitle or the side items change.
 */
import { computed, onMounted, onUpdated, ref, useSlots } from 'vue';
import { useMobileI18n } from '../../i18n';
import { EngineNavbar } from '../../engine/components';
import { sizeNavbar } from '../../engine/shell';
import { slotContentCount } from '../slot-content';

defineOptions({ name: 'TMobileNavbar' });

const props = withDefaults(defineProps<{
  title?: string;
  subtitle?: string;
  /** Large title under the bar (iOS style), collapsing into the bar on scroll. */
  large?: boolean;
  /** Bar background only appears once the content scrolls under it. */
  transparent?: boolean;
  /** Show a back link; a string is its text (default: the localised "Back"). */
  backLink?: boolean | string;
  /** Hairline under the bar. */
  outline?: boolean;
}>(), {
  title: undefined,
  subtitle: undefined,
  large: false,
  transparent: false,
  backLink: false,
  outline: true,
});

const emit = defineEmits<{ (e: 'back'): void }>();

defineSlots<{
  left?: () => unknown;
  right?: () => unknown;
  title?: () => unknown;
  'title-large'?: () => unknown;
  /** Below the bar's row (a segmented control, a search field). */
  default?: () => unknown;
}>();

const slots = useSlots();
const { t } = useMobileI18n();
const backLinkProp = computed(() => {
  if (props.backLink === false) return undefined;
  return typeof props.backLink === 'string' ? props.backLink : t('common.back');
});

// Read in the render (slots are not reactive): the counts follow the
// consumer's v-ifs because the parent re-renders this bar when they change.
const leftCount = () => slotContentCount(slots.left);
const rightCount = () => slotContentCount(slots.right);

const engineRef = ref<{ $el?: Element } | null>(null);
let laidOut = '';
function relayout(): void {
  const signature = [props.title, props.subtitle, String(backLinkProp.value), leftCount(), rightCount(), props.large].join('\u0000');
  if (signature === laidOut) return;
  laidOut = signature;
  sizeNavbar(engineRef.value?.$el);
}
onMounted(() => {
  laidOut = [props.title, props.subtitle, String(backLinkProp.value), leftCount(), rightCount(), props.large].join('\u0000');
});
onUpdated(relayout);
</script>

<template>
  <!--
    The engine's navbar decides once, at mount, whether it has a left and a
    right side (it reads its slots in a computed, and slots are not
    reactive), so both sides are always given and an empty one is hidden by
    class instead.
  -->
  <EngineNavbar
    ref="engineRef"
    :class="[
      'tnzi-mobile-navbar',
      {
        'tnzi-mobile-navbar--no-left': !backLinkProp && leftCount() === 0,
        'tnzi-mobile-navbar--no-right': rightCount() === 0,
      },
    ]"
    :title="props.title"
    :subtitle="props.subtitle"
    :large="props.large"
    :large-transparent="props.large && props.transparent"
    :transparent="props.transparent"
    :back-link="backLinkProp"
    :outline="props.outline"
    @back:click="emit('back')"
  >
    <template #left><slot name="left" /></template>
    <template #right><slot name="right" /></template>
    <template v-if="$slots.title" #title><slot name="title" /></template>
    <template v-if="$slots['title-large']" #title-large><slot name="title-large" /></template>
    <slot />
  </EngineNavbar>
</template>

<style>
/*
 * An empty side stays in the row with no width (not display: none): the
 * engine centres the title assuming the row is left / title / right spread
 * apart, and a missing third item would put the title at the far end.
 */
.tnzi-mobile-navbar--no-left > .navbar-inner > .left,
.tnzi-mobile-navbar--no-right > .navbar-inner > .right {
  visibility: hidden;
  flex: none;
  width: 0;
  min-width: 0;
  margin: 0;
  padding: 0;
  overflow: hidden;
  pointer-events: none;
}
</style>
