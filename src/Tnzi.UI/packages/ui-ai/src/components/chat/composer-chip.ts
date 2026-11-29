import type { InjectionKey } from 'vue'

/**
 * Provided by `TThreadComposer` to the chips in its attachment strip: focuses the
 * text box (caret at the end). `TComposerChip` calls it after `remove`, so the
 * focus of a removed chip's button lands in the box rather than on the page.
 */
export const COMPOSER_FOCUS_KEY: InjectionKey<() => void> = Symbol('tnzi-ai-composer-focus')
