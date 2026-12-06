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
export { default as TMobileModelPicker } from './form/TMobileModelPicker.vue';
export type { ModelChoiceOption as MobileModelOption } from '@tnzi/core/services/ai';
export { default as TMobileButton } from './form/TMobileButton.vue';
export { default as TMobileSearchbar } from './form/TMobileSearchbar.vue';

// Overlays
export { default as TMobileSheet } from './overlay/TMobileSheet.vue';
export { default as TMobileSheetHandle } from './overlay/TMobileSheetHandle.vue';
export { default as TMobileActions } from './overlay/TMobileActions.vue';
export { default as TMobileActionsButton } from './overlay/TMobileActionsButton.vue';
export { default as TMobilePreloader } from './overlay/TMobilePreloader.vue';

// Conversation
export { default as TMobileMessagebar } from './chat/TMobileMessagebar.vue';
export { default as TMobileMessages } from './chat/TMobileMessages.vue';
export { default as TMobileSendButton } from './chat/TMobileSendButton.vue';

export type { MobileAction, MobileSelectOption, MobileSegmentedOption, MobileChipOption } from './types';
