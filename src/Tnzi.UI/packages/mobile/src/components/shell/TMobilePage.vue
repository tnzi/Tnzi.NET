<script setup lang="ts">
/**
 * TMobilePage - one page of the stack: navbar on top, scrolling content,
 * fixed parts (toolbar, composer) at the bottom.
 *
 * Slots: `navbar` (the whole bar; otherwise `title` renders the `Navbar`
 * part with `navbar-left` / `navbar-right`, where `TMobileNavbarButton`s
 * go; `menuButton` puts a drawer button on the left), `fixed` (outside the scrolling
 * content: `TMobileMessagebar`, a toolbar), `default` (the content).
 *
 * Lifecycle: the page provides a lifecycle its content listens to
 * (`onPageEnter`, `onPageReenter`, `onPageLeave`, `usePageSnapshot`) and
 * emits `enter` / `reenter` / `leave` / `transition` itself. Refresh data
 * on `reenter`, not on the way in: see `page-lifecycle.ts`.
 *
 * Pull to refresh: `pullToRefresh` + `@refresh="done => ..."`; call `done`
 * when finished, or drive `refreshing` and set it back to false.
 * Scrolling area: `usePageScroll()` (in the page or anything inside it) or
 * the exposed `scrollElement()`.
 * Load more: `infinite` + `@load-more`, emitted only while `!loadingMore` and
 * `hasMore`; the `Preloader` part shows under the content while loading.
 */
import { computed, inject, onBeforeUnmount, onMounted, ref, useSlots, watch } from 'vue';
import { EnginePage } from '../../engine/components';
import { ENGINE_PAGE_EVENTS, onSwipeBackCancelled, pageScrollElement, pageTransition } from '../../engine/shell';
import { MOBILE_PAGE_SCROLL_KEY, providePageScroll } from '../../headless/page-scroll';
import type { EngineObject } from '../../engine/framework7';
import { providePageLifecycle, usePageLifecycle, type MobilePageTransition } from '../../headless/page-lifecycle';
import { useMobileRoute } from '../../headless/mobile-routes';
import { useMobileView } from '../../headless/mobile-shell';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileNavbar from './TMobileNavbar.vue';
import TMobileNavbarButton from './TMobileNavbarButton.vue';
import { useMobileI18n } from '../../i18n';
import TMobilePreloader from '../overlay/TMobilePreloader.vue';

defineOptions({ name: 'TMobilePage' });

const props = withDefaults(defineProps<{
  /** Page name (a `data-name` on the root, handy for styling). */
  name?: string;
  title?: string;
  subtitle?: string;
  /** Large collapsing title (iOS style). */
  largeTitle?: boolean;
  /**
   * A menu button on the left of the default navbar that opens a drawer
   * (`true` = the left one), shown when there is no back link and no
   * `#navbar-left`. Rendered through the `NavbarButton` part.
   */
  menuButton?: boolean | 'left' | 'right';
  /** Back link in the default navbar. Default: on unless this is a root page. */
  backLink?: boolean | string;
  /**
   * A close button on the right of the default navbar, for the root page of
   * a page sheet (`MobileRoute.sheet`). Default: shown there when there is no
   * `#navbar-right`; `false` hides it, a string is its text (default the
   * localised "Done"). Elsewhere it does nothing.
   */
  closeButton?: boolean | string;
  pullToRefresh?: boolean;
  /** Controlled pull to refresh: the spinner closes when this goes back to false. */
  refreshing?: boolean;
  infinite?: boolean;
  loadingMore?: boolean;
  hasMore?: boolean;
  /** The content is a message list (keeps it scrolled to the newest message). */
  messages?: boolean;
  /** Turn the swipe back off for this page. */
  noSwipeBack?: boolean;
  /** Render the default slot without the scrolling content wrapper. */
  pageContent?: boolean;
}>(), {
  name: undefined,
  title: undefined,
  subtitle: undefined,
  largeTitle: false,
  backLink: undefined,
  closeButton: undefined,
  menuButton: false,
  pullToRefresh: false,
  refreshing: undefined,
  infinite: false,
  loadingMore: false,
  hasMore: true,
  messages: false,
  noSwipeBack: false,
  pageContent: true,
});

const emit = defineEmits<{
  (e: 'transition', transition: MobilePageTransition): void;
  /** Fully on screen (every time, the first included). */
  (e: 'enter', transition: MobilePageTransition): void;
  /** Fully back on screen after being covered. */
  (e: 'reenter', transition: MobilePageTransition): void;
  /** Starts going off screen. */
  (e: 'leave', transition: MobilePageTransition): void;
  (e: 'refresh', done: () => void): void;
  (e: 'load-more'): void;
}>();

const slots = useSlots();
defineSlots<{
  default?: () => unknown;
  navbar?: () => unknown;
  'navbar-left'?: () => unknown;
  'navbar-right'?: () => unknown;
  fixed?: () => unknown;
}>();

// The route wrapper provides the page's lifecycle above the page component;
// a page outside a view (in a drawer) gets its own.
const lifecycle = usePageLifecycle() ?? providePageLifecycle();
// Same for the scrolling area (`usePageScroll`).
const scroll = inject(MOBILE_PAGE_SCROLL_KEY, null) ?? providePageScroll();
const engineRef = ref<{ $el?: Element } | null>(null);
onMounted(() => {
  scroll.element.value = pageScrollElement(engineRef.value?.$el);
});
const route = useMobileRoute();
const view = useMobileView();
const Navbar = useMobileComponent('Navbar', TMobileNavbar);
const NavbarButton = useMobileComponent('NavbarButton', TMobileNavbarButton);
const { t } = useMobileI18n();
const Preloader = useMobileComponent('Preloader', TMobilePreloader);

const showBack = computed<boolean | string>(() => {
  if (props.backLink !== undefined) return props.backLink;
  if (!route || !view) return false;
  return !view.isRoot(route.path || route.url);
});
// Plain functions, not computeds: they read the slots, which are not
// reactive, and a slot passed behind a v-if appears after mount.
const showMenu = () => props.menuButton !== false && !slots['navbar-left'] && showBack.value === false;
const menuSide = computed(() => (props.menuButton === 'right' ? 'right' : 'left'));
const showClose = () => {
  if (props.closeButton === false || !view?.close || view.presentation !== 'sheet') return false;
  if (props.closeButton === undefined && slots['navbar-right']) return false;
  return showBack.value === false;
};
const closeText = computed(() => (typeof props.closeButton === 'string' ? props.closeButton : t('common.done')));
const hasDefaultNavbar = () => !slots.navbar && (props.title !== undefined || !!slots['navbar-left'] || !!slots['navbar-right'] || showMenu() || showClose());

const pageEl = ref<HTMLElement | null>(null);
let offSwipeReset: (() => void) | null = null;

function feed(event: string, page: EngineObject): void {
  if (event === 'page:init') {
    pageEl.value = page?.el ?? null;
    offSwipeReset?.();
    offSwipeReset = onSwipeBackCancelled(page, (currentEl) => {
      if (currentEl && currentEl === pageEl.value) feed('restore', page);
    });
  }
  const transition: MobilePageTransition =
    event === 'restore' ? { phase: 'restore', direction: 'none', swipeBack: true } : pageTransition(event, page);
  lifecycle.emit(transition);
  emit('transition', transition);
  if (transition.phase === 'afterIn') {
    emit('enter', transition);
    if (lifecycle.visits.value > 1) emit('reenter', transition);
  }
  if (transition.phase === 'beforeOut') emit('leave', transition);
}

const pageListeners = Object.fromEntries(
  ENGINE_PAGE_EVENTS.map(event => [
    // Vue's listener key for the emitted `page:init` is `onPage:init`.
    `on${event.charAt(0).toUpperCase()}${event.slice(1)}`,
    (page: EngineObject) => feed(event, page),
  ]),
);

defineExpose({
  /** The page's scrolling element (see also `usePageScroll`). */
  scrollElement: () => scroll.element.value,
});

onBeforeUnmount(() => {
  scroll.element.value = null;
  offSwipeReset?.();
  offSwipeReset = null;
});

let pendingDone: (() => void) | null = null;
function onPtrRefresh(done: () => void): void {
  pendingDone = () => {
    pendingDone = null;
    done();
  };
  emit('refresh', () => pendingDone?.());
}
watch(() => props.refreshing, (now, before) => {
  if (before && !now) pendingDone?.();
});

function onInfinite(): void {
  if (props.loadingMore || !props.hasMore) return;
  emit('load-more');
}
</script>

<template>
  <EnginePage
    ref="engineRef"
    class="tnzi-mobile-page"
    :name="props.name"
    :ptr="props.pullToRefresh"
    :infinite="props.infinite"
    :infinite-preloader="false"
    :messages-content="props.messages"
    :no-swipeback="props.noSwipeBack"
    :page-content="props.pageContent"
    :with-navbar-large="props.largeTitle && hasDefaultNavbar() ? true : undefined"
    v-bind="pageListeners"
    @ptr:refresh="onPtrRefresh"
    @infinite="onInfinite"
  >
    <template #fixed>
      <slot name="navbar">
        <component
          :is="Navbar"
          v-if="hasDefaultNavbar()"
          :title="props.title"
          :subtitle="props.subtitle"
          :large="props.largeTitle"
          :back-link="showBack"
        >
          <template v-if="slots['navbar-left']" #left><slot name="navbar-left" /></template>
          <template v-else-if="showMenu()" #left>
            <component :is="NavbarButton" class="tnzi-mobile-page__menu" :label="t('common.menu')" :open-panel="menuSide">
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M4 7h16M4 12h16M4 17h16" /></svg>
            </component>
          </template>
          <template v-if="slots['navbar-right'] || showClose()" #right>
            <slot name="navbar-right" />
            <component :is="NavbarButton" v-if="showClose()" class="tnzi-mobile-page__close" :text="closeText" strong @click="view?.close?.()" />
          </template>
        </component>
      </slot>
      <slot name="fixed" />
    </template>
    <slot />
    <div v-if="props.infinite && props.loadingMore" class="tnzi-mobile-page__more">
      <component :is="Preloader" />
    </div>
  </EnginePage>
</template>

<style>
.tnzi-mobile-page__more {
  display: flex;
  justify-content: center;
  padding: 16px 0 calc(16px + var(--f7-safe-area-bottom));
}
</style>
