/**
 * Overlay chrome primitives: the modal and drawer shells, and the renderless
 * provider that resets a hand-rolled NModal / NDrawer to the global theme and
 * the overlay control size (`headless/useOverlayTheme`).
 */
export { default as TModalShell } from './TModalShell.vue'
export { default as TDrawerShell } from './TDrawerShell.vue'
export { default as TOverlayTheme } from './TOverlayTheme.vue'
export {
  OVERLAY_WIDTHS,
  isOverlayWidthPreset,
  resolveOverlayWidth,
  type OverlayWidth,
  type OverlayWidthPreset,
  type DrawerWidth,
} from './overlay-width'
