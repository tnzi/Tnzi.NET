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
    }
  })
}

/** `{name}`-style placeholders filled in (the controls carry no formatter of their own). */
export function fillText(text: string, values: Record<string, string | number>): string {
  return text.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? String(values[key]) : match))
}
