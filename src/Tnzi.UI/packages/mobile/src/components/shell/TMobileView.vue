<script setup lang="ts">
/**
 * TMobileView - the main view: a stack of pages with native transitions and
 * the iOS swipe back, kept in step with vue-router (see `createRouterSync`),
 * and the page sheets presented over it (`MobileRoute.sheet`, see
 * `createMobileStacks`).
 *
 * The browser history follows the page stack (`historyEntries`): a pushed
 * page adds an entry, a back of one page goes back one, the rest replace.
 *
 * Which pages start a stack is `isRoot` (default: the routes flagged
 * `root`). Opening the app on a pushed page's address builds the pages under
 * it: its `parent` chain (`MobileRoute.parent`), or `home` when it names
 * none, so the back link goes where it belongs. Opening it on an address of
 * a sheet group shows `home` with the sheet on top.
 *
 * Every navigation of the view and its sheet goes through a gate: one
 * transition at a time, a tap on the page already opening ignored, a request
 * made mid-transition run after it (see `navigation-gate.ts`).
 *
 * On each page that comes on screen the drawer's swipe is switched on (root
 * page) or off (pushed page), handing the left edge to the swipe back; while
 * a sheet is open it is off.
 */
import { computed, getCurrentInstance, onBeforeUnmount, provide, shallowRef } from 'vue';
import { EngineView } from '../../engine/components';
import { toEngineRoutes } from '../../engine/routes';
import { endSwipeBackOnCancel, gateViewNavigation, restoreViewStack, whenViewLands, type GatedView } from '../../engine/navigation';
import { currentPage, pageFacts, setPanelSwipe } from '../../engine/shell';
import type { EngineObject } from '../../engine/framework7';
import { connectRouterSync, sameMobileUrl, type ConnectableRouter, type ViewChangeCause } from '../../headless/router-sync';
import { mobileParentChain, rootMatcherFromRoutes, routeTitleOf, sheetGroupOf, type MobileRoute } from '../../headless/mobile-routes';
import { createViewTitles } from '../../headless/view-titles';
import { createMobileStacks, type MobileStack } from '../../headless/mobile-stacks';
import { MOBILE_VIEW_KEY, panelSwipeEnabled } from '../../headless/mobile-shell';
import TMobileSheetStack from './TMobileSheetStack.vue';

defineOptions({ name: 'TMobileView', inheritAttrs: false });

const props = withDefaults(defineProps<{
  routes: MobileRoute[];
  /** vue-router to keep in step; defaults to the app's `$router`. `false` turns the sync off. */
  router?: ConnectableRouter | false;
  /** Which addresses start a stack. Default: the routes flagged `root`. */
  isRoot?: (path: string) => boolean;
  /** The page under a deep-linked pushed page whose route names no `parent`, and under a sheet. */
  home?: string;
  /** First address; defaults to the router's current one (or `home`). */
  url?: string;
  /** iOS swipe back. */
  swipeBack?: boolean;
  /** Which drawer's swipe follows the root / pushed rule. */
  panelSide?: 'left' | 'right';
  /**
   * The browser history follows the page stack: a pushed page adds an entry
   * and going back one page goes back one entry, so the browser's own back
   * (Android's back button, Safari's edge swipe) goes to the previous page.
   * False: every change replaces the entry (the history never grows).
   */
  historyEntries?: boolean;
}>(), {
  router: undefined,
  isRoot: undefined,
  home: '/',
  url: undefined,
  swipeBack: true,
  panelSide: 'left',
  historyEntries: true,
});

const emit = defineEmits<{
  /** The place changed (a page of the view or of a sheet); `url` is its address. */
  (e: 'navigated', url: string): void;
}>();

const mainRoutes = props.routes.filter(r => !r.sheet);
const engineRoutes = toEngineRoutes(mainRoutes);
const flaggedRoot = rootMatcherFromRoutes(props.routes);
const hasRootFlags = props.routes.some(r => r.root);
const isRoot = (path: string): boolean => (props.isRoot ? props.isRoot(path) : flaggedRoot(path));
const titles = createViewTitles(url => routeTitleOf(props.routes, url));
provide(MOBILE_VIEW_KEY, {
  isRoot,
  presentation: 'main',
  setTitle: titles.set,
  backTitleFor: titles.backTitleFor,
  replaceUrl: (from, to) => replacePageUrl(from, to),
});
const followHistory = () => titles.setHistory(mainNav?.history() ?? []);

const appRouter = getCurrentInstance()?.appContext.config.globalProperties.$router as ConnectableRouter | undefined;
const router = computed<ConnectableRouter | null>(() => (props.router === false ? null : props.router ?? appRouter ?? null));

const requested = props.url ?? router.value?.currentRoute.value.fullPath ?? props.home;
const requestedSheet = sheetGroupOf(props.routes, requested) !== undefined;
const initialUrl = requestedSheet ? props.home : requested;
const initialUnder = isRoot(initialUrl) || sameMobileUrl(initialUrl, props.home)
  ? []
  : mobileParentChain(props.routes, initialUrl, { isRoot, home: props.home, within: u => sheetGroupOf(props.routes, u) === undefined });

const mainView = shallowRef<EngineObject | null>(null);
let mainNav: GatedView | null = null;
/** Drops the start page's stack restore while it still waits (see `restoreViewStack`). */
let dropInitialRestore: (() => void) | null = null;
let sheetNav: GatedView | null = null;
/** Stops ending the sheet view's swipe back on `touchcancel` (see `endSwipeBackOnCancel`). */
let stopSheetCancel: (() => void) | null = null;
const cleanups: Array<() => void> = [];
/** Drops the pending deep link's stack restore (see `openDeepLink`). */
let dropLanding: (() => void) | null = null;

// --- the main view and its sheets as one place ---------------------------

interface OpenSheet {
  key: number;
  group: string;
  url: string;
  under: string[];
  open: boolean;
}
const sheet = shallowRef<OpenSheet | null>(null);
let sheetKeys = 0;
const sheetRoutes = (group: string) => props.routes.filter(r => r.sheet === group);

const mainStack: MobileStack = {
  currentUrl: () => mainNav?.currentUrl() ?? initialUrl,
  history: () => mainNav?.history() ?? [initialUrl],
  navigate: (url, options) => mainNav?.navigate(url, options),
  back: (options) => mainNav?.back(options),
  updateUrl: (url) => {
    mainNav?.updateCurrentUrl(url);
    followHistory();
  },
};

const stacks = createMobileStacks({
  routes: props.routes,
  main: mainStack,
  presenter: {
    open(group, url, under) {
      sheetNav?.dispose();
      sheetNav = null;
      sheet.value = { key: ++sheetKeys, group, url, under, open: true };
      setPanelSwipe(props.panelSide, false);
    },
    close() {
      if (sheet.value) sheet.value = { ...sheet.value, open: false };
    },
  },
});
cleanups.push(stacks.subscribe(url => emit('navigated', url)));

/** A page on top of the main view or of the open sheet changed its query in place. */
function replacePageUrl(from: string, to: string): boolean {
  if (!stacks.updateCurrentUrl(from, to)) return false;
  titles.rename(from, to);
  return true;
}

function onSheetViewInit(key: number, instance: EngineObject): void {
  const current = sheet.value;
  if (!current || current.key !== key) return;
  sheetNav = gateViewNavigation(instance, {
    redirect: (url, options) => stacks.redirectFromSheet(url, options),
    back: () => stacks.backFromSheet(),
  });
  restoreViewStack(instance, current.under);
  stopSheetCancel?.();
  stopSheetCancel = endSwipeBackOnCancel(instance);
  const announceSheet = announcerFor(instance, (url, cause) => {
    if (sheet.value?.key === key) stacks.sheetChanged(url, cause);
  });
  instance.router.on('routeChange', (route: EngineObject) => announceSheet(route, false));
  instance.router.on('routeChanged', (route: EngineObject) => announceSheet(route, true));
  stacks.sheetReady({
    currentUrl: () => sheetNav?.currentUrl(),
    history: () => sheetNav?.history() ?? [],
    navigate: (url, options) => sheetNav?.navigate(url, options),
    back: (options) => sheetNav?.back(options),
    updateUrl: (url) => sheetNav?.updateCurrentUrl(url),
  });
}

function onSheetClosed(key: number): void {
  if (sheet.value?.key !== key) return;
  sheetNav?.dispose();
  sheetNav = null;
  stopSheetCancel?.();
  stopSheetCancel = null;
  sheet.value = null;
  stacks.sheetClosed();
  const page = currentPage(mainView.value);
  if (page) setPanelSwipe(props.panelSide, swipeRule(page));
}

// --- the main view ----------------------------------------------------------

/**
 * The engine reports a route change before it updates its history on a
 * push (and after, on a back). The address sync tells a push from a back
 * and a replace by the history, so it hears of the change once the engine's
 * navigation step is over.
 */
function afterEngineHistory(run: () => void): void {
  queueMicrotask(() => {
    if (!unmounted) run();
  });
}

/**
 * Announce a view's route changes once its history has them. A swipe back
 * reports the page under as current when the finger lifts, but takes the
 * page off its history only when the slide has ended (and reports that with
 * `routeChanged`): announced at the lift, the change would read as a
 * replace. `ended`: the navigation is over (`routeChanged`), announce it
 * whatever the history says. Each place is announced once.
 */
function announcerFor(view: EngineObject, announce: (url: string, cause?: ViewChangeCause) => void): (route: EngineObject, ended: boolean) => void {
  let last = '';
  let swiped = false;
  // Emitted right before `routeChanged` when a swipe back takes the view back.
  view?.router?.on?.('swipebackAfterChange', () => {
    swiped = true;
  });
  return (route, ended) => {
    const url = String(route?.url ?? '');
    const cause: ViewChangeCause | undefined = ended && swiped ? 'swipe' : undefined;
    if (ended) swiped = false;
    afterEngineHistory(() => {
      const history: string[] = view?.router?.history ?? [];
      if (!ended && !sameMobileUrl(history[history.length - 1], url)) return;
      const key = `${url}\n${history.join('\n')}`;
      if (key === last) return;
      last = key;
      announce(url, cause);
    });
  };
}

function swipeRule(page: EngineObject): boolean {
  const facts = pageFacts(page);
  return panelSwipeEnabled({
    root: hasRootFlags || props.isRoot ? (facts.url ? isRoot(facts.url) : undefined) : undefined,
    historyLength: facts.historyLength,
  });
}

function onViewInit(instance: EngineObject): void {
  mainView.value = instance;
  const engineRouter = instance.router;
  mainNav = gateViewNavigation(instance, {
    redirect: (url, options) => stacks.redirectFromMain(url, options),
    back: () => stacks.backFromMain(),
  });
  cleanups.push(() => mainNav?.dispose());

  const onBeforeIn = (page: EngineObject) => {
    followHistory();
    // Hand the edge to the swipe back as soon as a pushed page starts
    // coming in; give it to the drawer only once a root page is fully in
    // (a cancelled back swipe never gets there).
    if (!swipeRule(page)) setPanelSwipe(props.panelSide, false);
  };
  const onAfterIn = (page: EngineObject) => {
    followHistory();
    if (!sheet.value) setPanelSwipe(props.panelSide, swipeRule(page));
  };
  // Both: `routeChanged` comes only at the end of an animated push or back
  // (a swipe back's included), never for a stack replaced by a root
  // navigation, which vue-router must follow as well.
  const announceMain = announcerFor(instance, (url, cause) => {
    followHistory();
    stacks.mainChanged(url, cause);
  });
  const onRouteChange = (route: EngineObject) => announceMain(route, false);
  const onRouteChanged = (route: EngineObject) => announceMain(route, true);
  engineRouter.on('pageBeforeIn', onBeforeIn);
  engineRouter.on('pageAfterIn', onAfterIn);
  engineRouter.on('routeChange', onRouteChange);
  engineRouter.on('routeChanged', onRouteChanged);
  cleanups.push(endSwipeBackOnCancel(instance));
  cleanups.push(() => {
    engineRouter.off('pageBeforeIn', onBeforeIn);
    engineRouter.off('pageAfterIn', onAfterIn);
    engineRouter.off('routeChange', onRouteChange);
    engineRouter.off('routeChanged', onRouteChanged);
  });

  dropInitialRestore = restoreViewStack(instance, initialUnder, initialUrl);
  cleanups.push(() => dropInitialRestore?.());
  followHistory();
  if (requestedSheet) stacks.openDeep(requested);

  const syncRouter = router.value;
  if (!syncRouter) return;
  // The router may still be resolving its first navigation when the view
  // starts (an auth guard, a lazy route): the sync is connected once it has,
  // and an address that differs from the one the view started on is opened
  // as a deep link (its parent chain under it), not pushed over the start page.
  const connect = () => {
    if (unmounted) return;
    const now = syncRouter.currentRoute.value.fullPath;
    if (!sameMobileUrl(now, requested)) openDeepLink(now);
    const { disconnect } = connectRouterSync(stacks.view, listener => stacks.subscribe(listener), syncRouter, isRoot, { historyEntries: props.historyEntries });
    cleanups.push(disconnect);
  };
  const ready = syncRouter.isReady?.();
  if (ready && typeof ready.then === 'function') ready.then(connect, connect);
  else connect();
}

/** Show `url` as if the app had been opened on it. */
function openDeepLink(url: string): void {
  if (sheetGroupOf(props.routes, url) !== undefined) {
    stacks.openDeep(url);
    return;
  }
  const view = mainView.value;
  if (!view || !mainNav) return;
  // The start page's stack, still waiting for the view to be free, is not this page's.
  dropInitialRestore?.();
  dropInitialRestore = null;
  if (isRoot(url) || sameMobileUrl(url, props.home)) {
    mainNav.navigate(url, { reloadAll: true, animate: false });
    return;
  }
  const under = mobileParentChain(props.routes, url, { isRoot, home: props.home, within: u => sheetGroupOf(props.routes, u) === undefined });
  dropLanding?.();
  dropLanding = whenViewLands(view, url, () => {
    dropLanding = null;
    restoreViewStack(view, under);
    followHistory();
  });
  mainNav.navigate(url, { reloadAll: true, animate: false });
}

let unmounted = false;
onBeforeUnmount(() => {
  unmounted = true;
  dropLanding?.();
  dropLanding = null;
  cleanups.splice(0).forEach(fn => fn());
  sheetNav?.dispose();
  sheetNav = null;
  stopSheetCancel?.();
  stopSheetCancel = null;
  mainNav = null;
  mainView.value = null;
});
</script>

<template>
  <EngineView
    v-bind="$attrs"
    class="tnzi-mobile-view"
    main
    :routes="engineRoutes"
    :url="initialUrl"
    :ios-swipe-back="swipeBack"
    :md-swipe-back="swipeBack"
    :browser-history="false"
    @view:init="onViewInit"
  />
  <TMobileSheetStack
    v-if="sheet"
    :key="sheet.key"
    :routes="sheetRoutes(sheet.group)"
    :url="sheet.url"
    :under="sheet.under"
    :open="sheet.open"
    :swipe-back="swipeBack"
    :stack-id="sheet.key"
    @view-init="onSheetViewInit"
    @close="stacks.closeSheet()"
    @closed="onSheetClosed"
  />
</template>
