/**
 * `@tnzi/ui-ai/controls` - the package's controls without the rest of it.
 *
 * The form controls, status pieces, list states (`TStateView`, `TEmptyState`,
 * `TTemplateRow`) and notes (`useToast`, `TToastHost`) of `components/controls`, plus the
 * structural pieces they are used with: the segmented control, the setting
 * rows, cards, lists and tables, the popover and dropdown menus with their
 * entries, and the tooltip directive. Everything
 * reachable from here imports only `vue` and `@iconify/vue` (and `uqr`, this
 * package's own dependency, which `TQrCode` loads on demand): no naive-ui, no
 * `@tnzi/ui`, no `@tnzi/core` (gate: `__tests__/conventions/controls-entry.test.ts`),
 * so a small app or a desktop window can build its pages from them without
 * those packages. The styles are in the package stylesheet (`style.css`).
 *
 * The same components are also exported from `@tnzi/ui-ai/components`.
 */
export * from './components/controls/index';
export { default as TSegmented } from './components/layout/TSegmented.vue';
export type { SegmentedOption, ElementAttrs } from './components/layout/page-toolbar';
export { default as TCarousel } from './components/layout/TCarousel.vue';
export { clampSlide, swipeTarget, followFinger, carouselKeyTarget, CAROUSEL_SWIPE_SHARE, CAROUSEL_FLICK_SPEED } from './components/layout/carousel';
export { createImageCache, IMAGE_CACHE_CONCURRENCY, IMAGE_CACHE_KEEP_UNUSED } from './headless/image-cache';
export type { ImageCache, ImageCacheOptions, ImageHandle, ImageLoader } from './headless/image-cache';
export { provideImageCache, IMAGE_CACHE_KEY } from './headless/image-cache-context';
export { default as TPopoverMenu } from './components/overlay/TPopoverMenu.vue';
export { default as TMenuPanel } from './components/overlay/TMenuPanel.vue';
export { default as TDropdownMenu } from './components/overlay/TDropdownMenu.vue';
export { default as TMenuItem } from './components/overlay/TMenuItem.vue';
export { default as TMenuSeparator } from './components/overlay/TMenuSeparator.vue';
export { default as TContextMenu } from './components/overlay/TContextMenu.vue';
export { default as TMenuSubmenu } from './components/overlay/TMenuSubmenu.vue';
export { default as TPopover } from './components/overlay/TPopover.vue';
export { vTooltip, createTooltip, TOOLTIP_DELAY_MS, TOOLTIP_SIDE_ATTRIBUTE, TOOLTIP_LONG_PRESS_MS, TOOLTIP_TOUCH_SHOW_MS } from './headless/tooltip';
export { useElementSize } from './headless/useElementSize';
export type { ElementSize, UseElementSizeOptions } from './headless/useElementSize';
export { useDeferredBusy, BUSY_SPINNER_DELAY_MS, BUSY_SPINNER_MIN_DURATION_MS } from './headless/useDeferredBusy';
export type { DeferredBusy, DeferredBusyOptions } from './headless/useDeferredBusy';
export type { TooltipOptions, TooltipValue, TooltipController } from './headless/tooltip';
export { default as TSettingGroup } from './components/layout/TSettingGroup.vue';
export { default as TSettingRow } from './components/layout/TSettingRow.vue';
export { default as TCard } from './components/layout/TCard.vue';
export { default as TCardGrid } from './components/layout/TCardGrid.vue';
export { default as TList } from './components/layout/TList.vue';
export { default as TListItem } from './components/layout/TListItem.vue';
export type { ListSize } from './components/layout/list-context';
export { default as TTable } from './components/layout/TTable.vue';
export { default as TResizeHandle } from './components/layout/TResizeHandle.vue';
export type { TableColumn, TableSort } from './components/layout/TTable.vue';
export { applyControlsTheme, controlsAccentVars, CONTROLS_ACCENT_VARS } from './theme/controls-theme';
export type { ControlsThemeMode, ControlsThemeOptions } from './theme/controls-theme';
export { CONTROLS_ICON_NAMES, disableRemoteIcons } from './controls-icons';

/* Size tiers and theming: the control scope, and the theme compiler (pure). */
export {
  CONTROL_SIZES, DEFAULT_CONTROL_SIZE, DEFAULT_COARSE_CONTROL_SIZE, isControlSize, useControlSize, useControlScope,
  useConfigScopeAttrs, usePointerCoarse, controlVars, createAiConfig, CONTROL_SCOPE_KEY,
} from './headless/control-config';
export type { ControlSize, ControlScope, ConfigScopeAttrs, AiConfigOptions } from './headless/control-config';
export { defineAiTheme, compileAiTheme, aiThemeCss, AI_COMPONENT_TOKENS } from './theme/compile';
export type { AiTheme, AiThemeLayer, AiCommonTokens, CompiledAiTheme } from './theme/compile';
export { applyAiTheme, resetAiTheme, registerAiTheme, createScopedAiTheme } from './theme/apply';

/* The controls' words in the page's language, without the package catalogue (`@tnzi/ui-ai/locales/controls-*`). */
export { createControlsI18nPlugin } from './i18n/controls-plugin';
export type { ControlsI18nPlugin, ControlsI18nPluginOptions } from './i18n/controls-plugin';
export type { AiControlsMessages } from './locales/controls-en';
