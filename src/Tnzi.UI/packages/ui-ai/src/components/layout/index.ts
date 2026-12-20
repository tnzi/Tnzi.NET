/**
 * Layout components - structural chrome that frames a screen.
 *
 * A *structural* domain, not a business one: these components carry no AI
 * semantics, they only divide space. They sit here rather than in a feature
 * folder so that a consumer assembling a custom shell can find them without
 * knowing which feature happened to introduce them first.
 */

export { default as TWorkspaceTopbar } from './TWorkspaceTopbar.vue';
/* Content pages (docs/coding-standards/ui-ai-content-page.md): the page shell,
   and the lists it holds: cards in a grid, rows, a table, a virtual list, the
   line that loads more, the batch-action bar. */
export { default as TContentPage } from './TContentPage.vue';
/* A page of many sections: a list of them beside the open one, folded into its toolbar when narrow. */
export { default as TSectionPage } from './TSectionPage.vue';
export { default as TSectionSwitcher } from './TSectionSwitcher.vue';
/* The strip between two panes that resizes one of them. */
export { default as TResizeHandle } from './TResizeHandle.vue';
export { sizeFromDrag, sizeFromKey, clampSize, RESIZE_KEY_STEP, RESIZE_KEY_STEP_LARGE } from './resize-handle';
export type { ResizeDirection, ResizeRange } from './resize-handle';
export { default as TCard } from './TCard.vue';
export { default as TCardGrid } from './TCardGrid.vue';
export { default as TList } from './TList.vue';
export { default as TListItem } from './TListItem.vue';
export type { ListSize } from './list-context';
export { default as TTable } from './TTable.vue';
export type { TableColumn, TableSort } from './TTable.vue';
export { default as TVirtualList } from './TVirtualList.vue';
export { default as TListFooter } from './TListFooter.vue';
export { default as TSelectionBar } from './TSelectionBar.vue';
export { default as TSettingRow } from './TSettingRow.vue';
export { default as TSettingGroup } from './TSettingGroup.vue';
export { default as TAppearanceAdmin } from './TAppearanceAdmin.vue';

/* Region frames, folded in from the former `src/shell/` on 2026-08-02. That
   directory's stated rule ("frames a region of an app shell") could not be told
   apart from this one's ("frames a screen") - which is why the settings surface
   ended up split, TSettingRow/TSettingGroup here and TSettingsDialog there. */
export { default as TCollapsibleSidebar } from './TCollapsibleSidebar.vue';
export { default as TSidebarNav } from './TSidebarNav.vue';
/* A titled list of the sidebar (heading, fold, Search / Filter / View all): TThreadList's
   heading, and the one a page's own list in the sidebar uses to look the same. */
export { default as TSidebarSection } from './TSidebarSection.vue';
export type { SidebarSectionAction } from './TSidebarSection.vue';
export { default as TTabStrip } from './TTabStrip.vue';
export type { TabStripTab } from './TTabStrip.vue';
export { default as TGuestPage } from './TGuestPage.vue';
export { default as TCollapsible } from './TCollapsible.vue';
export type { NavItem, NavGroup, NavGroupAction, NavItemAction, NavBadgeTone } from './TSidebarNav.vue';
export { default as TNavGroupDialog } from './TNavGroupDialog.vue';
export type { NavGroupDraft } from './TNavGroupDialog.vue';
export { default as TChatRail } from './TChatRail.vue';
/* The rail's own controls: an icon button with its tooltip, and a button
   that opens a panel beside the rail (hover / focus / click). */
export { default as TRailButton } from './TRailButton.vue';
export { default as TRailFlyout } from './TRailFlyout.vue';
export { default as TAsidePanel } from './TAsidePanel.vue';

/* The standard toolbar of a content page (`TContentPage`'s `#toolbar`): tabs
   on the left; search, icon actions and the primary action on the right. Its
   control classes (`.t-page-toolbar-icon`, `.t-page-toolbar-button`) are the
   global `page-toolbar.css`. */
export { default as TPageToolbar } from './TPageToolbar.vue';
export { default as TToolbarSearch } from './TToolbarSearch.vue';
export { default as TSegmented } from './TSegmented.vue';
/* Slides seen one at a time, moved by the reader (no autoplay). */
export { default as TCarousel } from './TCarousel.vue';
export { clampSlide, swipeTarget, followFinger, carouselKeyTarget, CAROUSEL_SWIPE_SHARE, CAROUSEL_FLICK_SPEED } from './carousel';
export type { ElementAttrs, PageToolbarAction, PageToolbarPrimary, SegmentedOption } from './page-toolbar';
export { hasActionBadge, actionBadgeText } from './page-toolbar';
/* The folded menu's id scheme (`<actionId>::<itemId>`), for a page's own selectors. */
export { FOLDED_ID_SEPARATOR, foldedItemId } from './page-toolbar';
