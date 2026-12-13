/**
 * Shared composer types for TThreadComposer / TLandingPage.
 *
 * `ComposerAction` lets consumers declaratively add toolbar buttons to the
 * composer without forking the component - the primary answer to
 * "the input bar should allow placing more buttons".
 */

export interface ComposerAction {
  /** Stable id, emitted on click. */
  readonly id: string
  /** Iconify icon name, e.g. 'lucide:paperclip'. */
  readonly icon: string
  /** Tooltip / aria-label. */
  readonly tooltip?: string
  /** Which side of the toolbar to render on. Defaults to 'left'. */
  readonly side?: 'left' | 'right'
  /** Controlled active/highlight state (e.g. an open popover or toggled mode). */
  readonly active?: boolean
  /** Disable the button. */
  readonly disabled?: boolean
  /** Sort order within its side (ascending). */
  readonly order?: number
}

/** The third argument of the composer's `queue` event. */
export interface ComposerQueueOptions {
  /**
   * Queued with Ctrl+Enter (Cmd+Enter on a Mac): this one message goes the other way than the
   * parent's default (into the running turn, or after it).
   */
  readonly alternate?: boolean
}

/** Icon of the composer's primary button while it sends, unless a `sendIcon` is given. */
export const DEFAULT_SEND_ICON = 'lucide:arrow-up'

/** Default wide accept list for the built-in attachment button. */
export const DEFAULT_COMPOSER_ACCEPT =
  'image/*,.pdf,.txt,.md,.csv,.json,.doc,.docx,.xls,.xlsx,.ppt,.pptx,' +
  '.js,.ts,.py,.java,.go,.rs,.c,.cpp,.cs,.html,.css,.xml,.yaml,.yml,.sql,.sh,.log'

/**
 * Dictation with the recording engine (`transcribe` given) stops after this
 * many seconds without speech, and transcribes what was said; `'off'` never
 * does. Not while the shortcut is held (letting go ends a hold).
 */
export type DictationSilenceStop = 'off' | 30 | 60 | 120

/** Default seconds of silence before a recording stops by itself. */
export const DEFAULT_DICTATION_SILENCE_STOP: DictationSilenceStop = 60
