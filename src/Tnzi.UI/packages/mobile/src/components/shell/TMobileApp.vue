<script setup lang="ts">
/**
 * TMobileApp - the root of a phone app shell.
 *
 * Holds the drawer(s) and the main view (default slot), pinned over the
 * visible part of the screen. While `active` is false (signed out) the slot
 * `outside` renders instead, as a plain web page outside the shell.
 *
 * The engine allows one app per page. The first time `active` is true the
 * app is created; from then on its root stays in the document for the life
 * of the page (hidden while inactive), and each activation mounts the slot
 * afresh, so a new sign-in starts with a clean page stack and no page of the
 * previous session survives. No full page reload is needed after sign-out.
 *
 * `class` / `style` / attributes land on the outer `.tnzi-mobile-root`;
 * `--tnzi-mobile-*` tokens set there reach the shell and the outside page.
 */
import { computed, onBeforeUnmount, provide, ref, watch, type FunctionalComponent } from 'vue';
import { EngineApp } from '../../engine/components';
import { engineApp, installEngine, withBaseAppParams } from '../../engine/framework7';
import { closePanel, keepDocumentDarkClass, openPanel } from '../../engine/shell';
import { usePinnedViewport } from '../../headless/usePinnedViewport';
import { useEdgeSwipeGuard } from '../../headless/edge-swipe-guard';
import { MOBILE_SHELL_KEY, type MobileShell } from '../../headless/mobile-shell';
import { MOBILE_APP_CLASS } from '../../theme/tokens';

defineOptions({ name: 'TMobileApp' });

const props = withDefaults(defineProps<{
  /** The shell is in use (signed in). While false, the `outside` slot renders. */
  active?: boolean;
  /** Visual theme: `auto` follows the device (iOS look on iPhone, Material on Android). */
  theme?: 'auto' | 'ios' | 'md';
  /** Accent colour; the engine derives shades and tints from it. */
  primaryColor?: string;
  /** Pin the shell over the visual viewport (keyboard handling). */
  pinViewport?: boolean;
  /** Window minus visible height above which the keyboard counts as open (px). */
  keyboardThreshold?: number;
  /**
   * On iOS and iPadOS, cancel touches that start within 20px of the screen's
   * left or right edge (unless on a link, a button or a field), which keeps
   * Safari's own edge swipe from competing with the views' swipe back. It also
   * stops a scroll started on the very edge. Off by default.
   */
  edgeSwipeGuard?: boolean;
  /**
   * Extra parameters for the engine, passed as they are except for the ones
   * the shell needs (its external-links rule is kept beside yours).
   * Engine-specific and outside the stable API: prefer the props above.
   */
  engineOptions?: Record<string, unknown>;
}>(), {
  active: true,
  theme: 'auto',
  primaryColor: undefined,
  pinViewport: true,
  keyboardThreshold: undefined,
  edgeSwipeGuard: false,
  engineOptions: undefined,
});

const emit = defineEmits<{
  /** The engine app exists (fires once per page). */
  (e: 'ready'): void;
}>();

defineSlots<{
  default?: () => unknown;
  outside?: () => unknown;
}>();

installEngine();

/** Renders its slot; re-keyed on every activation so the views start afresh. */
const SessionScope: FunctionalComponent = (_props, { slots }) => slots.default?.();

const started = ref(props.active);
const session = ref(0);
const ready = ref(false);
watch(() => props.active, (on) => {
  if (on) {
    started.value = true;
    session.value += 1;
  }
});

const rootEl = ref<HTMLElement | null>(null);
const { keyboardOpen } = usePinnedViewport(
  rootEl,
  () => props.active && props.pinViewport,
  { keyboardThreshold: props.keyboardThreshold },
);

useEdgeSwipeGuard(() => props.active && props.edgeSwipeGuard);

const appParams = computed(() => withBaseAppParams({
  theme: props.theme,
  ...(props.primaryColor ? { colors: { primary: props.primaryColor } } : {}),
  ...(props.engineOptions ?? {}),
}));

watch(() => props.primaryColor, (color) => {
  if (color) engineApp()?.setColorTheme?.(color);
});

let wasDark = false;
let stopDark: (() => void) | null = null;
function beforeEngineMount(): void {
  wasDark = typeof document !== 'undefined' && document.documentElement.classList.contains('dark');
}
function engineMounted(): void {
  stopDark?.();
  stopDark = keepDocumentDarkClass(wasDark);
  ready.value = true;
  emit('ready');
}
onBeforeUnmount(() => {
  stopDark?.();
  stopDark = null;
});

const shell: MobileShell = {
  ready: computed(() => ready.value && props.active),
  keyboardOpen,
  navigate(url, options = {}) {
    const view = engineApp()?.views?.main;
    view?.router?.navigate(url, {
      ...(options.root ? { reloadAll: true } : {}),
      ...(options.animate === false ? { animate: false } : {}),
    });
  },
  back() {
    engineApp()?.views?.main?.router?.back();
  },
  openPanel(side = 'left') {
    openPanel(side);
  },
  closePanel(side = 'left') {
    closePanel(side);
  },
};
provide(MOBILE_SHELL_KEY, shell);
</script>

<template>
  <div class="tnzi-mobile-root">
  <div
    v-if="started"
    ref="rootEl"
    :class="[
      MOBILE_APP_CLASS,
      { 'tnzi-mobile-app--inactive': !active, 'tnzi-mobile-app--keyboard': keyboardOpen },
    ]"
  >
    <EngineApp v-bind="appParams" @vue:before-mount="beforeEngineMount" @vue:mounted="engineMounted">
      <SessionScope v-if="active" :key="session">
        <slot />
      </SessionScope>
    </EngineApp>
  </div>
  <div v-if="!active" class="tnzi-mobile-outside">
    <slot name="outside" />
  </div>
  </div>
</template>
