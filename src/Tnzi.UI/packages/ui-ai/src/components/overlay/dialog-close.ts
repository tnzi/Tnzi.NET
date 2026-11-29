import type { InjectionKey } from 'vue'

/** The `close()` of the dialog a component is in (`TDialog` provides it). Resolves false when a `beforeClose` kept it open. */
export const DIALOG_CLOSE_KEY: InjectionKey<() => Promise<boolean>> = Symbol('tnzi-ai-dialog-close')
