/**
 * How well a search term is found in a piece of text, in tiers, and where:
 * the one scoring rule behind the command palette's ranking and the settings
 * search, reusable by any list a person types into.
 *
 * Tiers, best first:
 * - `Exact`: the whole field is the term ("git" in "Git");
 * - `Word`: a whole word of it is ("git" in "Open Git log");
 * - `Prefix`: the field starts with it ("git" in "GitHub");
 * - `Boundary`: a word starts with it ("hub" in "GitHub" counts too, at a
 *   camelCase hump; "log" in "open-log");
 * - `Substring`: anywhere else;
 * - `Typo`: one letter wrong, missing, extra or two swapped, against a word or
 *   the start of one: only for a Latin term of `TYPO_MIN_LENGTH` letters or more.
 *
 * Case is ignored. Chinese, Japanese and Korean are matched character by
 * character (a run of them is one word for the tiers; no pinyin).
 *
 * Imports nothing.
 */

export const MatchTier = {
  Exact: 0,
  Word: 1,
  Prefix: 2,
  Boundary: 3,
  Substring: 4,
  Typo: 5,
} as const
export type MatchTier = (typeof MatchTier)[keyof typeof MatchTier]

/** How many tiers there are (`MatchTier.Typo + 1`): handy for turning a tier into a score. */
export const MATCH_TIER_COUNT = 6

/** Shortest Latin term a typo is forgiven in. */
export const TYPO_MIN_LENGTH = 5

export interface TextMatch {
  readonly tier: MatchTier
  /** Where in the text it was found, `[start, end)`. */
  readonly start: number
  readonly end: number
}

export interface MatchTermOptions {
  /** Forgive one typo in a Latin term of `TYPO_MIN_LENGTH` letters or more. Default true. */
  readonly typos?: boolean
  /**
   * A Latin term shorter than this only matches the whole field or a whole word
   * of it (`Exact` / `Word`), so "ai" does not find "mail". Default 0 (off).
   */
  readonly wholeWordBelow?: number
}

/** A highlighted range, `[start, end)`. */
export interface TextRange {
  readonly start: number
  readonly end: number
}

/** A piece of a text cut at its highlights, for drawing. */
export interface TextSegment {
  readonly text: string
  readonly hit: boolean
}

const CJK = /[⺀-⿟぀-ヿ㄀-ㄯ㆐-ㇿ㐀-䶿一-鿿가-힯豈-﫿ｦ-ﾟ]/
const ALNUM = /[\p{L}\p{N}]/u
const LATIN_TERM = /^[a-z]+$/

const isCjk = (ch: string | undefined): boolean => !!ch && CJK.test(ch)
const isAlnum = (ch: string | undefined): boolean => !!ch && ALNUM.test(ch)
const isLower = (ch: string | undefined): boolean => !!ch && ch !== ch.toUpperCase() && ch === ch.toLowerCase()
const isUpper = (ch: string | undefined): boolean => !!ch && ch !== ch.toLowerCase() && ch === ch.toUpperCase()

/** Whether a word starts at `i` of `text` (its original case, for camelCase humps). */
function startsWord(text: string, i: number): boolean {
  if (i <= 0) return true
  const prev = text[i - 1]
  const here = text[i]
  if (!isAlnum(prev)) return true
  if (isLower(prev) && isUpper(here)) return true
  return isCjk(prev) !== isCjk(here)
}

/**
 * Whether a word ends just before `j`. A camelCase hump starts a word but does
 * not end one here: "Git" is not a whole word of "GitHub", only its start.
 */
function endsWord(text: string, j: number): boolean {
  if (j >= text.length) return true
  const here = text[j]
  if (!isAlnum(here)) return true
  return isCjk(text[j - 1]) !== isCjk(here)
}

/** The words of a text: runs of letters and digits, split at camelCase humps and where CJK meets Latin. */
export function wordSpans(text: string): TextRange[] {
  const spans: TextRange[] = []
  let start = -1
  for (let i = 0; i <= text.length; i += 1) {
    const inWord = i < text.length && isAlnum(text[i])
    if (start >= 0 && (!inWord || startsWord(text, i))) {
      spans.push({ start, end: i })
      start = -1
    }
    if (inWord && start < 0) start = i
  }
  return spans
}

/**
 * Whether `a` and `b` are at most one edit apart: one letter changed, added,
 * dropped, or two neighbours swapped.
 */
export function withinOneEdit(a: string, b: string): boolean {
  if (a === b) return true
  const la = a.length
  const lb = b.length
  if (Math.abs(la - lb) > 1) return false
  if (la === lb) {
    let first = -1
    for (let i = 0; i < la; i += 1) {
      if (a[i] === b[i]) continue
      if (first < 0) {
        first = i
        continue
      }
      /* A second difference: fine only as the swap of the first one's pair. */
      if (i !== first + 1 || a[first] !== b[i] || a[i] !== b[first]) return false
      return a.slice(i + 1) === b.slice(i + 1)
    }
    return true
  }
  const [short, long] = la < lb ? [a, b] : [b, a]
  let i = 0
  while (i < short.length && short[i] === long[i]) i += 1
  return short.slice(i) === long.slice(i + 1)
}

/** How a term is found in a text, or null. See the module comment for the tiers. */
export function matchTerm(text: string, term: string, options: MatchTermOptions = {}): TextMatch | null {
  const q = term.trim().toLowerCase()
  if (!q || !text) return null
  /* Lowercasing that changes a string's length (rare letters) would shift
     every range; match such a text as it is written. */
  const lowered = text.toLowerCase()
  const t = lowered.length === text.length ? lowered : text

  const trimmedStart = t.length - t.trimStart().length
  if (t.trim() === q) return { tier: MatchTier.Exact, start: trimmedStart, end: trimmedStart + q.length }

  const latin = LATIN_TERM.test(q)
  const wholeWordOnly = latin && q.length < (options.wholeWordBelow ?? 0)

  let best: TextMatch | null = null
  for (let at = t.indexOf(q); at >= 0; at = t.indexOf(q, at + 1)) {
    const end = at + q.length
    const wordStart = startsWord(text, at)
    let tier: MatchTier
    if (wordStart && endsWord(text, end)) tier = MatchTier.Word
    else if (at === trimmedStart) tier = MatchTier.Prefix
    else if (wordStart) tier = MatchTier.Boundary
    else tier = MatchTier.Substring
    if (wholeWordOnly && tier !== MatchTier.Word) continue
    if (!best || tier < best.tier) best = { tier, start: at, end }
    if (tier === MatchTier.Word) break
  }
  if (best || wholeWordOnly) return best

  if ((options.typos ?? true) && latin && q.length >= TYPO_MIN_LENGTH) {
    for (const span of wordSpans(text)) {
      const word = t.slice(span.start, span.end)
      /* The whole word, or its start as far as the term reaches (one letter more or less). */
      for (const length of [word.length, q.length - 1, q.length, q.length + 1]) {
        if (length < q.length - 1 || length > word.length) continue
        if (withinOneEdit(q, word.slice(0, length))) return { tier: MatchTier.Typo, start: span.start, end: span.start + length }
      }
    }
  }
  return null
}

/** The query split into terms on white space, lowercased. */
export function splitTerms(query: string): string[] {
  return query.toLowerCase().split(/\s+/).filter(Boolean)
}

/** The ranges each term is found at in a text (merged where they touch), for highlighting. */
export function matchRanges(text: string, terms: readonly string[], options: MatchTermOptions = {}): TextRange[] {
  const found: TextRange[] = []
  for (const term of terms) {
    const match = matchTerm(text, term, options)
    if (match) found.push({ start: match.start, end: match.end })
  }
  found.sort((a, b) => a.start - b.start)
  const merged: TextRange[] = []
  for (const range of found) {
    const last = merged[merged.length - 1]
    if (last && range.start <= last.end) merged[merged.length - 1] = { start: last.start, end: Math.max(last.end, range.end) }
    else merged.push(range)
  }
  return merged
}

/** A text cut at its highlighted ranges, in order, for drawing the hits in a `<mark>`. */
export function highlightSegments(text: string, ranges: readonly TextRange[]): TextSegment[] {
  const segments: TextSegment[] = []
  let at = 0
  for (const { start, end } of ranges) {
    const s = Math.max(at, Math.min(start, text.length))
    const e = Math.max(s, Math.min(end, text.length))
    if (s > at) segments.push({ text: text.slice(at, s), hit: false })
    if (e > s) segments.push({ text: text.slice(s, e), hit: true })
    at = e
  }
  if (at < text.length || segments.length === 0) segments.push({ text: text.slice(at), hit: false })
  return segments
}

/** Time since a thing was last used, in buckets: 4 within the hour, 3 the day, 2 the week, 1 the month, 0 older or never. */
export function recencyBucket(lastUsedAt: number | string | Date | null | undefined, now: number = Date.now()): number {
  if (lastUsedAt == null) return 0
  const time = lastUsedAt instanceof Date ? lastUsedAt.getTime() : typeof lastUsedAt === 'number' ? lastUsedAt : Date.parse(lastUsedAt)
  if (!Number.isFinite(time)) return 0
  const age = Math.max(0, now - time)
  const hour = 3_600_000
  if (age < hour) return 4
  if (age < 24 * hour) return 3
  if (age < 7 * 24 * hour) return 2
  if (age < 30 * 24 * hour) return 1
  return 0
}
