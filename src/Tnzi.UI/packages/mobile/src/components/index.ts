/**
 * @tnzi/mobile/components
 *
 * The shell and the wrapped components. Apps use these, never the engine
 * underneath, so the engine can change without the apps changing.
 */

// Shell
export { default as TMobileApp } from './shell/TMobileApp.vue';
export { default as TMobileView } from './shell/TMobileView.vue';
export { default as TMobilePanel } from './shell/TMobilePanel.vue';
export { default as TMobilePage } from './shell/TMobilePage.vue';
export { default as TMobileNavbar } from './shell/TMobileNavbar.vue';
export { default as TMobileNavbarButton } from './shell/TMobileNavbarButton.vue';

// Lists
export { default as TMobileList } from './list/TMobileList.vue';
export { default as TMobileListItem } from './list/TMobileListItem.vue';
export { default as TMobileSwipeAction } from './list/TMobileSwipeAction.vue';

// Forms
export { default as TMobileInput } from './form/TMobileInput.vue';
export { default as TMobileSelect } from './form/TMobileSelect.vue';
export { default as TMobileToggle } from './form/TMobileToggle.vue';
export { default as TMobileSegmented } from './form/TMobileSegmented.vue';
export { default as TMobileChips } from './form/TMobileChips.vue';
export { default as TMobileSwatchPicker } from './form/TMobileSwatchPicker.vue';
export { default as TMobileDateTimeRow } from './form/TMobileDateTimeRow.vue';
export { default as TMobileModelPicker } from './form/TMobileModelPicker.vue';
export type { ModelChoiceOption as MobileModelOption } from '@tnzi/core/services/ai';
export { default as TMobileButton } from './form/TMobileButton.vue';
export { default as TMobileSearchbar } from './form/TMobileSearchbar.vue';

// Overlays
export { default as TMobileSheet } from './overlay/TMobileSheet.vue';
export { default as TMobileSheetHandle } from './overlay/TMobileSheetHandle.vue';
export { default as TMobileSheetBar } from './overlay/TMobileSheetBar.vue';
export { useMobileSheet, MOBILE_SHEET_KEY, type MobileSheetContext } from './overlay/sheet-context';
export { default as TMobileInfoTip } from './overlay/TMobileInfoTip.vue';
export { default as TMobileActions } from './overlay/TMobileActions.vue';
export { default as TMobileActionsButton } from './overlay/TMobileActionsButton.vue';
export { default as TMobilePreloader } from './overlay/TMobilePreloader.vue';

// States
export { default as TMobileEmptyState } from './state/TMobileEmptyState.vue';
export { default as TMobilePageState } from './state/TMobilePageState.vue';
export { default as TMobileProgress } from './state/TMobileProgress.vue';

// Conversation
export { default as TMobileMessagebar } from './chat/TMobileMessagebar.vue';
export { default as TMobileMessages } from './chat/TMobileMessages.vue';
export { default as TMobileSendButton } from './chat/TMobileSendButton.vue';

export type { MobileAction, MobileSelectOption, MobileSegmentedOption, MobileChipOption, MobileButtonVariant, MobileButtonSize, MobileBadgeTone, MobileSwatchOption, MobileDateTimeType, MobileProgressTone } from './types';
