/**
 * Where a piece of content sits: a main content page, or the content area of a
 * dialog (a settings dialog's right side). `TContentPage` and `TSettingsDialog`
 * provide it; what renders inside reads it to be more compact in a dialog (a
 * setting row keeps its label and its control on one line).
 *
 * Imports only `vue`.
 */
import { computed, inject, provide, toValue, type ComputedRef, type InjectionKey, type MaybeRefOrGetter } from 'vue';

export type ContentPageVariant = 'main' | 'dialog';

/** The page widths: `narrow` 640, `default` 1040, `wide` 1240, `full` no limit. */
export const CONTENT_PAGE_WIDTHS = ['narrow', 'default', 'wide', 'full'] as const;
export type ContentPageWidth = (typeof CONTENT_PAGE_WIDTHS)[number];

export const CONTENT_PAGE_KEY: InjectionKey<ComputedRef<ContentPageVariant>> = Symbol('tnzi-ai-content-page');

export function provideContentPageVariant(variant: MaybeRefOrGetter<ContentPageVariant>): void {
  provide(CONTENT_PAGE_KEY, computed(() => toValue(variant)));
}

/** The variant of the content this component sits in (`main` outside any). */
export function useContentPageVariant(): ComputedRef<ContentPageVariant> {
  return inject(CONTENT_PAGE_KEY, computed(() => 'main' as const));
}

/** The CSS max-width of a width tier, or of a length given instead. */
export function contentPageMaxWidth(width: ContentPageWidth | number | string): string {
  if (typeof width === 'number') return `${width}px`;
  if (width === 'full') return 'none';
  if ((CONTENT_PAGE_WIDTHS as readonly string[]).includes(width)) return `var(--tnzi-ai-page-width-${width})`;
  return width;
}

/**
 * The shell a main content page sits in (`TChatApp` provides it). A page whose head sticks
 * claims its root element while it is mounted and on screen; the shell may then let its own top
 * bar scroll away above that page, and moves where the page's head sticks with it through the
 * `--t-content-page-stick-offset` property it writes on the element (a length added to the head's
 * sticky `top`). A page the shell does not take over never gets the property.
 */
export interface ContentPageShell {
  /** Claim `el` (a main content page's root); returns the release. */
  claim: (el: HTMLElement) => () => void;
}

export const CONTENT_PAGE_SHELL_KEY: InjectionKey<ContentPageShell> = Symbol('tnzi-ai-content-page-shell');

export function provideContentPageShell(shell: ContentPageShell): void {
  provide(CONTENT_PAGE_SHELL_KEY, shell);
}

/** The shell this content page sits in, or null outside one. */
export function useContentPageShell(): ContentPageShell | null {
  return inject(CONTENT_PAGE_SHELL_KEY, null);
}
