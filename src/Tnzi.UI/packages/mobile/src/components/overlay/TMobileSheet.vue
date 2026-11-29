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
 * Slots: `header` (above the scrolling body, under the handle; header and
 * body together fit the sheet's height),
 * `default` (the body). The handle is the `SheetHandle` part.
 */
import { computed, ref } from 'vue';
import { EngineSheet } from '../../engine/components';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileSheetHandle from './TMobileSheetHandle.vue';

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
}>(), {
  height: undefined,
  breakpoints: undefined,
  backdropBreakpoint: undefined,
  swipeToClose: true,
  backdrop: true,
  handle: true,
  push: false,
  pushBreakpoint: undefined,
});

const opened = defineModel<boolean>('opened', { default: false });
const emit = defineEmits<{ (e: 'breakpoint', value: number): void; (e: 'closed'): void }>();
defineSlots<{ default?: () => unknown; header?: () => unknown }>();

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
const FULL_HEIGHT = 'calc(100% - var(--f7-safe-area-top) - 10px)';
const style = computed(() => {
  if (props.height) return { height: props.height };
  return hasBreakpoints.value ? { height: FULL_HEIGHT } : undefined;
});

/**
 * Whether the body is the scroller the engine leaves to the finger. The
 * engine's swipe handler lets a touch scroll the content only when it starts
 * inside an element with its `page-content` class (and that content can still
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

function onBreakpoint(value: number): void {
  stop.value = value;
  emit('breakpoint', value);
}

function onClosed(): void {
  opened.value = false;
  stop.value = undefined;
  emit('closed');
}
</script>

<template>
  <EngineSheet
    class="tnzi-mobile-sheet"
    :style="style"
    :opened="opened"
    :breakpoints="hasBreakpoints ? props.breakpoints : undefined"
    :backdrop-breakpoint="props.backdropBreakpoint"
    :swipe-to-close="props.swipeToClose"
    :backdrop="props.backdrop"
    :push="props.push"
    :push-breakpoint="pushFrom"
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
    <div v-if="props.handle || $slots.header" class="tnzi-mobile-sheet__header">
      <component :is="Handle" v-if="props.handle" />
      <slot name="header" />
    </div>
    <div class="tnzi-mobile-sheet__body" :class="{ 'page-content': bodyScrolls }">
      <slot />
    </div>
  </EngineSheet>
</template>

<style>
.tnzi-mobile-sheet {
  border-top-left-radius: var(--f7-sheet-border-radius);
  border-top-right-radius: var(--f7-sheet-border-radius);
}
.tnzi-mobile-sheet .sheet-modal-inner {
  display: flex;
  flex-direction: column;
}
.tnzi-mobile-sheet__header {
  flex: none;
}
.tnzi-mobile-sheet__body {
  flex: 1 1 auto;
  min-height: 0;
  overflow: auto;
  -webkit-overflow-scrolling: touch;
  padding-bottom: var(--f7-safe-area-bottom);
}
/*
 * The engine's `page-content` class is on the body only for its touch
 * handling (see `bodyScrolls`); its page layout does not apply in a sheet:
 * no full height, page padding, stacking or positioning, and a searchbar in
 * the body keeps its bar look instead of the in-page card look.
 */
.tnzi-mobile-sheet__body.page-content {
  height: auto;
  padding-top: 0;
  padding-bottom: var(--f7-safe-area-bottom);
  position: static;
  z-index: auto;
}
.tnzi-mobile-sheet__body.page-content .searchbar:not(.searchbar-inline) {
  margin: 0;
  width: 100%;
  border-radius: 0;
  box-shadow: none;
}
.tnzi-mobile-sheet__body.page-content .searchbar:not(.searchbar-inline) .searchbar-inner {
  border-radius: 0;
}
.tnzi-mobile-sheet__body.page-content .searchbar:not(.searchbar-inline) input[type='search'],
.tnzi-mobile-sheet__body.page-content .searchbar:not(.searchbar-inline) input[type='text'] {
  border-radius: var(--f7-searchbar-input-border-radius);
}
</style>
