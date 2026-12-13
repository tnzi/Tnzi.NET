<script setup lang="ts">
/**
 * TMobileSheetStack - a page sheet with a navigation stack of its own, as
 * iOS presents Settings: it slides up over the current page, which shrinks
 * and sinks back; pages inside push and pop with back and the edge swipe;
 * a swipe down (or the root page's close button) closes it.
 *
 * Internal to `TMobileView`, which renders one for the routes of the open
 * sheet group (`MobileRoute.sheet`) and decides what goes in it
 * (`createMobileStacks`).
 */
import { inject, onMounted, provide, ref, watch } from 'vue';
import { EnginePopup, EngineView } from '../../engine/components';
import { toEngineRoutes } from '../../engine/routes';
import type { EngineObject } from '../../engine/framework7';
import { decodeMobilePath } from '../../headless/router-sync';
import type { MobileRoute } from '../../headless/mobile-routes';
import { MOBILE_VIEW_KEY } from '../../headless/mobile-shell';
import { routeTitleOf } from '../../headless/mobile-routes';
import { createViewTitles } from '../../headless/view-titles';

defineOptions({ name: 'TMobileSheetStack' });

const props = withDefaults(defineProps<{
  /** Identifies this opening in the events. */
  stackId: number;
  routes: MobileRoute[];
  /** Page on top when the sheet opens. */
  url: string;
  /** Pages under it (a deep link), bottom first. */
  under?: string[];
  /** false starts closing it. */
  open?: boolean;
  swipeBack?: boolean;
}>(), {
  under: () => [],
  open: true,
  swipeBack: true,
});

const emit = defineEmits<{
  (e: 'view-init', id: number, view: EngineObject): void;
  /** The sheet is gone (closed by `open` going false, a swipe down, or the engine). */
  (e: 'closed', id: number): void;
  /** The close button or a swipe asked to close (before the animation). */
  (e: 'close'): void;
}>();

const engineRoutes = toEngineRoutes(props.routes);
const rootPath = decodeMobilePath((props.under[0] ?? props.url).split(/[?#]/)[0] ?? '/');

const titles = createViewTitles(url => routeTitleOf(props.routes, url));
// The main view owns the stacks; a page in the sheet changes its query through it.
const mainView = inject(MOBILE_VIEW_KEY, null);
provide(MOBILE_VIEW_KEY, {
  replaceUrl: (from, to) => {
    if (!mainView?.replaceUrl?.(from, to)) return false;
    titles.rename(from, to);
    return true;
  },
  isRoot: path => decodeMobilePath(path.split(/[?#]/)[0] ?? path) === rootPath,
  presentation: 'sheet',
  close: () => emit('close'),
  setTitle: titles.set,
  backTitleFor: titles.backTitleFor,
});

/** The sheet's history, for the back links' titles. */
function onViewInit(view: EngineObject): void {
  const follow = () => titles.setHistory([...(view?.router?.history ?? [])]);
  follow();
  view?.router?.on?.('routeChange', follow);
  view?.router?.on?.('pageBeforeIn', follow);
  view?.router?.on?.('pageAfterIn', follow);
  view?.router?.on?.('routeUrlUpdate', follow);
  emit('view-init', props.stackId, view);
  follow();
}

// Mounted closed and opened right after, so it slides in.
const opened = ref(false);
onMounted(() => {
  requestAnimationFrame(() => {
    opened.value = props.open;
  });
});
watch(() => props.open, (value) => {
  opened.value = value;
});

function onClose(): void {
  if (props.open) emit('close');
}
</script>

<template>
  <EnginePopup
    class="tnzi-mobile-sheet-stack"
    :opened="opened"
    push
    swipe-to-close
    @popup:close="onClose"
    @popup:closed="emit('closed', props.stackId)"
  >
    <EngineView
      class="tnzi-mobile-sheet-stack__view"
      :routes="engineRoutes"
      :url="props.url"
      :ios-swipe-back="props.swipeBack"
      :md-swipe-back="props.swipeBack"
      :browser-history="false"
      @view:init="onViewInit"
    />
  </EnginePopup>
</template>

<style>
.tnzi-mobile-sheet-stack__view {
  height: 100%;
}
</style>
