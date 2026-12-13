/**
 * What a `TMobileSheet` tells the things inside it: a way to close it. A
 * `TMobileSheetBar` placed in the sheet's `#header` (or anywhere in it)
 * closes the sheet through this after its cancel or close button.
 */
import { inject, type InjectionKey } from 'vue';

export interface MobileSheetContext {
  /** Close the sheet (as a swipe down would). */
  close(): void;
}

export const MOBILE_SHEET_KEY: InjectionKey<MobileSheetContext> = Symbol('tnzi-mobile-sheet');

/** The sheet this component is in, or `null`. */
export function useMobileSheet(): MobileSheetContext | null {
  return inject(MOBILE_SHEET_KEY, null);
}
