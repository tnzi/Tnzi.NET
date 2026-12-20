/**
 * The few words the controls say themselves (a busy state's screen reader
 * text, a retry button, a close button), in the app's language.
 *
 * Taken from the catalogue an app provides (`createAiI18n`) when there is one,
 * otherwise English. Read through the injection key alone, so the controls
 * entry does not carry a catalogue (`i18n/key.ts`).
 */
import { computed, inject, type ComputedRef } from 'vue'
import { AI_I18N_KEY } from '../../i18n/key'

export interface ControlsText {
  loading: string
  retry: string
  close: string
  cancel: string
  confirm: string
  /** A column's resize handle; `{name}` is the column. */
  resizeColumn: string
  /** The button of `TInfoTip`. */
  moreInfo: string
  /** Something going on, with no words of its own (`TSegmented`'s `running`). */
  running: string
  /** `TSearchSelect`: its search box, an empty result, its clear button, a failed load. */
  search: string
  noMatches: string
  clear: string
  loadFailed: string
  /** `{name}` is what the button removes. */
  removeItem: string
  breadcrumb: string
  showPath: string
  /** `{percent}` is how far along. */
  uploading: string
  downloading: string
  transferFailed: string
  /** `TTagInput`'s refusals: `{value}` the tag, `{max}` the limit. */
  tagDuplicate: string
  tagTooLong: string
  tagTooMany: string
  /** `TCarousel`: its role and its slides' for screen readers, `{index}` / `{total}`, its buttons. */
  carousel: string
  slide: string
  slideOf: string
  previousSlide: string
  nextSlide: string
  goToSlide: string
  /** `TInputNumber`'s buttons. */
  increase: string
  decrease: string
  /** `TStatusTag`'s words for each status (`status.ts`). */
  statusPending: string
  statusRunning: string
  statusSuccess: string
  statusAttention: string
  statusFailed: string
  statusEnded: string
  pagination: string
  previousPage: string
  nextPage: string
  pageNumber: string
  pageRange: string
  resizePane: string
  customColor: string
  hexColor: string
  colorRed: string
  colorOrange: string
  colorYellow: string
  colorGreen: string
  colorTeal: string
  colorBlue: string
  colorIndigo: string
  colorPurple: string
  colorPink: string
  colorBrown: string
  colorGrey: string
  moreOptions: string
  scrollBack: string
  scrollForward: string
  unread: string
  /** A submenu's back row (`TMenuSubmenu`); `{label}` is the submenu. */
  backTo: string
}

const ENGLISH: ControlsText = {
  loading: 'Loading...',
  retry: 'Retry',
  close: 'Close',
  cancel: 'Cancel',
  confirm: 'Confirm',
  resizeColumn: 'Resize column {name}',
  moreInfo: 'More information',
  running: 'Working',
  search: 'Search',
  noMatches: 'No matches',
  clear: 'Clear',
  loadFailed: 'Could not load',
  removeItem: 'Remove {name}',
  breadcrumb: 'Breadcrumb',
  showPath: 'Show the whole path',
  uploading: 'Uploading {percent}%',
  downloading: 'Downloading {percent}%',
  transferFailed: 'Failed',
  tagDuplicate: '"{value}" is already in the list',
  tagTooLong: 'Up to {max} characters each',
  tagTooMany: 'Up to {max} items',
  carousel: 'Carousel',
  slide: 'Slide',
  slideOf: '{index} of {total}',
  previousSlide: 'Previous slide',
  nextSlide: 'Next slide',
  goToSlide: 'Slide {index}',
  increase: 'Increase',
  decrease: 'Decrease',
  statusPending: 'Waiting',
  statusRunning: 'In progress',
  statusSuccess: 'Done',
  statusAttention: 'Needs you',
  statusFailed: 'Failed',
  statusEnded: 'Ended',
  pagination: 'Pagination',
  previousPage: 'Previous page',
  nextPage: 'Next page',
  pageNumber: 'Page {page}',
  pageRange: '{from}–{to} of {total}',
  resizePane: 'Resize',
  customColor: 'Custom color',
  hexColor: 'Hex color',
  colorRed: 'Red',
  colorOrange: 'Orange',
  colorYellow: 'Yellow',
  colorGreen: 'Green',
  colorTeal: 'Teal',
  colorBlue: 'Blue',
  colorIndigo: 'Indigo',
  colorPurple: 'Purple',
  colorPink: 'Pink',
  colorBrown: 'Brown',
  colorGrey: 'Gray',
  moreOptions: 'More',
  scrollBack: 'Scroll back',
  scrollForward: 'Scroll forward',
  unread: 'Unread',
  backTo: 'Back to {label}',
}

export function useControlsText(): ComputedRef<ControlsText> {
  const messages = inject(AI_I18N_KEY, null)
  return computed(() => {
    const common = messages?.value.common
    if (!common) return ENGLISH
    return {
      loading: common.loading,
      retry: common.retry,
      close: common.close,
      cancel: common.cancel,
      confirm: common.confirm,
      resizeColumn: common.resizeColumn ?? ENGLISH.resizeColumn,
      moreInfo: common.moreInfo ?? ENGLISH.moreInfo,
      running: common.running ?? ENGLISH.running,
      search: common.search ?? ENGLISH.search,
      noMatches: common.noMatches ?? ENGLISH.noMatches,
      clear: common.clear ?? ENGLISH.clear,
      loadFailed: common.loadFailed ?? ENGLISH.loadFailed,
      removeItem: common.removeItem ?? ENGLISH.removeItem,
      breadcrumb: common.breadcrumb ?? ENGLISH.breadcrumb,
      showPath: common.showPath ?? ENGLISH.showPath,
      uploading: common.uploading ?? ENGLISH.uploading,
      downloading: common.downloading ?? ENGLISH.downloading,
      transferFailed: common.transferFailed ?? ENGLISH.transferFailed,
      tagDuplicate: common.tagDuplicate ?? ENGLISH.tagDuplicate,
      tagTooLong: common.tagTooLong ?? ENGLISH.tagTooLong,
      tagTooMany: common.tagTooMany ?? ENGLISH.tagTooMany,
      carousel: common.carousel ?? ENGLISH.carousel,
      slide: common.slide ?? ENGLISH.slide,
      slideOf: common.slideOf ?? ENGLISH.slideOf,
      previousSlide: common.previousSlide ?? ENGLISH.previousSlide,
      nextSlide: common.nextSlide ?? ENGLISH.nextSlide,
      goToSlide: common.goToSlide ?? ENGLISH.goToSlide,
      increase: common.increase ?? ENGLISH.increase,
      decrease: common.decrease ?? ENGLISH.decrease,
      statusPending: common.statusPending ?? ENGLISH.statusPending,
      statusRunning: common.statusRunning ?? ENGLISH.statusRunning,
      statusSuccess: common.statusSuccess ?? ENGLISH.statusSuccess,
      statusAttention: common.statusAttention ?? ENGLISH.statusAttention,
      statusFailed: common.statusFailed ?? ENGLISH.statusFailed,
      statusEnded: common.statusEnded ?? ENGLISH.statusEnded,
      pagination: common.pagination ?? ENGLISH.pagination,
      previousPage: common.previousPage ?? ENGLISH.previousPage,
      nextPage: common.nextPage ?? ENGLISH.nextPage,
      pageNumber: common.pageNumber ?? ENGLISH.pageNumber,
      pageRange: common.pageRange ?? ENGLISH.pageRange,
      resizePane: common.resizePane ?? ENGLISH.resizePane,
      customColor: common.customColor ?? ENGLISH.customColor,
      hexColor: common.hexColor ?? ENGLISH.hexColor,
      colorRed: common.colorRed ?? ENGLISH.colorRed,
      colorOrange: common.colorOrange ?? ENGLISH.colorOrange,
      colorYellow: common.colorYellow ?? ENGLISH.colorYellow,
      colorGreen: common.colorGreen ?? ENGLISH.colorGreen,
      colorTeal: common.colorTeal ?? ENGLISH.colorTeal,
      colorBlue: common.colorBlue ?? ENGLISH.colorBlue,
      colorIndigo: common.colorIndigo ?? ENGLISH.colorIndigo,
      colorPurple: common.colorPurple ?? ENGLISH.colorPurple,
      colorPink: common.colorPink ?? ENGLISH.colorPink,
      colorBrown: common.colorBrown ?? ENGLISH.colorBrown,
      colorGrey: common.colorGrey ?? ENGLISH.colorGrey,
      moreOptions: common.moreOptions ?? ENGLISH.moreOptions,
      scrollBack: common.scrollBack ?? ENGLISH.scrollBack,
      scrollForward: common.scrollForward ?? ENGLISH.scrollForward,
      unread: common.unread ?? ENGLISH.unread,
      backTo: common.backTo ?? ENGLISH.backTo,
    }
  })
}

/** `{name}`-style placeholders filled in (the controls carry no formatter of their own). */
export function fillText(text: string, values: Record<string, string | number>): string {
  return text.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? String(values[key]) : match))
}
