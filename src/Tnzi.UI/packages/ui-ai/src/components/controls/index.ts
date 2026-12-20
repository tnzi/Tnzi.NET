/**
 * Controls - the form controls and small status pieces every page of an app
 * is built from: buttons, fields, dropdowns, switches, tags, notices.
 *
 * A *structural* domain, like `layout/` and `overlay/`: nothing here carries
 * AI semantics. These are also what `@tnzi/ui-ai/controls` serves (with the
 * segmented control, the menus and the tooltip from the other two structural
 * domains), and nothing in this folder may import naive-ui, `@tnzi/ui` or
 * `@tnzi/core` (gate: `__tests__/conventions/controls-entry.test.ts`), so that
 * entry stays usable without them.
 *
 * The native-element classes (`.t-input`, `.t-select`, `.t-check`, `.t-mono`)
 * are the global `controls.css`, part of the package stylesheet.
 */

/* The size and theme of a subtree (docs/design/ui-ai-design-system.md). */
export { default as TConfigProvider } from './TConfigProvider.vue';
export { default as TButton } from './TButton.vue';
export { default as TIconButton } from './TIconButton.vue';
export { default as TPickerTrigger } from './TPickerTrigger.vue';
export { default as TField } from './TField.vue';
/* The native text field, text area and checkbox in the package's look, wired to a TField by themselves. */
export { default as TInput } from './TInput.vue';
export { default as TTextarea } from './TTextarea.vue';
export { default as TCheckbox } from './TCheckbox.vue';
export { FIELD_CONTEXT_KEY, provideFieldContext, useFieldContext } from './field-context';
export type { FieldContext } from './field-context';
export { default as TSelect } from './TSelect.vue';
export { default as TMultiSelect } from './TMultiSelect.vue';
/* Picks one out of many: a search box over the options, or over pages a loader fetches. */
export { default as TSearchSelect } from './TSearchSelect.vue';
export { createSearchSelectSource, searchSelectMatches, SEARCH_SELECT_DEBOUNCE_MS } from './search-select';
export type { TSearchSelectOption, SearchSelectLoader, SearchSelectLoadContext, SearchSelectPage, SearchSelectSource, SearchSelectSourceOptions } from './search-select';
export { default as TSwitch } from './TSwitch.vue';
export { default as TTag } from './TTag.vue';
/* A thing's state in the one status vocabulary: its word, colour and dot. */
export { default as TStatusTag } from './TStatusTag.vue';
export { STATUS_KINDS, statusTone, statusUrgency, isStatusKind } from './status';
export type { StatusKind, StatusTone } from './status';
/* "5 days ago", kept current, the full date and time as its tooltip. */
export { default as TRelativeTime } from './TRelativeTime.vue';
export { default as TNotice } from './TNotice.vue';
export { default as TSpinner } from './TSpinner.vue';
export { default as TProgress } from './TProgress.vue';
/* A value as a scannable QR code, black on white in both themes. */
export { default as TQrCode } from './TQrCode.vue';
export { default as TSplitButton } from './TSplitButton.vue';
export { default as TBadge } from './TBadge.vue';
export { default as TInlineField } from './TInlineField.vue';
/* Supplementary information behind a button, reachable by a tap as by a mouse. */
export { default as TInfoTip } from './TInfoTip.vue';
/* Rows of data as a data client lays them out. */
export { default as TDataGrid } from './TDataGrid.vue';
export { nextDataGridSort, sortDataGridRows, DATA_GRID_MIN_COLUMN_WIDTH, DATA_GRID_KEY_STEP } from './data-grid';
export type { DataGridColumn, DataGridSort, DataGridSortDirection, DataGridCell } from './data-grid';
export type { TSelectOption, TMultiSelectOption } from './options';
export { FIELD_WIDTHS } from './field-width';
export type { FieldWidth, FieldWidthName } from './field-width';

/* States and feedback: a list's loading / error / empty states, an empty
   page's drawing and its templates, and short-lived notes. */
export { default as TStateView } from './TStateView.vue';
export { default as TEmptyState } from './TEmptyState.vue';
export { default as TEmptyArt } from './TEmptyArt.vue';
export { EMPTY_ART_NAMES } from './empty-art';
export type { EmptyArt } from './empty-art';
export { default as TTemplateRow } from './TTemplateRow.vue';
/* A picture as the control that changes it (an avatar, a project's image). */
export { default as TImagePicker } from './TImagePicker.vue';
export { default as TToastHost } from './TToastHost.vue';
export { useToast, createToaster, TOAST_DURATION_MS, TOAST_ERROR_DURATION_MS, TOAST_ACTION_DURATION_MS, TOAST_MAX_ACTIONS, TOAST_MAX_VISIBLE_WIDE, TOAST_MAX_VISIBLE_NARROW } from './toast';
export type { Toast, Toaster, ToastAction, ToastHandle, ToastItem, ToastOptions, ToastTone, ToastUpdate } from './toast';

/* Small pieces of a content page: filter chips, label/value lists, numbers,
   links, key caps, a path, a file (docs/coding-standards/ui-ai-content-page.md). */
export { default as TChip } from './TChip.vue';
export { default as TChipGroup } from './TChipGroup.vue';
export { default as TDescriptions } from './TDescriptions.vue';
export type { DescriptionItem } from './TDescriptions.vue';
export { default as TStat } from './TStat.vue';
export type { StatTone, StatTrend } from './TStat.vue';
export { default as TLink } from './TLink.vue';
export { default as TKbd } from './TKbd.vue';
export { formatShortcut } from './kbd';
export type { FormattedShortcut } from './kbd';
export { default as TBreadcrumb } from './TBreadcrumb.vue';
export type { BreadcrumbItem } from './TBreadcrumb.vue';
export { default as TFileChip } from './TFileChip.vue';
export { formatFileSize } from './file-size';
export { default as TDateBadge } from './TDateBadge.vue';
/* Page numbers under a list read page by page. */
export { default as TPager } from './TPager.vue';
export { pagerEntries, pageCountOf, pageRange, clampPage } from './pager';
export type { PagerEntry } from './pager';
export { default as TAvatar } from './TAvatar.vue';
export { default as TCount } from './TCount.vue';
export { default as TDivider } from './TDivider.vue';
export { avatarColor, avatarInitials, avatarDiameter, AVATAR_COLORS, AVATAR_DIAMETERS } from './avatar';
export type { AvatarSize } from './avatar';
export type { DateBadgeTone } from './TDateBadge.vue';
export { dateBadgeParts, toCalendarDate } from './date-badge';
export type { DateBadgeParts } from './date-badge';

/* Form pieces found missing while building a content page: words typed into
   tags, a number with - and +, a colour from a palette, and a picture that
   may need the signed-in session to load. */
export { default as TTagInput } from './TTagInput.vue';
export { addTags, checkTag, splitTagText, hasTagSeparator, tagLabelOf, TAG_INPUT_SEPARATORS } from './tag-input';
export type { TagRefusal, TagRejection, TagRules, TagValidator, TagAddResult, TagLabels } from './tag-input';
export { default as TInputNumber } from './TInputNumber.vue';
export { normalizeNumber, stepNumber, parseNumberText, decimalsOf } from './input-number';
export type { NumberRange } from './input-number';
export { default as TSlider } from './TSlider.vue';
export { sliderRange, snapSliderValue, sliderPercent } from './slider';
export type { SliderRange } from './slider';
export { default as TSwatchPicker } from './TSwatchPicker.vue';
export type { SwatchOption } from './TSwatchPicker.vue';
export { PALETTE_COLORS, paletteColor, paletteSwatches, normalizeHex, readsDarkOn } from './palette';
export type { PaletteColor, PaletteSwatch } from './palette';
/* One icon out of a list the page gives (a nav group's icon). */
export { default as TIconPicker } from './TIconPicker.vue';
export { iconOptionsOf, iconLabelOf } from './icon-options';
export type { IconPickerOption } from './icon-options';
export { default as TImage } from './TImage.vue';
