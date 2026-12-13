import { MatchTier, matchRanges, matchTerm, splitTerms, type TextRange } from './text-match'
import type { CommandAction, CommandSource } from './useCommandPalette'

/**
 * One setting a settings search can find: a row (`TSettingRow anchor`) or a
 * group (`TSettingGroup anchor`) in a section of `TSettingsDialog`.
 */
export interface SettingsIndexEntry {
  /** The anchor of the row it leads to, unique in its section (`TSettingRow`'s `anchor`). */
  anchor: string
  /** The id of the section it is in. */
  section: string
  title: string
  /** The title in another language ("Usage quota" beside "用量额度"): found as the title is, not shown. */
  altTitles?: readonly string[]
  description?: string
  /** Other words people look for it by ("quota", "额度", "limit"). */
  synonyms?: readonly string[]
  /** What it sits under inside the section (a group's title), shown after the section's name in a result. */
  path?: readonly string[]
  /** Anchors of the folding groups around it (`TCollapsible anchor`), opened before it is looked for: a closed group may not have rendered it yet. */
  groups?: readonly string[]
  icon?: string
}

/** Where a word was found, best first. */
export type SettingsSearchField = 'title' | 'synonym' | 'section' | 'description'
/** How it was found: the whole field, the start of it or a word of it, inside it, or with one typo. */
export type SettingsSearchKind = 'exact' | 'prefix' | 'substring' | 'typo'

export interface SettingsSearchResult {
  readonly entry: SettingsIndexEntry
  /** The field and kind of its worst word: the query is as good a match as its weakest word. */
  readonly field: SettingsSearchField
  readonly kind: SettingsSearchKind
  /** Lower ranks first. */
  readonly score: number
  /** The words found in the title, for highlighting. */
  readonly titleRanges: readonly TextRange[]
}

export interface SettingsSearchOptions {
  /** The dialog's sections, so a section's name finds its settings. */
  sections?: readonly { readonly id: string; readonly label: string }[]
  /** Most results. Default `SETTINGS_SEARCH_LIMIT`. */
  limit?: number
}

export const SETTINGS_SEARCH_LIMIT = 50

const FIELDS: readonly SettingsSearchField[] = ['title', 'synonym', 'section', 'description']
const KINDS: readonly SettingsSearchKind[] = ['exact', 'prefix', 'substring', 'typo']
/* Latin words shorter than this must be a whole word ("ai" does not find "mail"). */
const WHOLE_WORD_BELOW = 3

function kindOf(tier: MatchTier): SettingsSearchKind {
  if (tier === MatchTier.Exact) return 'exact'
  if (tier === MatchTier.Substring) return 'substring'
  if (tier === MatchTier.Typo) return 'typo'
  return 'prefix'
}

/** Best (field, kind) a word reaches in an entry, as a rank (lower is better), or -1. */
function wordRank(fields: readonly (readonly string[])[], word: string): number {
  for (let f = 0; f < fields.length; f += 1) {
    let best = -1
    for (const text of fields[f]!) {
      const match = matchTerm(text, word, { wholeWordBelow: WHOLE_WORD_BELOW })
      if (!match) continue
      const k = KINDS.indexOf(kindOf(match.tier))
      if (best < 0 || k < best) best = k
    }
    if (best >= 0) return f * KINDS.length + best
  }
  return -1
}

/**
 * Finds settings for a query. Every word must be found; each is ranked by the
 * field it is found in (title, then a synonym, then the section's name, then
 * the description) and, within it, by how (the whole field, its start or a
 * word of it, inside it, one typo). Chinese is found inside words; a Latin
 * word under three letters only as a whole word. An entry ranks as its
 * weakest word; equal ones keep the index's order.
 */
export function searchSettings(
  index: readonly SettingsIndexEntry[],
  query: string,
  options: SettingsSearchOptions = {},
): SettingsSearchResult[] {
  const words = splitTerms(query)
  if (!words.length) return []
  const sectionLabels = new Map((options.sections ?? []).map((s) => [s.id, s.label]))
  const found: { result: SettingsSearchResult; position: number }[] = []
  index.forEach((entry, position) => {
    const sectionLabel = sectionLabels.get(entry.section)
    const fields = [
      [entry.title, ...(entry.altTitles ?? [])],
      [...(entry.synonyms ?? [])],
      sectionLabel ? [sectionLabel] : [],
      entry.description ? [entry.description] : [],
    ]
    let worst = 0
    for (const word of words) {
      const rank = wordRank(fields, word)
      if (rank < 0) return
      worst = Math.max(worst, rank)
    }
    found.push({
      position,
      result: {
        entry,
        field: FIELDS[Math.floor(worst / KINDS.length)]!,
        kind: KINDS[worst % KINDS.length]!,
        score: worst,
        titleRanges: matchRanges(entry.title, words, { wholeWordBelow: WHOLE_WORD_BELOW }),
      },
    })
  })
  return found
    .sort((a, b) => a.result.score - b.result.score || a.position - b.position)
    .slice(0, options.limit ?? SETTINGS_SEARCH_LIMIT)
    .map((f) => f.result)
}

/** Where a setting leads: its section, its anchor, the folding groups around it. */
export interface SettingsRevealTarget {
  readonly section: string
  readonly anchor?: string
  readonly groups?: readonly string[]
}

export interface SettingsCommandSourceOptions {
  /** Called with the chosen setting: open the settings dialog there (`TChatApp.openSettings(entry)` or `TSettingsDialog.reveal(entry)`). */
  onSelect: (entry: SettingsIndexEntry) => void | Promise<void>
  /** The dialog's sections: their names find their settings and head each result's description. */
  sections?: readonly { readonly id: string; readonly label: string }[]
  /** The palette section the results go under. */
  category?: string
  /** The source's id. Default `settings`. */
  id?: string
  /** Icon of a result without its own. Default `lucide:settings`. */
  icon?: string
  /** Most results. Default 8. */
  limit?: number
  /** Shortest query. Default 1. */
  minQueryLength?: number
}

/**
 * A settings index as a command palette source: each setting found is a row
 * ("Usage quota", described "Usage › Limits"), and choosing it calls
 * `onSelect`. Ranked by `searchSettings`; answers at once (no debounce).
 */
export function createSettingsCommandSource(
  index: readonly SettingsIndexEntry[] | (() => readonly SettingsIndexEntry[]),
  options: SettingsCommandSourceOptions,
): CommandSource {
  const sectionLabels = new Map((options.sections ?? []).map((s) => [s.id, s.label]))
  return {
    id: options.id ?? 'settings',
    category: options.category,
    minQueryLength: options.minQueryLength ?? 1,
    debounce: 0,
    search: async (query) => {
      const entries = typeof index === 'function' ? index() : index
      return searchSettings(entries, query, { sections: options.sections, limit: options.limit ?? 8 }).map(
        ({ entry }): CommandAction => ({
          id: `${options.id ?? 'settings'}:${entry.section}:${entry.anchor}`,
          label: entry.title,
          description: [sectionLabels.get(entry.section), ...(entry.path ?? [])].filter(Boolean).join(' › ') || undefined,
          icon: entry.icon ?? options.icon ?? 'lucide:settings',
          keywords: [...(entry.altTitles ?? []), ...(entry.synonyms ?? [])],
          run: () => options.onSelect(entry),
        }),
      )
    },
  }
}
