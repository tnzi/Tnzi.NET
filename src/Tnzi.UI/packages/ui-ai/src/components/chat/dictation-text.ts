/**
 * Where dictated words go in the composer's text: at the caret (replacing a
 * selection, as typing would) where dictation started, with a space on either
 * side only where the language needs one.
 *
 * Kept as pure functions next to `TThreadComposer` so the placement has its own tests.
 */

/** The composer's text and selection when a dictation started. */
export interface DictationAnchor {
  readonly text: string
  readonly start: number
  readonly end: number
}

/** Scripts written without spaces between words, as code-point ranges: CJK punctuation, kana, ideographs, full-width forms. */
const NO_SPACE_RANGES: ReadonlyArray<readonly [number, number]> = [
  [0x3000, 0x303f],
  [0x3040, 0x30ff],
  [0x3400, 0x4dbf],
  [0x4e00, 0x9fff],
  [0xf900, 0xfaff],
  [0xff00, 0xffef],
]

function writtenWithoutSpaces(char: string): boolean {
  const code = char.codePointAt(0) ?? 0
  return NO_SPACE_RANGES.some(([from, to]) => code >= from && code <= to)
}

/** Join two pieces of text with a space only when both sides need one. */
export function joinDictated(before: string, after: string): string {
  if (!before || !after) return before + after
  const last = before[before.length - 1]!
  const first = after[0]!
  if (/\s/.test(last) || /\s/.test(first)) return before + after
  if (writtenWithoutSpaces(last) || writtenWithoutSpaces(first)) return before + after
  return `${before} ${after}`
}

export interface DictationPlacement {
  readonly text: string
  /** The caret just after the dictated words. */
  readonly caret: number
}

/**
 * The composer's text with `transcript` placed at the anchor.
 *
 * `current` is the text now. Unchanged since the anchor, the words replace the
 * anchored selection. Edited meanwhile (typing during a recording), the words
 * go at the same place if the text before it is still there, otherwise at the
 * end: the user's own edits are never overwritten.
 */
export function placeDictation(current: string, anchor: DictationAnchor, transcript: string): DictationPlacement {
  const words = transcript.trim()
  let before: string
  let after: string
  if (current === anchor.text) {
    before = current.slice(0, anchor.start)
    after = current.slice(anchor.end)
  } else {
    const prefix = anchor.text.slice(0, anchor.start)
    const at = current.startsWith(prefix) ? prefix.length : current.length
    before = current.slice(0, at)
    after = current.slice(at)
  }
  if (!words) return { text: current, caret: before.length }
  const head = joinDictated(before, words)
  return { text: joinDictated(head, after), caret: head.length }
}
