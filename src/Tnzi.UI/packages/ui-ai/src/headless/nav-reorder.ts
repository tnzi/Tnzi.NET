/**
 * Moving a sidebar entry to another place: within its group or into another
 * group that takes entries (`TSidebarNav`'s `reorderable` groups).
 *
 * A move says which entry goes where: the group it ends up in and its index
 * there, counted after it has left its old place. Entries marked `fixed` keep
 * their place: a move that would shift one of them (put something above "New
 * chat", carry "New chat" itself away) is not allowed.
 *
 * The nav only reports a move; the page applies it to its own data (with
 * `applyNavMove`, or by updating whatever it keeps) and passes the new groups
 * back.
 *
 * Imports nothing.
 */

export interface NavMove {
  readonly itemId: string
  readonly fromGroupId: string
  readonly toGroupId: string
  /** The entry's index in the target group once it has moved. */
  readonly index: number
}

/** The part of a nav group a move reads. */
export interface ReorderableGroup<I extends ReorderableItem = ReorderableItem> {
  readonly id: string
  readonly items: readonly I[]
  readonly reorderable?: boolean
}

export interface ReorderableItem {
  readonly id: string
  readonly fixed?: boolean
}

function locate<G extends ReorderableGroup>(groups: readonly G[], itemId: string): { group: G; index: number } | null {
  for (const group of groups) {
    const index = group.items.findIndex((item) => item.id === itemId)
    if (index >= 0) return { group, index }
  }
  return null
}

/** The groups with the move made, every other group as it was. Returns `groups` itself when the move cannot be made. */
export function applyNavMove<G extends ReorderableGroup>(groups: readonly G[], move: NavMove): readonly G[] {
  const from = groups.find((g) => g.id === move.fromGroupId)
  const to = groups.find((g) => g.id === move.toGroupId)
  const item = from?.items.find((i) => i.id === move.itemId)
  if (!from || !to || !item) return groups
  const without = from.items.filter((i) => i.id !== move.itemId)
  const targetBase = from === to ? without : to.items
  const index = Math.max(0, Math.min(move.index, targetBase.length))
  const inserted = [...targetBase.slice(0, index), item, ...targetBase.slice(index)]
  return groups.map((group) => {
    if (group === to) return { ...group, items: inserted }
    if (group === from) return { ...group, items: without }
    return group
  })
}

/**
 * Whether a move can be made: the entry is not fixed, both groups take
 * entries, it changes something, and every fixed entry keeps its index.
 */
export function canApplyNavMove(groups: readonly ReorderableGroup[], move: NavMove): boolean {
  const found = locate(groups, move.itemId)
  if (!found || found.group.id !== move.fromGroupId) return false
  if (found.group.items[found.index]!.fixed) return false
  const to = groups.find((g) => g.id === move.toGroupId)
  if (!found.group.reorderable || !to?.reorderable) return false
  const limit = found.group === to ? found.group.items.length - 1 : to.items.length
  if (move.index < 0 || move.index > limit) return false
  if (found.group === to && move.index === found.index) return false
  const after = applyNavMove(groups, move)
  for (const group of [found.group, to]) {
    const moved = after.find((g) => g.id === group.id)!
    for (let i = 0; i < group.items.length; i += 1) {
      const fixed = group.items[i]!
      if (fixed.fixed && moved.items[i]?.id !== fixed.id) return false
    }
  }
  return true
}

export interface NavMoveChoices {
  readonly up: NavMove | null
  readonly down: NavMove | null
  /** To the end of each other group that takes entries, in order. */
  readonly toGroups: readonly NavMove[]
}

/** What the entry's menu offers: one place up, one down, and into each other group. */
export function navMoveChoices(groups: readonly ReorderableGroup[], itemId: string): NavMoveChoices {
  const found = locate(groups, itemId)
  if (!found) return { up: null, down: null, toGroups: [] }
  const step = (index: number): NavMove | null => {
    const move = { itemId, fromGroupId: found.group.id, toGroupId: found.group.id, index }
    return canApplyNavMove(groups, move) ? move : null
  }
  const toGroups = groups
    .filter((g) => g.id !== found.group.id)
    .map((g) => ({ itemId, fromGroupId: found.group.id, toGroupId: g.id, index: g.items.length }))
    .filter((move) => canApplyNavMove(groups, move))
  return { up: step(found.index - 1), down: step(found.index + 1), toGroups }
}

/** Whether an entry can be moved at all (it is not fixed and its group takes entries). */
export function isNavItemMovable(groups: readonly ReorderableGroup[], itemId: string): boolean {
  const choices = navMoveChoices(groups, itemId)
  return Boolean(choices.up || choices.down || choices.toGroups.length)
}

/**
 * The index a pointer at `y` drops at, among the rows of the target group
 * (their top and bottom, in order, the dragged row left out): before the first
 * row whose middle is below the pointer.
 */
export function dropIndexAt(rows: readonly { top: number; bottom: number }[], y: number): number {
  const index = rows.findIndex((row) => y < (row.top + row.bottom) / 2)
  return index < 0 ? rows.length : index
}
