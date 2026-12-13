/**
 * The rules of `TTagInput`, kept apart from the component so they are tested
 * on their own: how typed or pasted text splits into tags, and which of them
 * a list takes.
 */

/** Why a tag was not added. */
export type TagRefusal = 'duplicate' | 'tooLong' | 'tooMany' | 'invalid'

export interface TagRejection {
  readonly value: string
  readonly reason: TagRefusal
  /** The validator's words, for `invalid`. */
  readonly message?: string
}

/** A tag's own check: words that say what is wrong refuse it; `null` / `undefined` / `true` take it. */
export type TagValidator = (value: string) => string | null | undefined | true

export interface TagRules {
  /** How many tags the list holds at most. */
  readonly max?: number
  /** How many characters one tag has at most. */
  readonly maxLength?: number
  readonly validate?: TagValidator
  /** `Rust` and `rust` are two tags. Default false: they are one. */
  readonly caseSensitive?: boolean
}

export interface TagAddResult {
  /** The list after the additions (a new array; the one given is left as it was). */
  readonly tags: string[]
  /** What was turned away, in the order given. */
  readonly rejected: TagRejection[]
}

/** The separators a tag input splits on by default, besides Enter and a new line. */
export const TAG_INPUT_SEPARATORS: readonly string[] = [',']

/**
 * Text split into tags: at every separator and line break, each piece trimmed
 * of spaces, empty pieces dropped ("a, b,,\nc" -> a, b, c).
 */
export function splitTagText(text: string, separators: readonly string[] = TAG_INPUT_SEPARATORS): string[] {
  const all = [...separators, '\n', '\r']
  let pieces = [text]
  for (const separator of all) {
    if (!separator) continue
    pieces = pieces.flatMap((piece) => piece.split(separator))
  }
  return pieces.map((piece) => piece.trim()).filter((piece) => piece.length > 0)
}

/** Whether text holds a separator or a line break, so that a paste of it is several tags. */
export function hasTagSeparator(text: string, separators: readonly string[] = TAG_INPUT_SEPARATORS): boolean {
  return /[\r\n]/.test(text) || separators.some((separator) => separator !== '' && text.includes(separator))
}

/** A tag's check against the list's per-tag rules (length, the validator); null when it passes. */
export function checkTag(value: string, rules: TagRules): TagRejection | null {
  if (rules.maxLength !== undefined && [...value].length > rules.maxLength) return { value, reason: 'tooLong' }
  const verdict = rules.validate?.(value)
  if (typeof verdict === 'string' && verdict !== '') return { value, reason: 'invalid', message: verdict }
  return null
}

/**
 * The list with the candidates added, in order: each must pass `checkTag`, not
 * be in the list already (or earlier among the candidates) and fit under `max`.
 */
export function addTags(current: readonly string[], candidates: readonly string[], rules: TagRules = {}): TagAddResult {
  const key = (value: string) => (rules.caseSensitive ? value : value.toLocaleLowerCase())
  const seen = new Set(current.map(key))
  const tags = [...current]
  const rejected: TagRejection[] = []
  for (const raw of candidates) {
    const value = raw.trim()
    if (!value) continue
    const failed = checkTag(value, rules)
    if (failed) rejected.push(failed)
    else if (seen.has(key(value))) rejected.push({ value, reason: 'duplicate' })
    else if (rules.max !== undefined && tags.length >= rules.max) rejected.push({ value, reason: 'tooMany' })
    else {
      seen.add(key(value))
      tags.push(value)
    }
  }
  return { tags, rejected }
}

/**
 * How a tag reads on screen when it is not its value (an account id shown as the account's name, a
 * code shown in the page's language): a function of the value, or a map from value to label. The
 * value stays what the model holds and emits.
 */
export type TagLabels = ((value: string) => string | null | undefined) | Readonly<Record<string, string>>

/** The words a tag shows: its label when `labels` gives a non-empty one, else the value itself. */
export function tagLabelOf(value: string, labels: TagLabels | null | undefined): string {
  if (!labels) return value
  const label = typeof labels === 'function' ? labels(value) : Object.prototype.hasOwnProperty.call(labels, value) ? labels[value] : undefined
  return typeof label === 'string' && label.trim() ? label : value
}
