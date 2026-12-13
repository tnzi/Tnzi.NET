/**
 * @tnzi/mobile/components/register
 *
 * Global registration of the built-in components (plugin option
 * `registerComponents`, on by default). Kept apart from the plugin so an app
 * that switches it off and imports only what it uses can tree-shake the rest.
 */
import type { App, Component } from 'vue';
import TMobileApp from './shell/TMobileApp.vue';
import TMobileView from './shell/TMobileView.vue';
import TMobilePanel from './shell/TMobilePanel.vue';
import TMobilePage from './shell/TMobilePage.vue';
import TMobileNavbar from './shell/TMobileNavbar.vue';
import TMobileNavbarButton from './shell/TMobileNavbarButton.vue';
import TMobileList from './list/TMobileList.vue';
import TMobileListItem from './list/TMobileListItem.vue';
import TMobileSwipeAction from './list/TMobileSwipeAction.vue';
import TMobileInput from './form/TMobileInput.vue';
import TMobileSelect from './form/TMobileSelect.vue';
import TMobileToggle from './form/TMobileToggle.vue';
import TMobileSegmented from './form/TMobileSegmented.vue';
import TMobileChips from './form/TMobileChips.vue';
import TMobileSwatchPicker from './form/TMobileSwatchPicker.vue';
import TMobileDateTimeRow from './form/TMobileDateTimeRow.vue';
import TMobileModelPicker from './form/TMobileModelPicker.vue';
import TMobileButton from './form/TMobileButton.vue';
import TMobileSearchbar from './form/TMobileSearchbar.vue';
import TMobileSheet from './overlay/TMobileSheet.vue';
import TMobileSheetHandle from './overlay/TMobileSheetHandle.vue';
import TMobileSheetBar from './overlay/TMobileSheetBar.vue';
import TMobileInfoTip from './overlay/TMobileInfoTip.vue';
import TMobileEmptyState from './state/TMobileEmptyState.vue';
import TMobilePageState from './state/TMobilePageState.vue';
import TMobileProgress from './state/TMobileProgress.vue';
import TMobileActions from './overlay/TMobileActions.vue';
import TMobileActionsButton from './overlay/TMobileActionsButton.vue';
import TMobilePreloader from './overlay/TMobilePreloader.vue';
import TMobileMessagebar from './chat/TMobileMessagebar.vue';
import TMobileMessages from './chat/TMobileMessages.vue';
import TMobileSendButton from './chat/TMobileSendButton.vue';

export const MOBILE_COMPONENTS: Readonly<Record<string, Component>> = {
  TMobileApp,
  TMobileView,
  TMobilePanel,
  TMobilePage,
  TMobileNavbar,
  TMobileNavbarButton,
  TMobileList,
  TMobileListItem,
  TMobileSwipeAction,
  TMobileInput,
  TMobileSelect,
  TMobileToggle,
  TMobileSegmented,
  TMobileChips,
  TMobileSwatchPicker,
  TMobileDateTimeRow,
  TMobileModelPicker,
  TMobileButton,
  TMobileSearchbar,
  TMobileSheet,
  TMobileSheetHandle,
  TMobileSheetBar,
  TMobileInfoTip,
  TMobileEmptyState,
  TMobilePageState,
  TMobileProgress,
  TMobileActions,
  TMobileActionsButton,
  TMobilePreloader,
  TMobileMessagebar,
  TMobileMessages,
  TMobileSendButton,
};

export function registerAllComponents(app: App): void {
  for (const [name, component] of Object.entries(MOBILE_COMPONENTS)) {
    app.component(name, component);
  }
}
