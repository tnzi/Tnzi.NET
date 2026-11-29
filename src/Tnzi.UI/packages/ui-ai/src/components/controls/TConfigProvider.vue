<script setup lang="ts">
/**
 * TConfigProvider - the size and theme of a subtree.
 *
 *   <TConfigProvider size="tiny">                          compact controls here
 *   <TConfigProvider :theme="{ Notice: { fontSize: '13px' } }">   tokens for this subtree
 *   <TConfigProvider theme="compact">                       a theme registered by name
 *   <TConfigProvider :theme="null">                         the defaults, whatever is around
 *
 * Controls inside take `size` unless they say otherwise; on a coarse pointer
 * they take `coarseSize` (inherited; a scope that sets `size` alone keeps that
 * size on touch too). The element is `display: contents` by default, so it adds
 * no box to the layout; `tag` makes it a real container. Overlays that teleport
 * out of it (menus, dialogs) carry its theme and size with them.
 */
import { computed, onBeforeUnmount, provide, watch, type ComputedRef } from 'vue';
import {
  CONTROL_SCOPE_KEY,
  controlVars,
  effectiveScopeSize,
  isControlSize,
  useControlScope,
  usePointerCoarse,
  type ControlScope,
  type ControlSize,
} from '../../headless/control-config';
import { createScopedAiTheme, type ScopedAiTheme } from '../../theme/apply';
import type { AiTheme } from '../../theme/compile';

const props = withDefaults(
  defineProps<{
    size?: ControlSize;
    /** Size on a coarse pointer; `null` keeps `size`. Inherited when absent. */
    coarseSize?: ControlSize | null;
    /** A theme object for this subtree, a registered theme's name, or `null` for the defaults. */
    theme?: AiTheme | string | null;
    /** The element. Default a `div` with `display: contents`. */
    tag?: string;
    /** Render the element as a real box (when `tag` is a container you style). */
    box?: boolean;
  }>(),
  { size: undefined, coarseSize: undefined, theme: undefined, tag: 'div', box: false },
);

const outer = useControlScope();
const isCoarse = usePointerCoarse();

let scoped: ScopedAiTheme | null = null;

const themeObject = computed<AiTheme | null>(() =>
  props.theme && typeof props.theme === 'object' ? props.theme : null,
);

watch(
  themeObject,
  (theme) => {
    if (theme) {
      if (scoped) scoped.update(theme);
      else scoped = createScopedAiTheme(theme);
    } else if (scoped) {
      scoped.dispose();
      scoped = null;
    }
  },
  { immediate: true, deep: true },
);

onBeforeUnmount(() => scoped?.dispose());

const scope: ComputedRef<ControlScope> = computed(() => {
  const parent = outer.value;
  const ownSize = isControlSize(props.size) ? props.size : undefined;
  const coarseSize =
    props.coarseSize !== undefined ? props.coarseSize : ownSize ? null : parent.coarseSize;
  const named = typeof props.theme === 'string' ? props.theme : undefined;
  return {
    size: ownSize ?? parent.size,
    coarseSize,
    themeClass: themeObject.value && scoped ? scoped.className : named || props.theme === null ? undefined : parent.themeClass,
    themeName: named ?? (props.theme === null ? undefined : parent.themeName),
    unthemed: props.theme === null ? true : parent.unthemed,
  };
});

provide(CONTROL_SCOPE_KEY, scope);

const rootClass = computed(() => [
  't-config-provider',
  { 't-config-provider--box': props.box },
  themeObject.value && scoped ? scoped.className : null,
]);
const rootStyle = computed(() => controlVars(effectiveScopeSize(scope.value, isCoarse.value)));
</script>

<template>
  <component
    :is="tag"
    :class="rootClass"
    :style="rootStyle"
    :data-tnzi-ai-theme="typeof theme === 'string' ? theme : undefined"
    :data-tnzi-ai-unthemed="theme === null ? '' : undefined"
  >
    <slot />
  </component>
</template>

<style>
.t-config-provider:not(.t-config-provider--box) {
  display: contents;
}
</style>
