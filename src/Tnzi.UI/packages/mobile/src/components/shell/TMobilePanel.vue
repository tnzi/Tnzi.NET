<script setup lang="ts">
/**
 * TMobilePanel - a drawer beside the main view.
 *
 * Put it in `TMobileApp`'s default slot next to `TMobileView`. With `swipe`
 * it opens with a swipe from its screen edge; on pushed pages the main view
 * switches that swipe off so the edge belongs to the swipe back (see
 * `panelSwipeEnabled`). `v-model:opened` follows it.
 *
 * `surface`: `glass` (default) is the theme's translucent surface with the
 * page behind it blurred, so what lies under the drawer does not read through
 * its list; `solid` is opaque. The colour is `--tnzi-mobile-panel-bg` in both
 * (unset: the theme's panel colour for glass, the page background for solid).
 */
import { EnginePanel } from '../../engine/components';

defineOptions({ name: 'TMobilePanel' });

const props = withDefaults(defineProps<{
  side?: 'left' | 'right';
  /** `cover` slides over the view; `reveal` / `push` move the view aside; `floating` is an inset card. */
  effect?: 'cover' | 'reveal' | 'push' | 'floating';
  swipe?: boolean;
  /** Keep the drawer open at this window width and up (tablets). */
  visibleBreakpoint?: number;
  surface?: 'glass' | 'solid';
}>(), {
  side: 'left',
  effect: 'cover',
  swipe: true,
  visibleBreakpoint: undefined,
  surface: 'glass',
});

const opened = defineModel<boolean>('opened', { default: false });

defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EnginePanel
    :class="['tnzi-mobile-panel', `tnzi-mobile-panel--${props.surface}`]"
    :side="props.side"
    :effect="props.effect"
    :swipe="props.swipe"
    :visible-breakpoint="props.visibleBreakpoint"
    :opened="opened"
    @panel:opened="opened = true"
    @panel:closed="opened = false"
  >
    <div class="tnzi-mobile-panel__content">
      <slot />
    </div>
  </EnginePanel>
</template>

<style>
.tnzi-mobile-panel--glass {
  -webkit-backdrop-filter: saturate(180%) blur(var(--tnzi-mobile-panel-blur, 24px));
  backdrop-filter: saturate(180%) blur(var(--tnzi-mobile-panel-blur, 24px));
}
.tnzi-mobile-panel--solid {
  background-color: var(--tnzi-mobile-panel-bg, var(--f7-page-bg-color));
}
.tnzi-mobile-panel__content {
  height: 100%;
  overflow: auto;
  -webkit-overflow-scrolling: touch;
  padding-top: var(--f7-safe-area-top);
  padding-bottom: var(--f7-safe-area-bottom);
  box-sizing: border-box;
}
</style>
