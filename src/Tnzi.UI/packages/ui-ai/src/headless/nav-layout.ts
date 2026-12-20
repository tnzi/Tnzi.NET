/**
 * The arrangement of a chat shell's pinned nav (`TChatApp` `navLayout`), as a
 * page stores it: entry ids in the top run, in each of the person's own groups,
 * in "More" and among the hidden ones.
 *
 * `arrangeNavLayout` lays a page's entries out by it; `readNavLayout` reads
 * the arrangement back off the laid-out groups after a move; the rest change
 * one thing about it. Every function returns a new value and leaves its
 * arguments as they were.
 *
 * Imports nothing.
 */

/** A group the person made. `label` is already in the interface's language; `icon` an iconify name. */
export interface ChatNavGroup {
  readonly id: string
  readonly label: string
  readonly icon: string
  readonly items: readonly string[]
}

export interface ChatNavLayout {
  /** The top run, in order (New chat is never listed). */
  readonly main?: readonly string[]
  /** The person's own groups, in order: after the top run, before More. */
  readonly groups?: readonly ChatNavGroup[]
  /** The "More" group. */
  readonly more?: readonly string[]
  /** Entries the person hid: only in the "Hidden" group. */
  readonly hidden?: readonly string[]
}

export interface ArrangedNav<T> {
  readonly main: readonly T[]
  readonly groups: readonly { readonly group: ChatNavGroup; readonly items: readonly T[] }[]
  readonly more: readonly T[]
  readonly hidden: readonly T[]
}

/**
 * The entries laid out by `layout`: each where the layout first lists it (the
 * top run, then the groups in order, then More, then Hidden), and every entry
 * it does not list at the end of the top run in the given order, so an entry
 * added later shows up. Ids that match no entry are left out; every group of
 * the layout is kept, also one with no entry here.
 */
export function arrangeNavLayout<T extends { readonly id: string }>(entries: readonly T[], layout: ChatNavLayout | null | undefined): ArrangedNav<T> {
  if (!layout) return { main: entries, groups: [], more: [], hidden: [] }
  const byId = new Map(entries.map((entry) => [entry.id, entry]))
  const placed = new Set<string>()
  const take = (ids: readonly string[] | undefined): T[] =>
    (ids ?? []).flatMap((id) => {
      const entry = byId.get(id)
      if (!entry || placed.has(id)) return []
      placed.add(id)
      return [entry]
    })
  const main = take(layout.main)
  const groups = (layout.groups ?? []).map((group) => ({ group, items: take(group.items) }))
  const more = take(layout.more)
  const hidden = take(layout.hidden)
  return { main: [...main, ...entries.filter((entry) => !placed.has(entry.id))], groups, more, hidden }
}

/** Where `readNavLayout` finds each part among the nav's groups. */
export interface NavLayoutGroupIds {
  readonly main: string
  readonly more: string
  readonly hidden: string
  /** Entry ids that are never saved (New chat). */
  readonly skip?: readonly string[]
}

/**
 * The arrangement read back off the nav's groups (after a move): the top run,
 * More and Hidden by `ids`, and the person's groups in the order the nav has
 * them, each with its name and icon from `groups`. A group of `groups` the nav
 * does not have is dropped.
 */
export function readNavLayout(
  navGroups: readonly { readonly id: string; readonly items: readonly { readonly id: string }[] }[],
  ids: NavLayoutGroupIds,
  groups: readonly ChatNavGroup[],
): Required<ChatNavLayout> {
  const skip = new Set(ids.skip ?? [])
  const itemsOf = (id: string): string[] =>
    (navGroups.find((g) => g.id === id)?.items ?? []).map((item) => item.id).filter((item) => !skip.has(item))
  const byId = new Map(groups.map((group) => [group.id, group]))
  const custom = navGroups.flatMap((g) => {
    const group = byId.get(g.id)
    return group ? [{ ...group, items: itemsOf(g.id) }] : []
  })
  return { main: itemsOf(ids.main), groups: custom, more: itemsOf(ids.more), hidden: itemsOf(ids.hidden) }
}

/** The arrangement without the group `groupId`: its entries go to the end of More. */
export function deleteNavLayoutGroup(layout: ChatNavLayout, groupId: string): ChatNavLayout {
  const group = layout.groups?.find((g) => g.id === groupId)
  if (!group) return layout
  return {
    ...layout,
    groups: (layout.groups ?? []).filter((g) => g !== group),
    more: [...(layout.more ?? []), ...group.items],
  }
}

/**
 * The arrangement with `group` in it: a new group at the end of the person's
 * groups, or, for an id it already has, that group's name and icon replaced
 * (its entries stay). A new group may bring entries along: they leave
 * wherever they were.
 */
export function putNavLayoutGroup(layout: ChatNavLayout, group: ChatNavGroup): ChatNavLayout {
  const groups = layout.groups ?? []
  if (groups.some((g) => g.id === group.id)) {
    return { ...layout, groups: groups.map((g) => (g.id === group.id ? { ...g, label: group.label, icon: group.icon } : g)) }
  }
  const taken = new Set(group.items)
  const without = (ids: readonly string[] | undefined) => ids?.filter((id) => !taken.has(id))
  return {
    ...layout,
    main: without(layout.main),
    groups: [...groups.map((g) => ({ ...g, items: g.items.filter((id) => !taken.has(id)) })), group],
    more: without(layout.more),
    hidden: without(layout.hidden),
  }
}

/**
 * The arrangement to store after a change made while the shell had folded the
 * top run's last entries into More for display (`folded`, in their top-run
 * order): those still in More go back to the end of the top run, in order,
 * so nothing the person did not move is stored as moved. The entry the change
 * moved (`moved`) stays where it was put.
 */
export function unfoldNavLayout<L extends ChatNavLayout>(layout: L, folded: readonly string[], moved?: string | null): L {
  const back = folded.filter((id) => id !== moved && (layout.more ?? []).includes(id))
  if (back.length === 0) return layout
  const returning = new Set(back)
  return {
    ...layout,
    main: [...(layout.main ?? []), ...back],
    more: (layout.more ?? []).filter((id) => !returning.has(id)),
  }
}
