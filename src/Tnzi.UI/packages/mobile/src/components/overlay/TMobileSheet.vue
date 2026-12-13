<script setup lang="ts">
/**
 * TMobileSheet - a bottom sheet: draggable, with optional stops and closed
 * by swiping it down. `v-model:opened` opens and closes it.
 *
 * Height and stops:
 * - a sheet of one fixed size: `height="92%"` (any CSS length), no
 *   `breakpoints`;
 * - stops: `breakpoints` are fractions of the sheet's full height, which is
 *   `height` when given and otherwise the whole screen below the status bar,
 *   so `:breakpoints="[0.5, 0.92]"` stops at half and at 92% of the screen
 *   (dragging further up opens it fully).
 *
 * `push`: while open, the page behind shrinks and sinks back (iOS style).
 * With stops, it does so from `pushBreakpoint` up (default: the highest
 * stop), so a half-open sheet leaves the page as it is.
 *
 * Bar: `title`, `cancelText` (`cancelDisabled`, which also keeps the
 * sheet from closing by a swipe or the backdrop), `confirmText` (`confirmDisabled`,
 * `confirmLoading`), `closeText` / `closeSide` render a `TMobileSheetBar`
 * under the handle (see there for the three shapes); its `cancel`, `confirm`
 * and `close` are re-emitted here. Cancel and close close the sheet; confirm
 * does not (close it when the save went through).
 *
 * Slots: `header` (above the scrolling body, under the handle and the bar;
 * header and body together fit the sheet's height), `bar-left` /
 * `bar-right` (a side of the bar), `default` (the body). The handle is the
 * `SheetHandle` part.
 */
import { computed, onBeforeUnmount, onMounted, provide, ref, useSlots, watch } from 'vue';
import { EngineSheet } from '../../engine/components';
import { ENGINE_SCROLL_AREA_CLASS, SHEET_FULL_HEIGHT, holdSheetOpen } from '../../engine/shell';
import { lendPageFrameToSorting } from '../../engine/sortable-frame';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileSheetHandle from './TMobileSheetHandle.vue';
import TMobileSheetBar from './TMobileSheetBar.vue';
import { MOBILE_SHEET_KEY } from './sheet-context';

defineOptions({ name: 'TMobileSheet' });

const props = withDefaults(defineProps<{
  /** Height of the fully open sheet (any CSS length). */
  height?: string;
  breakpoints?: number[];
  /** Below this stop the backdrop is not shown. */
  backdropBreakpoint?: number;
  swipeToClose?: boolean;
  backdrop?: boolean;
  /** Show the drag handle. */
  handle?: boolean;
  /** Shrink the page behind while the sheet is open (iOS style). */
  push?: boolean;
  /** With `push` and stops: the stop from which the page behind shrinks (default: the highest). */
  pushBreakpoint?: number;
  /** Title in the bar under the handle. */
  title?: string;
  /** Left bar button that closes the sheet (`true`: "Cancel"). */
  cancelText?: boolean | string;
  /**
   * The bar's cancel button cannot be tapped, and the sheet does not close
   * by a swipe, a tap on the backdrop or Escape (a save in flight).
   */
  cancelDisabled?: boolean;
  /** Bold right bar button that emits `confirm` (`true`: "Done"). */
  confirmText?: boolean | string;
  confirmDisabled?: boolean;
  confirmLoading?: boolean;
  /** Bold bar button that closes the sheet (`true`: "Done"). */
  closeText?: boolean | string;
  closeSide?: 'left' | 'right';
}>(), {
  height: undefined,
  breakpoints: undefined,
  backdropBreakpoint: undefined,
  swipeToClose: true,
  backdrop: true,
  handle: true,
  push: false,
  pushBreakpoint: undefined,
  title: undefined,
  cancelText: undefined,
  cancelDisabled: false,
  confirmText: undefined,
  confirmDisabled: false,
  confirmLoading: false,
  closeText: undefined,
  closeSide: 'right',
});

const opened = defineModel<boolean>('opened', { default: false });
const emit = defineEmits<{
  (e: 'breakpoint', value: number): void;
  (e: 'closed'): void;
  /** The bar's cancel button (the sheet then closes). */
  (e: 'cancel'): void;
  /** The bar's confirm button (the sheet stays open). */
  (e: 'confirm'): void;
  /** The bar's close button (the sheet then closes). */
  (e: 'close'): void;
}>();
defineSlots<{ default?: () => unknown; header?: () => unknown; 'bar-left'?: () => unknown; 'bar-right'?: () => unknown }>();
const slots = useSlots();

provide(MOBILE_SHEET_KEY, { close: () => { opened.value = false; } });

const hasBar = () =>
  props.title !== undefined ||
  [props.cancelText, props.confirmText, props.closeText].some(v => v !== undefined && v !== false) ||
  !!slots['bar-left'] ||
  !!slots['bar-right'];

const Handle = useMobileComponent('SheetHandle', TMobileSheetHandle);
const hasBreakpoints = computed(() => (props.breakpoints?.length ?? 0) > 0);
/**
 * The engine reads stops as fractions of the sheet's own height, whose
 * default is a fixed 260px: `[0.92]` would stop at about a third of a phone
 * screen. Without an explicit `height`, a sheet with stops is as tall as the
 * screen allows, so the fractions read as fractions of the screen.
 */
const pushFrom = computed(() => {
  if (!props.push || !hasBreakpoints.value) return undefined;
  return props.pushBreakpoint ?? Math.max(...(props.breakpoints ?? []));
});
const style = computed(() => {
  if (props.height) return { height: props.height };
  return hasBreakpoints.value ? { height: SHEET_FULL_HEIGHT } : undefined;
});

/**
 * Whether the body is the scroller the engine leaves to the finger. The
 * engine's swipe handler lets a touch scroll the content only when it starts
 * inside an element with its scroll-area class (`ENGINE_SCROLL_AREA_CLASS`) (and that content can still
 * scroll that way); any other vertical drag moves the sheet and cancels the
 * native scroll. So the body carries that class, and the engine's own rules
 * then decide as iOS does: the body scrolls while it can, and a drag down
 * from its top moves the sheet.
 *
 * With stops, only at the highest one (or fully open): below it a drag on the
 * body takes the sheet to the next stop rather than scrolling, as an iOS
 * sheet at its medium detent does.
 */
const stop = ref<number | undefined>(undefined);
const bodyScrolls = computed(() => {
  if (!hasBreakpoints.value) return true;
  const highest = Math.max(...(props.breakpoints ?? []));
  return stop.value !== undefined && stop.value >= highest;
});

// A sortable list in the body measures its drag against a page; the sheet,
// moved to the shell root when it opens, is in none (see sortable-frame.ts).
const body = ref<HTMLElement | null>(null);
let stopLending: (() => void) | undefined;
onMounted(() => {
  if (body.value) stopLending = lendPageFrameToSorting(body.value);
});
onBeforeUnmount(() => stopLending?.());

function onBreakpoint(value: number): void {
  stop.value = value;
  emit('breakpoint', value);
}

// While the cancel button is disabled the sheet's own ways to close are off too.
const engineSheet = ref<{ $el?: Element } | null>(null);
const holdOpen = () => holdSheetOpen(engineSheet.value?.$el, props.cancelDisabled);
watch(() => props.cancelDisabled, holdOpen);

function onOpen(): void {
  holdOpen();
}

function onClosed(): void {
  opened.value = false;
  stop.value = undefined;
  emit('closed');
}
</script>

<template>
  <EngineSheet
    ref="engineSheet"
    class="tnzi-mobile-sheet"
    :style="style"
    :opened="opened"
    :breakpoints="hasBreakpoints ? props.breakpoints : undefined"
    :backdrop-breakpoint="props.backdropBreakpoint"
    :swipe-to-close="props.swipeToClose"
    :backdrop="props.backdrop"
    :push="props.push"
    :push-breakpoint="pushFrom"
    @sheet:open="onOpen"
    @sheet:opened="opened = true"
    @sheet:closed="onClosed"
    @sheet:breakpoint="(_: unknown, value: number) => onBreakpoint(value)"
  >
    <!--
      The header sits inside the engine's inner box with the body (not in its
      fixed area outside it): the inner box is the sheet's full height, so a
      header beside it pushed the body's end below the sheet's bottom edge.
      Header and body now share that height and only the body scrolls.
    -->
    <div v-if="props.handle || hasBar() || $slots.header" class="tnzi-mobile-sheet__header">
      <component :is="Handle" v-if="props.handle" />
      <TMobileSheetBar
        v-if="hasBar()"
        :title="props.title"
        :cancel-text="props.cancelText"
        :cancel-disabled="props.cancelDisabled"
        :confirm-text="props.confirmText"
        :confirm-disabled="props.confirmDisabled"
        :confirm-loading="props.confirmLoading"
        :close-text="props.closeText"
        :close-side="props.closeSide"
        @cancel="emit('cancel')"
        @confirm="emit('confirm')"
        @close="emit('close')"
      >
        <template v-if="$slots['bar-left']" #left><slot name="bar-left" /></template>
        <template v-if="$slots['bar-right']" #right><slot name="bar-right" /></template>
      </TMobileSheetBar>
      <slot name="header" />
    </div>
    <div ref="body" class="tnzi-mobile-sheet__body" :class="{ [ENGINE_SCROLL_AREA_CLASS]: bodyScrolls }">
      <slot />
    </div>
  </EngineSheet>
</template>

<style>
.tnzi-mobile-sheet__header {
  flex: none;
}
.tnzi-mobile-sheet__body {
  flex: 1 1 auto;
  min-height: 0;
  overflow: auto;
  -webkit-overflow-scrolling: touch;
}
</style>
