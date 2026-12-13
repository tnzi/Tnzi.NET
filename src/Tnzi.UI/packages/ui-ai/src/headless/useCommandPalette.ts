import { ref, shallowRef, computed, watch, onScopeDispose, getCurrentScope, type Ref, type ComputedRef } from 'vue'
import {
  MATCH_TIER_COUNT,
  MatchTier,
  matchRanges,
  matchTerm,
  recencyBucket,
  splitTerms,
  type TextRange,
} from './text-match'

export interface CommandAction {
  id: string
  label: string
  description?: string
  icon?: string
  /** The section it is listed under (its heading); actions without one come first, unheaded. */
  category?: string
  /**
   * More words it is found by, besides its label: synonyms, an English name
   * for a translated label, the pinyin of a Chinese one ("xinjian", "xj").
   */
  keywords?: readonly string[]
  /** Its shortcut, drawn as key caps at the row's end (`['Mod', 'N']`, see `TKbd`). */
  shortcut?: readonly string[]
  /**
   * When the person last used it (ms since the epoch, an ISO string or a
   * Date): among equally good matches, the more recently used comes first
   * (by bucket: the hour, the day, the week, the month).
   */
  lastUsedAt?: number | string | Date | null
  /** Drawn faded (in the tertiary text colour): a file the repository ignores. Matching and ranking ignore it. */
  muted?: boolean
  /**
   * The ids of the page's `scopes` it belongs to (a project): chosen as a
   * chip, such a scope keeps it listed. A `scopeMatcher` replaces this test.
   */
  scopeIds?: readonly string[]
  run: () => void | Promise<void>
}

/**
 * Something the person can narrow the palette to (a project, a workspace),
 * offered by the page beside the palette's own groups (its categories).
 */
export interface CommandScope {
  id: string
  label: string
  icon?: string
}

/**
 * A scope as offered and chosen: one of the palette's groups (`kind: 'group'`,
 * `id` is the category) or one of the page's `scopes` (`kind: 'scope'`).
 */
export interface CommandScopeChoice {
  /** Unique among the choices: `group:<category>` or `scope:<id>`. */
  readonly key: string
  readonly kind: 'group' | 'scope'
  readonly id: string
  readonly label: string
  readonly icon?: string
}

/** Whether an action belongs to one of the page's scopes. */
export type CommandScopeMatcher = (action: CommandAction, scope: CommandScope) => boolean

/** The built-in scope test: the action lists the scope's id in `scopeIds`. */
export const defaultScopeMatcher: CommandScopeMatcher = (action, scope) => action.scopeIds?.includes(scope.id) ?? false

/** The chips chosen, as a source is told them. */
export interface CommandSearchContext {
  /** The page's scopes chosen (any of them may match). */
  readonly scopes: readonly CommandScope[]
  /** The groups (categories) chosen (any of them may match). */
  readonly groups: readonly string[]
}

/**
 * Actions found elsewhere as the person types (conversations on the server,
 * files): `search` is called with the query, a short while after the last
 * keystroke, and its answer listed under `category`. A newer query aborts the
 * older call (`signal`); a late answer is dropped. Its results are not matched
 * again here: the source decides what matches.
 */
export interface CommandSource {
  id: string
  /** The section its results go under, unless a result names its own. */
  category?: string
  /**
   * `context` names the chips chosen: the source narrows by the page's
   * scopes itself (its results are not tested against them here), while a
   * chosen group still drops results under any other category.
   */
  search: (query: string, signal: AbortSignal, context: CommandSearchContext) => Promise<readonly CommandAction[]>
  /**
   * Shortest query it is asked for (default 1); below it the source shows nothing. 0 asks it on an
   * empty search too: its rows join that listing as they come, after the page's own.
   */
  minQueryLength?: number
  /** Wait after the last keystroke, in ms (default 200). */
  debounce?: number
}

/**
 * Scores an action for a query: 0 hides it, a higher number lists it earlier
 * in its section. `words` is the query split on spaces, lowercased.
 */
export type CommandMatcher = (action: CommandAction, query: string, words: readonly string[]) => number

/**
 * The section an empty search leads with ("Needs you"): the page's most
 * pressing actions, in its order, numbered 1 to `limit` for Alt+1... (Ctrl+1...
 * in a desktop client). While the palette is open its rows keep their place and
 * numbers; an item that arrives joins its end while it is under `limit`.
 */
export interface CommandPinnedGroup {
  /** Its heading. */
  label: string
  actions: readonly CommandAction[]
  /** Most rows shown, and numbered. Default and most 6. */
  limit?: number
}

/**
 * The last row of a non-empty search, made from what was typed ("New chat:
 * fix the login page"). `run` gets the query; `id` defaults to
 * `COMMAND_CREATE_ID`. It runs only when the person picks it (arrows, click):
 * Enter alone never runs it while no other row matches.
 */
export interface CommandCreateAction extends Omit<CommandAction, 'id' | 'run' | 'category' | 'shortcut' | 'lastUsedAt' | 'keywords' | 'muted'> {
  id?: string
  run: (query: string) => void | Promise<void>
}

/** Given the trimmed query, the create row to show for it, or nothing. */
export type CommandCreateFromQuery = (query: string) => CommandCreateAction | null | undefined

/** The id of the create row unless the page names its own. */
export const COMMAND_CREATE_ID = '__tnzi_create_from_query__'

/** At most this many pinned rows are numbered (Alt+1 ... Alt+6). */
export const COMMAND_PINNED_MAX = 6

export interface UseCommandPaletteOptions {
  actions: Ref<readonly CommandAction[]>
  /** Most actions listed (sources' results are not counted). Default 50. */
  maxResults?: number
  /** What an empty search lists instead of every action (the few most useful). */
  emptyActions?: Ref<readonly CommandAction[] | undefined>
  sources?: Ref<readonly CommandSource[] | undefined>
  /** Section order by category; categories not listed follow in the order they first appear. */
  categoryOrder?: Ref<readonly string[] | undefined>
  /** Replaces the built-in matching (`defaultCommandMatcher`). */
  matcher?: CommandMatcher
  /**
   * Remembers the actions run (their ids, in this browser, under this key) and
   * lists the latest first when the search is empty, under `recentLabel`.
   */
  recentStorageKey?: string | null
  recentLabel?: Ref<string>
  /** How many recent actions are listed. Default 5. */
  recentLimit?: number
  /** The section an empty search leads with, before the recent ones. */
  pinned?: Ref<CommandPinnedGroup | null | undefined>
  /** Offers a last row made from a non-empty query. */
  createFromQuery?: Ref<CommandCreateFromQuery | null | undefined>
  /**
   * What the palette lists from (a project, a workspace). The order is
   * recomputed when it changes, as when the query does.
   */
  scope?: Ref<unknown>
  /**
   * What the person may narrow the listing to with Tab on an empty query,
   * beside the palette's groups. Chosen scopes are chips that last until the
   * palette closes; none is chosen on open.
   */
  scopes?: Ref<readonly CommandScope[] | undefined>
  /** Replaces the built-in scope test (`defaultScopeMatcher`, by `scopeIds`). */
  scopeMatcher?: CommandScopeMatcher
  /** Offer the palette's groups (its categories) as scopes too. Default true. */
  groupScopes?: Ref<boolean | undefined>
}

export interface CommandSectionItem {
  readonly action: CommandAction
  /** Its place in `results`. */
  readonly index: number
  /** 1 to 6 on the pinned rows of an empty search: the number Alt (or Ctrl) opens it with. */
  readonly number?: number
}

export interface CommandSection {
  /** Unique among the sections listed. */
  readonly key: string
  /** The category, or '' for an unheaded section. */
  readonly category: string
  /** `pinned`, `recent` (both on an empty search) or `create` (the row made from the query). */
  readonly kind?: 'pinned' | 'recent' | 'create'
  readonly items: readonly CommandSectionItem[]
}

export interface UseCommandPaletteReturn {
  open: Ref<boolean>
  query: Ref<string>
  /** Every action listed, in the order shown (section by section). */
  results: ComputedRef<readonly CommandAction[]>
  /** The same, in sections; `index` is the place in `results`. */
  sections: ComputedRef<readonly CommandSection[]>
  /** A source is still being asked. */
  loading: ComputedRef<boolean>
  /** Sources whose last search failed (their categories, or ids). */
  failedSources: ComputedRef<readonly string[]>
  /** The highlighted row; -1 when none is (only the create row is listed and nobody picked it). */
  highlightedIndex: Ref<number>
  /** The create row's place in `results`, or -1. */
  createIndex: ComputedRef<number>
  /** How many rows are numbered (pinned rows of an empty search). */
  pinnedCount: ComputedRef<number>
  show: () => void
  hide: () => void
  toggle: () => void
  moveUp: () => void
  moveDown: () => void
  /**
   * Highlights a row. `explicit` (default true: arrows, a click) is a pick;
   * a pointer passing over (`explicit: false`) is not, so Enter after it does
   * not run the create row.
   */
  moveTo: (index: number, options?: { explicit?: boolean }) => void
  /** Runs the highlighted row and closes. */
  activate: () => Promise<void>
  /** Runs the pinned row numbered `n` (1-based) and closes; false when there is none. */
  activatePinned: (n: number) => Promise<boolean>
  /** Takes the listing again from the current data (the order is otherwise kept while open). */
  refresh: () => void
  /**
   * The chips chosen, in the order chosen. Groups among them combine with OR,
   * the page's scopes among them with OR, and the two kinds with AND.
   */
  activeScopes: ComputedRef<readonly CommandScopeChoice[]>
  /** Every scope that can still be chosen: the groups first (in section order), then the page's scopes. */
  scopeChoices: ComputedRef<readonly CommandScopeChoice[]>
  /** The scope list is showing in place of the results (opened by `openScopePicker`). */
  scopePickerOpen: Ref<boolean>
  /** What is typed while the scope list shows: it filters the list, and leaves `query` alone. */
  scopeQuery: Ref<string>
  /** The scope list as filtered by `scopeQuery`. */
  scopeResults: ComputedRef<readonly CommandScopeChoice[]>
  /** The highlighted row of the scope list. */
  scopeHighlightedIndex: Ref<number>
  /** Shows the scope list; false (and nothing changes) while the query is not empty or nothing can be chosen. */
  openScopePicker: () => boolean
  /** Goes back from the scope list to the results, choosing nothing. */
  closeScopePicker: () => void
  /** Chooses the scope list's row `index` (default the highlighted one) and goes back to the results. */
  pickScope: (index?: number) => boolean
  /** Removes a chip by its `key`. */
  removeScope: (key: string) => void
  /** Removes the last chip; false when there is none. */
  removeLastScope: () => boolean
}

/** How an action matches a query, or null; see `matchCommand`. */
export interface CommandMatch {
  /** The worst tier among the query's words (`MatchTier`). */
  readonly tier: MatchTier
  /** Every word was found, at that tier, in the label rather than only in the description, keywords or category. */
  readonly onLabel: boolean
}

/**
 * How an action matches a query. Each word is found in the label or, as
 * evidence, in the description, a keyword or the category, at a tier
 * (`text-match.ts`); the action's tier is its worst word's. An evidence hit
 * counts at most as `Prefix`: a word that only the description says whole
 * ranks below a label that starts with it ("git" puts "GitHub" before
 * "Clone a git repository"). The whole query equal to the label is `Exact`.
 */
export function matchCommand(action: CommandAction, query: string, words: readonly string[] = splitTerms(query)): CommandMatch | null {
  if (!words.length) return null
  const label = action.label
  if (label.trim().toLowerCase() === query.trim().toLowerCase()) return { tier: MatchTier.Exact, onLabel: true }
  const evidence = [action.description, ...(action.keywords ?? []), action.category].filter((v): v is string => !!v)
  let worst: MatchTier = MatchTier.Exact
  let onLabel = true
  for (const word of words) {
    const inLabel = matchTerm(label, word)?.tier
    let inEvidence: MatchTier | undefined
    for (const field of evidence) {
      const tier = matchTerm(field, word)?.tier
      if (tier !== undefined && (inEvidence === undefined || tier < inEvidence)) inEvidence = tier
    }
    if (inEvidence !== undefined) inEvidence = Math.max(inEvidence, MatchTier.Prefix) as MatchTier
    if (inLabel === undefined && inEvidence === undefined) return null
    const labelWins = inLabel !== undefined && (inEvidence === undefined || inLabel <= inEvidence)
    const tier = labelWins ? inLabel! : inEvidence!
    if (!labelWins) onLabel = false
    if (tier > worst) worst = tier
  }
  return { tier: worst, onLabel }
}

/**
 * The score `defaultCommandMatcher` gives: tier first, then label over
 * evidence, then how recently it was used (`lastUsedAt`); 0 when it does not
 * match. Ties keep the actions' own order.
 */
export function scoreCommand(action: CommandAction, query: string, words: readonly string[] = splitTerms(query), now: number = Date.now()): number {
  const match = matchCommand(action, query, words)
  if (!match) return 0
  return (MATCH_TIER_COUNT - match.tier) * 1000 + (match.onLabel ? 100 : 0) + recencyBucket(action.lastUsedAt, now) * 10
}

/**
 * The built-in matching: every word of the query must be found, in the label
 * or in the description, a keyword or the category. Ranked by `scoreCommand`.
 */
export const defaultCommandMatcher: CommandMatcher = (action, query, words) => scoreCommand(action, query, words)

/** Where the query's words are in an action's label and description, for highlighting. */
export function commandHighlights(action: CommandAction, query: string): { label: TextRange[]; description: TextRange[] } {
  const words = splitTerms(query)
  if (!words.length) return { label: [], description: [] }
  return {
    label: matchRanges(action.label, words),
    description: action.description ? matchRanges(action.description, words) : [],
  }
}

function readRecent(key: string | null | undefined): string[] {
  if (!key || typeof localStorage === 'undefined') return []
  try {
    const value = JSON.parse(localStorage.getItem(key) ?? '[]') as unknown
    return Array.isArray(value) ? value.filter((id): id is string => typeof id === 'string') : []
  } catch {
    return []
  }
}

/** A listing by ids, kept while the palette is open. */
interface FrozenSection {
  readonly key: string
  readonly category: string
  readonly kind?: CommandSection['kind']
  readonly ids: readonly string[]
}

/**
 * @experimental
 * Manages a command palette: the actions it is given, matched locally (every
 * word of the query, ranked by `scoreCommand`; or a `matcher` of the page's),
 * actions found by async `sources` as the person types, sections by category
 * in a set order, what an empty search shows (the `pinned` group, recently
 * run actions, `emptyActions`), a row made from the query (`createFromQuery`),
 * and the keys that move through it. `activate()` runs the highlighted action
 * and closes it.
 *
 * While open, the listing holds still: which rows show and in what order is
 * taken when it opens, when the query or `scope` changes and when a source
 * answers; new data in between refreshes the rows already listed (their
 * label, icon, description) and drops none of them. Rows that newly appear
 * join the end of their section (a new section after the others, the create
 * row staying last): under a query, actions that newly match (a page answering
 * the query through `actions`); on an empty search, actions that arrive after
 * it opened (a list the page loads, a pinned item that came in). The
 * highlighted row stays highlighted wherever it ends up. `refresh` retakes the
 * listing from the data as it is now.
 *
 * Scopes: on an empty query `openScopePicker()` lists what the listing can be
 * narrowed to, the palette's groups (categories) and the page's `scopes`;
 * each one picked becomes a chip (`activeScopes`) that filters every row:
 * groups OR groups, page scopes OR page scopes, and the two kinds AND. Source
 * results are tested against chosen groups only; sources get the chosen page
 * scopes through `search`'s `context` and narrow by them themselves. Chips
 * belong to one opening: none on `show()`, all dropped on close.
 */
export function useCommandPalette(options: UseCommandPaletteOptions): UseCommandPaletteReturn {
  const maxResults = options.maxResults ?? 50
  const recentLimit = options.recentLimit ?? 5
  const matcher = options.matcher ?? defaultCommandMatcher
  const open = ref(false)
  const query = ref('')
  const highlightedIndex = ref(0)
  /* Whether the highlighted row was picked (arrows, click) rather than landed on. */
  const explicit = ref(false)
  const recentIds = ref<string[]>(readRecent(options.recentStorageKey))
  const scopeMatcher = options.scopeMatcher ?? defaultScopeMatcher

  /* ── Scopes (chips) ────────────────────────────────────────────────── */

  const chosen = shallowRef<readonly CommandScopeChoice[]>([])
  const scopePickerOpen = ref(false)
  const scopeQuery = ref('')
  const scopeHighlightedIndex = ref(0)

  const chosenGroups = computed(() => chosen.value.filter((c) => c.kind === 'group').map((c) => c.id))
  /* The page's scopes chosen, as the page describes them now. */
  const chosenScopes = computed<readonly CommandScope[]>(() => {
    const offered = options.scopes?.value ?? []
    return chosen.value
      .filter((c) => c.kind === 'scope')
      .map((c) => offered.find((s) => s.id === c.id) ?? { id: c.id, label: c.label, icon: c.icon })
  })
  const searchContext = computed<CommandSearchContext>(() => ({ scopes: chosenScopes.value, groups: chosenGroups.value }))

  /* OR within a kind, AND across kinds. */
  function inGroups(category: string): boolean {
    const groups = chosenGroups.value
    return !groups.length || groups.includes(category)
  }
  function inScopes(action: CommandAction): boolean {
    const scopes = chosenScopes.value
    return !scopes.length || scopes.some((scope) => scopeMatcher(action, scope))
  }
  const inChosen = (action: CommandAction): boolean => inGroups(action.category ?? '') && inScopes(action)

  /* ── Async sources ─────────────────────────────────────────────────── */

  const sourceResults = ref<Record<string, readonly CommandAction[]>>({})
  const pending = ref<Record<string, boolean>>({})
  const failed = ref<Record<string, boolean>>({})
  const controllers = new Map<string, AbortController>()
  const timers = new Map<string, ReturnType<typeof setTimeout>>()

  function stopSource(id: string): void {
    controllers.get(id)?.abort()
    controllers.delete(id)
    const timer = timers.get(id)
    if (timer) clearTimeout(timer)
    timers.delete(id)
  }

  function askSources(text: string): void {
    const sources = options.sources?.value ?? []
    const trimmed = text.trim()
    const nextResults: Record<string, readonly CommandAction[]> = {}
    const nextPending: Record<string, boolean> = {}
    for (const source of sources) {
      stopSource(source.id)
      if (!open.value || trimmed.length < (source.minQueryLength ?? 1)) continue
      nextResults[source.id] = sourceResults.value[source.id] ?? []
      nextPending[source.id] = true
      const controller = new AbortController()
      controllers.set(source.id, controller)
      timers.set(
        source.id,
        setTimeout(() => {
          timers.delete(source.id)
          source
            .search(trimmed, controller.signal, searchContext.value)
            .then((found) => {
              if (controller.signal.aborted) return
              sourceResults.value = { ...sourceResults.value, [source.id]: found }
              failed.value = { ...failed.value, [source.id]: false }
            })
            .catch((error: unknown) => {
              if (controller.signal.aborted) return
              sourceResults.value = { ...sourceResults.value, [source.id]: [] }
              failed.value = { ...failed.value, [source.id]: true }
              console.warn(`[TCommandPalette] source "${source.id}" failed`, error)
            })
            .finally(() => {
              if (controller.signal.aborted) return
              controllers.delete(source.id)
              pending.value = { ...pending.value, [source.id]: false }
            })
        }, source.debounce ?? 200),
      )
    }
    sourceResults.value = nextResults
    pending.value = nextPending
    failed.value = {}
  }

  watch([query, open, () => options.sources?.value, chosen], () => askSources(query.value))
  if (getCurrentScope()) {
    onScopeDispose(() => {
      for (const id of [...controllers.keys(), ...timers.keys()]) stopSource(id)
    })
  }

  /* ── What is listed, from the data as it is now ────────────────────── */

  function order(categories: readonly string[]): string[] {
    const fixed = options.categoryOrder?.value ?? []
    const listed = fixed.filter((c) => categories.includes(c))
    return ['', ...listed, ...categories.filter((c) => c && !listed.includes(c))].filter(
      (c, i, all) => all.indexOf(c) === i,
    )
  }

  function bySection(entries: readonly { action: CommandAction; category: string }[]): FrozenSection[] {
    const byCategory = new Map<string, string[]>()
    for (const { action, category } of entries) {
      const list = byCategory.get(category) ?? []
      list.push(action.id)
      byCategory.set(category, list)
    }
    return order([...byCategory.keys()])
      .filter((category) => byCategory.get(category)?.length)
      .map((category) => ({ key: `c:${category}`, category, ids: byCategory.get(category)! }))
  }

  const pinnedActions = computed<readonly CommandAction[]>(() => {
    const group = options.pinned?.value
    if (!group) return []
    const limit = Math.max(0, Math.min(COMMAND_PINNED_MAX, group.limit ?? COMMAND_PINNED_MAX))
    return group.actions.slice(0, limit)
  })

  /** Every action that can be listed, by id; the page's `actions` win over the pinned copies. */
  const searchPool = computed<readonly CommandAction[]>(() => {
    const all = options.actions.value
    const ids = new Set(all.map((a) => a.id))
    return [...all, ...pinnedActions.value.filter((a) => !ids.has(a.id))]
  })

  const createAction = computed<CommandAction | null>(() => {
    const text = query.value.trim()
    const make = options.createFromQuery?.value
    if (!text || !make) return null
    const made = make(text)
    if (!made) return null
    const { id, run, ...rest } = made
    return { ...rest, id: id ?? COMMAND_CREATE_ID, run: () => run(text) }
  })

  /** Every object listed now or before, by id, the newest copy winning. */
  const lastSeen = new Map<string, CommandAction>()
  /* Bumped when `lastSeen` is cleared, so the lookup is rebuilt rather than kept from before. */
  const seenGeneration = ref(0)
  const lookup = computed<ReadonlyMap<string, CommandAction>>(() => {
    void seenGeneration.value
    const all = [
      ...(options.emptyActions?.value ?? []),
      ...searchPool.value,
      ...Object.values(sourceResults.value).flat(),
      ...(createAction.value ? [createAction.value] : []),
    ]
    for (const action of all) lastSeen.set(action.id, action)
    return new Map(lastSeen)
  })

  function emptyListing(): FrozenSection[] {
    const all = searchPool.value
    const pool = (options.emptyActions?.value ?? options.actions.value).filter(inChosen)
    const known = new Map([...all, ...pool].filter(inChosen).map((a) => [a.id, a]))
    const out: FrozenSection[] = []
    const shown = new Set<string>()
    const pinned = pinnedActions.value.filter(inChosen)
    if (pinned.length) {
      out.push({ key: 'pinned', category: options.pinned!.value!.label, kind: 'pinned', ids: pinned.map((a) => a.id) })
      for (const a of pinned) shown.add(a.id)
    }
    const recent = recentIds.value
      .filter((id) => known.has(id) && !shown.has(id))
      .slice(0, recentLimit)
    if (recent.length) {
      out.push({ key: 'recent', category: options.recentLabel?.value ?? 'Recent', kind: 'recent', ids: recent })
      for (const id of recent) shown.add(id)
    }
    const room = Math.max(0, maxResults - recent.length)
    const rest = pool.filter((a) => !shown.has(a.id)).slice(0, room)
    for (const a of rest) shown.add(a.id)
    out.push(...bySection([...rest.map((action) => ({ action, category: action.category ?? '' })), ...sourceRows(shown)]))
    return out
  }

  /* What the sources found, under their sections, leaving out rows listed already and other groups than the chosen ones. */
  function sourceRows(listed: Set<string>): { action: CommandAction; category: string }[] {
    const rows: { action: CommandAction; category: string }[] = []
    for (const source of options.sources?.value ?? []) {
      for (const action of sourceResults.value[source.id] ?? []) {
        const category = action.category ?? source.category ?? ''
        if (listed.has(action.id) || !inGroups(category)) continue
        listed.add(action.id)
        rows.push({ action, category })
      }
    }
    return rows
  }

  function queryListing(text: string): FrozenSection[] {
    const words = splitTerms(text)
    const local = searchPool.value
      .filter(inChosen)
      .map((action, position) => ({ action, position, score: matcher(action, text, words) }))
      .filter((entry) => entry.score > 0)
      .sort((a, b) => b.score - a.score || a.position - b.position)
      .slice(0, maxResults)
      .map(({ action }) => ({ action, category: action.category ?? '' }))
    const remote = sourceRows(new Set(local.map((e) => e.action.id)))
    const out = bySection([...local, ...remote])
    if (createAction.value) out.push({ key: 'create', category: '', kind: 'create', ids: [createAction.value.id] })
    return out
  }

  const live = computed<FrozenSection[]>(() => {
    const text = query.value.trim()
    return text ? queryListing(text) : emptyListing()
  })

  /* ── Held still while open ─────────────────────────────────────────── */

  const frozen = shallowRef<FrozenSection[] | null>(null)
  const frozenFor = ref('')

  function take(): void {
    frozen.value = open.value ? live.value : null
    frozenFor.value = query.value.trim()
  }

  /* A held listing takes in rows that newly appear, at the end of their section
     (before the create row); what it lists stays where it is. The pinned group
     keeps to its limit, so its numbers stay 1 to 6. */
  function joinNew(held: FrozenSection[], now: FrozenSection[]): FrozenSection[] {
    const listed = new Set(held.flatMap((s) => s.ids))
    const additions = now
      .map((s) => ({ ...s, ids: s.ids.filter((id) => !listed.has(id)) }))
      .filter((s) => s.ids.length)
    if (!additions.length) return held
    const create = held.filter((s) => s.kind === 'create')
    const merged = held.filter((s) => s.kind !== 'create').map((s) => {
      const extra = additions.find((a) => a.key === s.key)
      if (!extra) return s
      const ids = [...s.ids, ...extra.ids]
      return { ...s, ids: s.kind === 'pinned' ? ids.slice(0, Math.max(s.ids.length, pinnedActions.value.length)) : ids }
    })
    const fresh = additions.filter((a) => a.kind !== 'create' && !merged.some((s) => s.key === a.key))
    return [...merged, ...fresh, ...create]
  }

  watch([open, query, () => options.scope?.value, chosen], take, { flush: 'sync' })
  /* A source answering a query retakes the listing (the answer is for what was typed); on an
     empty search its rows join like any other arrival, so nothing listed moves. */
  watch(sourceResults, () => {
    if (query.value.trim()) take()
  }, { flush: 'sync' })
  watch(
    live,
    (now) => {
      const held = frozen.value
      if (!open.value || !held) return
      frozen.value = held.some((s) => s.ids.length) ? joinNew(held, now) : now
    },
    { flush: 'sync' },
  )

  const sections = computed<readonly CommandSection[]>(() => {
    const listing = frozen.value ?? live.value
    const byId = lookup.value
    let index = 0
    const out: CommandSection[] = []
    for (const section of listing) {
      const items: CommandSectionItem[] = []
      for (const id of section.ids) {
        const action = byId.get(id)
        if (!action) continue
        const number = section.kind === 'pinned' && !frozenFor.value ? items.length + 1 : undefined
        items.push(number ? { action, index: index++, number } : { action, index: index++ })
      }
      if (items.length) out.push({ key: section.key, category: section.category, kind: section.kind, items })
    }
    return out
  })

  const results = computed<readonly CommandAction[]>(() => sections.value.flatMap((s) => s.items.map((i) => i.action)))
  const createIndex = computed(() => {
    const create = sections.value.find((s) => s.kind === 'create')
    return create?.items[0]?.index ?? -1
  })
  const pinnedCount = computed(() => sections.value.find((s) => s.kind === 'pinned')?.items.length ?? 0)
  const loading = computed(() => Object.values(pending.value).some(Boolean))
  const failedSources = computed(() =>
    (options.sources?.value ?? []).filter((s) => failed.value[s.id]).map((s) => s.category ?? s.id),
  )

  /* The groups offered: every category an action or a source lists under, in section order. */
  const groupChoices = computed<readonly CommandScopeChoice[]>(() => {
    if (options.groupScopes?.value === false) return []
    const categories = [
      ...searchPool.value.map((a) => a.category ?? ''),
      ...(options.emptyActions?.value ?? []).map((a) => a.category ?? ''),
      ...(options.sources?.value ?? []).map((s) => s.category ?? ''),
    ]
    return order(categories.filter((c, i) => c && categories.indexOf(c) === i))
      .filter((c) => c)
      .map((c) => ({ key: `group:${c}`, kind: 'group' as const, id: c, label: c }))
  })

  const scopeChoices = computed<readonly CommandScopeChoice[]>(() => {
    const taken = new Set(chosen.value.map((c) => c.key))
    const pageScopes = (options.scopes?.value ?? []).map<CommandScopeChoice>((s) => ({
      key: `scope:${s.id}`,
      kind: 'scope',
      id: s.id,
      label: s.label,
      ...(s.icon ? { icon: s.icon } : {}),
    }))
    return [...groupChoices.value, ...pageScopes].filter((c) => !taken.has(c.key))
  })

  const scopeResults = computed<readonly CommandScopeChoice[]>(() => {
    const words = splitTerms(scopeQuery.value)
    if (!words.length) return scopeChoices.value
    return scopeChoices.value.filter((c) => words.every((word) => matchTerm(c.label, word) !== null))
  })

  watch(scopeQuery, () => {
    scopeHighlightedIndex.value = 0
  }, { flush: 'sync' })
  watch(scopeResults, (list) => {
    if (scopeHighlightedIndex.value >= list.length) scopeHighlightedIndex.value = Math.max(0, list.length - 1)
  }, { flush: 'sync' })

  function resetScopes(): void {
    chosen.value = []
    scopePickerOpen.value = false
    scopeQuery.value = ''
    scopeHighlightedIndex.value = 0
  }

  function openScopePicker(): boolean {
    if (!open.value || query.value.trim() || !scopeChoices.value.length) return false
    query.value = ''
    scopeQuery.value = ''
    scopeHighlightedIndex.value = 0
    scopePickerOpen.value = true
    return true
  }

  function closeScopePicker(): void {
    scopePickerOpen.value = false
    scopeQuery.value = ''
    scopeHighlightedIndex.value = 0
  }

  /* The results start again from the top when the chips change. */
  function chipsChanged(next: readonly CommandScopeChoice[]): void {
    chosen.value = next
    highlightedIndex.value = 0
    explicit.value = false
    settleHighlight()
  }

  function pickScope(index: number = scopeHighlightedIndex.value): boolean {
    const choice = scopeResults.value[index]
    if (!choice) return false
    closeScopePicker()
    chipsChanged([...chosen.value, choice])
    return true
  }

  function removeScope(key: string): void {
    if (!chosen.value.some((c) => c.key === key)) return
    chipsChanged(chosen.value.filter((c) => c.key !== key))
  }

  function removeLastScope(): boolean {
    const last = chosen.value[chosen.value.length - 1]
    if (!last) return false
    removeScope(last.key)
    return true
  }

  /* The create row is never highlighted by landing on it: with nothing else
     listed, nothing is highlighted until the person picks it. */
  function settleHighlight(): void {
    const count = results.value.length
    if (count === 0) {
      highlightedIndex.value = 0
      return
    }
    if (highlightedIndex.value >= count) highlightedIndex.value = count - 1
    if (highlightedIndex.value < 0 && createIndex.value !== 0) highlightedIndex.value = 0
    if (highlightedIndex.value === createIndex.value && !explicit.value) {
      highlightedIndex.value = createIndex.value === 0 ? -1 : 0
    }
  }

  watch(
    query,
    () => {
      highlightedIndex.value = 0
      explicit.value = false
      settleHighlight()
    },
    { flush: 'sync' },
  )
  /* Rows joining the listing (or a retake) keep the highlighted row highlighted
     where it went, unless the query or the chips changed: those start from the top. */
  let opening = 0
  const listingKey = () => `${opening}\u0000${query.value}\u0000${chosen.value.map((c) => c.key).join('\u0000')}`
  let resultsKey = listingKey()
  watch(
    results,
    (now, before) => {
      const key = listingKey()
      const highlighted = key === resultsKey ? before?.[highlightedIndex.value]?.id : undefined
      resultsKey = key
      if (highlighted !== undefined) {
        const at = now.findIndex((action) => action.id === highlighted)
        if (at >= 0) highlightedIndex.value = at
      }
      settleHighlight()
    },
    { flush: 'sync' },
  )

  function show(): void {
    opening += 1
    resetScopes()
    query.value = ''
    highlightedIndex.value = 0
    explicit.value = false
    recentIds.value = readRecent(options.recentStorageKey)
    /* Rows kept from an earlier opening are not needed any more. */
    lastSeen.clear()
    seenGeneration.value += 1
    open.value = true
    take()
    settleHighlight()
  }

  function hide(): void {
    open.value = false
  }

  /* Chips last for one opening: closed by any means, the palette drops them. */
  watch(open, (isOpen) => {
    if (!isOpen) resetScopes()
  }, { flush: 'sync' })

  function toggle(): void {
    if (open.value) hide()
    else show()
  }

  function moveTo(index: number, opts: { explicit?: boolean } = {}): void {
    const count = results.value.length
    if (count === 0) return
    highlightedIndex.value = Math.max(0, Math.min(count - 1, index))
    explicit.value = opts.explicit ?? true
  }

  /* While the scope list shows, the arrows and Enter act on it. */
  function moveScope(delta: number): void {
    const count = scopeResults.value.length
    if (!count) return
    scopeHighlightedIndex.value = Math.max(0, Math.min(count - 1, scopeHighlightedIndex.value + delta))
  }

  function moveUp(): void {
    if (scopePickerOpen.value) return moveScope(-1)
    moveTo(Math.max(0, highlightedIndex.value - 1))
  }

  function moveDown(): void {
    if (scopePickerOpen.value) return moveScope(1)
    moveTo(highlightedIndex.value < 0 ? 0 : highlightedIndex.value + 1)
  }

  function remember(id: string): void {
    const key = options.recentStorageKey
    if (!key) return
    const next = [id, ...recentIds.value.filter((x) => x !== id)].slice(0, Math.max(recentLimit, 10))
    recentIds.value = next
    try {
      localStorage.setItem(key, JSON.stringify(next))
    } catch {
      /* Storage full or blocked: the list still holds for this visit. */
    }
  }

  async function runAt(index: number): Promise<void> {
    const action = results.value[index]
    if (!action) return
    const isCreate = index === createIndex.value
    if (!isCreate) remember(action.id)
    try {
      await action.run()
    } finally {
      hide()
    }
  }

  async function activate(): Promise<void> {
    if (scopePickerOpen.value) {
      pickScope()
      return
    }
    const index = highlightedIndex.value
    if (index < 0) return
    if (index === createIndex.value && !explicit.value) return
    await runAt(index)
  }

  async function activatePinned(n: number): Promise<boolean> {
    const pinned = sections.value.find((s) => s.kind === 'pinned')
    const item = pinned?.items.find((i) => i.number === n)
    if (!item) return false
    highlightedIndex.value = item.index
    await runAt(item.index)
    return true
  }

  return {
    open,
    query,
    results,
    sections,
    loading,
    failedSources,
    highlightedIndex,
    createIndex,
    pinnedCount,
    show,
    hide,
    toggle,
    moveUp,
    moveDown,
    moveTo,
    activate,
    activatePinned,
    refresh: take,
    activeScopes: computed(() => chosen.value),
    scopeChoices,
    scopePickerOpen,
    scopeQuery,
    scopeResults,
    scopeHighlightedIndex,
    openScopePicker,
    closeScopePicker,
    pickScope,
    removeScope,
    removeLastScope,
  }
}
