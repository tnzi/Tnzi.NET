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
 * Dragging (`navDragTarget`, `navDragShifts`) works on a snapshot of the nav's
 * layout taken when the drag starts: its headings and rows, top to bottom.
 * Where the pointer drops is read against that layout with the dragged row
 * taken out, so opening a gap under the pointer never moves the spot it reads
 * (no flicker back and forth); the shifts then say how far each heading and
 * row slides to open the gap, and where the dragged row settles.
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
  /**
   * Holds the entries the person hid. An entry goes in only through its
   * menu's Hide (to the end) and comes out only through Show (to the end of
   * `showTo`); it is never dragged in or out, nor moved up or down in it.
   */
  readonly hiddenEntries?: boolean
  /** Of a `hiddenEntries` group: where Show puts an entry back. */
  readonly showTo?: string
  /** The group itself can be moved among the other `sortable` groups (`NavGroupMove`). */
  readonly sortable?: boolean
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
 * entries, it changes something, and every fixed entry keeps its index. Into
 * a `hiddenEntries` group only from another group and to its end (Hide); out
 * of one only to the end of its `showTo` (Show).
 */
export function canApplyNavMove(groups: readonly ReorderableGroup[], move: NavMove): boolean {
  const found = locate(groups, move.itemId)
  if (!found || found.group.id !== move.fromGroupId) return false
  if (found.group.items[found.index]!.fixed) return false
  const to = groups.find((g) => g.id === move.toGroupId)
  if (!found.group.reorderable || !to?.reorderable) return false
  if (found.group.hiddenEntries || to.hiddenEntries) {
    if (found.group === to) return false
    if (to.hiddenEntries && move.index !== to.items.length) return false
    if (found.group.hiddenEntries && (found.group.showTo !== to.id || to.hiddenEntries || move.index !== to.items.length)) return false
  }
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
  /** To the end of each other group that takes entries, in order (not a `hiddenEntries` one). */
  readonly toGroups: readonly NavMove[]
  /** Into the `hiddenEntries` group, when there is one and the entry is not in it. */
  readonly hide: NavMove | null
  /** Out of the `hiddenEntries` group the entry is in, back to its `showTo`. */
  readonly show: NavMove | null
}

const NO_CHOICES: NavMoveChoices = { up: null, down: null, toGroups: [], hide: null, show: null }

/** What the entry's menu offers: one place up, one down, into each other group, Hide or Show. */
export function navMoveChoices(groups: readonly ReorderableGroup[], itemId: string): NavMoveChoices {
  const found = locate(groups, itemId)
  if (!found) return NO_CHOICES
  const from = found.group
  const to = (g: ReorderableGroup): NavMove => ({ itemId, fromGroupId: from.id, toGroupId: g.id, index: g.items.length })
  const allowed = (move: NavMove): NavMove | null => (canApplyNavMove(groups, move) ? move : null)
  if (from.hiddenEntries) {
    const back = groups.find((g) => g.id === from.showTo)
    return { ...NO_CHOICES, show: back ? allowed(to(back)) : null }
  }
  const step = (index: number): NavMove | null => allowed({ itemId, fromGroupId: from.id, toGroupId: from.id, index })
  const toGroups = groups
    .filter((g) => g.id !== from.id && !g.hiddenEntries)
    .map(to)
    .filter((move) => canApplyNavMove(groups, move))
  const stash = groups.find((g) => g.hiddenEntries)
  return { up: step(found.index - 1), down: step(found.index + 1), toGroups, hide: stash ? allowed(to(stash)) : null, show: null }
}

/** Whether an entry can be dragged: it can move up, down or into another group. */
export function isNavItemDraggable(groups: readonly ReorderableGroup[], itemId: string): boolean {
  const choices = navMoveChoices(groups, itemId)
  return Boolean(choices.up || choices.down || choices.toGroups.length)
}

/** Whether an entry can be moved at all (it is not fixed and its group takes entries): dragged, hidden or shown. */
export function isNavItemMovable(groups: readonly ReorderableGroup[], itemId: string): boolean {
  const choices = navMoveChoices(groups, itemId)
  return Boolean(choices.up || choices.down || choices.toGroups.length || choices.hide || choices.show)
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

/** A heading or a row of the nav, as laid out when a drag starts (px, any origin shared by all). */
export interface NavDragBlock {
  readonly kind: 'heading' | 'row'
  readonly groupId: string
  /** The row's entry. */
  readonly itemId?: string
  readonly top: number
  readonly bottom: number
}

export interface NavDragLayout {
  /** Every visible heading and row, in document order. */
  readonly blocks: readonly NavDragBlock[]
  /** Groups whose entries are folded away: dropping on one puts the entry at its end. */
  readonly collapsedGroups: readonly string[]
  /** The space between two rows (px). Default 1. */
  readonly gap?: number
}

/** Where a dragged entry would go. */
export interface NavDragTarget {
  readonly groupId: string
  /** Its index there once moved, as in `NavMove`. */
  readonly index: number
  /** Onto a folded group's heading: it goes to the end, and no gap opens. */
  readonly intoHeading: boolean
  /** The place it came from: dropping there changes nothing. */
  readonly home: boolean
}

interface Placed {
  readonly block: NavDragBlock
  /** Its index in `layout.blocks`. */
  readonly order: number
  readonly top: number
  readonly bottom: number
}

/** The row's height plus the gap below it: how far the rest slides when it leaves or arrives. */
export function navDragPitch(layout: NavDragLayout, itemId: string): number {
  const row = layout.blocks.find((b) => b.kind === 'row' && b.itemId === itemId)
  return row ? row.bottom - row.top + (layout.gap ?? 1) : 0
}

/* The layout as it would be with the dragged row gone: what follows it moves up a pitch. */
function withoutDragged(layout: NavDragLayout, itemId: string): { placed: Placed[]; dragged: number; pitch: number } {
  const dragged = layout.blocks.findIndex((b) => b.kind === 'row' && b.itemId === itemId)
  const pitch = navDragPitch(layout, itemId)
  const placed: Placed[] = []
  layout.blocks.forEach((block, order) => {
    if (order === dragged) return
    const up = dragged >= 0 && order > dragged ? pitch : 0
    placed.push({ block, order, top: block.top - up, bottom: block.bottom - up })
  })
  return { placed, dragged, pitch }
}

function homeOf(groups: readonly ReorderableGroup[], itemId: string): NavDragTarget | null {
  const found = locate(groups, itemId)
  return found ? { groupId: found.group.id, index: found.index, intoHeading: false, home: true } : null
}

/**
 * Where a pointer at `y` (same origin as the layout) would drop the dragged
 * entry. The reorderable group under the pointer, or the nearest one; in it,
 * before the first row whose middle is below the pointer, moved to the
 * nearest place a move may go (never above a fixed entry); onto a folded
 * group, its end. Where nothing may go, the entry's own place (`home`).
 * `null` only when the entry is not in `groups`.
 */
export function navDragTarget(
  groups: readonly ReorderableGroup[],
  layout: NavDragLayout,
  itemId: string,
  y: number,
): NavDragTarget | null {
  const home = homeOf(groups, itemId)
  if (!home) return null
  const { placed } = withoutDragged(layout, itemId)

  let best: { group: ReorderableGroup; blocks: Placed[]; distance: number } | null = null
  for (const group of groups) {
    if (!group.reorderable || group.hiddenEntries) continue
    const blocks = placed.filter((p) => p.block.groupId === group.id)
    if (blocks.length === 0) continue
    const top = Math.min(...blocks.map((b) => b.top))
    const bottom = Math.max(...blocks.map((b) => b.bottom))
    const distance = y < top ? top - y : y > bottom ? y - bottom : 0
    if (!best || distance < best.distance) best = { group, blocks, distance }
  }
  if (!best) return home
  const { group } = best
  const move = (index: number): NavMove => ({ itemId, fromGroupId: home.groupId, toGroupId: group.id, index })

  if (layout.collapsedGroups.includes(group.id)) {
    const index = group.items.filter((i) => i.id !== itemId).length
    return canApplyNavMove(groups, move(index)) ? { groupId: group.id, index, intoHeading: true, home: false } : home
  }

  const rows = best.blocks.filter((b) => b.block.kind === 'row')
  const wanted = dropIndexAt(rows, y)
  const isHome = (index: number) => group.id === home.groupId && index === home.index
  for (let step = 0; step <= rows.length; step += 1) {
    for (const index of step === 0 ? [wanted] : [wanted - step, wanted + step]) {
      if (index < 0 || index > rows.length) continue
      if (isHome(index)) return home
      if (canApplyNavMove(groups, move(index))) return { groupId: group.id, index, intoHeading: false, home: false }
    }
  }
  return home
}

/* The space between a heading and its first row, read off a group that has both; else the row gap. */
function headingGap(layout: NavDragLayout): number {
  const { blocks } = layout
  for (let i = 0; i + 1 < blocks.length; i += 1) {
    const heading = blocks[i]!
    const next = blocks[i + 1]!
    if (heading.kind === 'heading' && next.kind === 'row' && next.groupId === heading.groupId) return next.top - heading.bottom
  }
  return layout.gap ?? 1
}

export interface NavDragShifts {
  /** How far (px) each block of `layout.blocks` slides, by its index there; the dragged row's own is 0. */
  readonly shifts: readonly number[]
  /** How far (px) the dragged row moves from where it was to settle at the target. */
  readonly landing: number
}

/**
 * How the nav looks with the dragged entry over `target`: the rows after its
 * old place close up, the rows from its new place on open a gap of one pitch
 * (none onto a folded heading), and the dragged row settles in that gap (onto
 * the heading). Over its own place nothing moves.
 */
export function navDragShifts(layout: NavDragLayout, itemId: string, target: NavDragTarget): NavDragShifts {
  const shifts: number[] = layout.blocks.map(() => 0)
  if (target.home) return { shifts, landing: 0 }
  const { placed, dragged, pitch } = withoutDragged(layout, itemId)
  if (dragged < 0) return { shifts, landing: 0 }
  const origin = layout.blocks[dragged]!
  const gap = layout.gap ?? 1

  for (const p of placed) shifts[p.order] = p.top - p.block.top

  const inGroup = placed.filter((p) => p.block.groupId === target.groupId)
  if (target.intoHeading) {
    const heading = inGroup.find((p) => p.block.kind === 'heading') ?? inGroup[0]
    return { shifts, landing: heading ? heading.top - origin.top : 0 }
  }

  const rows = inGroup.filter((p) => p.block.kind === 'row')
  const before = rows[target.index]
  /* The gap opens in front of the row now at the target index, or after the group's last block. */
  const last = inGroup[inGroup.length - 1]
  const opensAt = before ? before.order : last ? last.order + 1 : -1
  let landingTop: number
  if (before) landingTop = before.top
  else if (last) landingTop = last.bottom + (last.block.kind === 'heading' ? headingGap(layout) : gap)
  else landingTop = origin.top
  if (opensAt >= 0) {
    for (const p of placed) if (p.order >= opensAt) shifts[p.order] = shifts[p.order]! + pitch
  }
  return { shifts, landing: landingTop - origin.top }
}


/* ── Moving a group ─────────────────────────────────────────────────────── */

/**
 * A `sortable` group moved among the other sortable groups: `index` is its
 * place among them (in the groups' order, those not drawn too) once it has
 * left its old one. Groups that are not sortable keep their places.
 */
export interface NavGroupMove {
  readonly groupId: string
  readonly index: number
}

/** The groups with the group moved; `groups` itself when the move cannot be made. */
export function applyNavGroupMove<G extends ReorderableGroup>(groups: readonly G[], move: NavGroupMove): readonly G[] {
  if (!canApplyNavGroupMove(groups, move)) return groups
  const sortable = groups.filter((g) => g.sortable)
  const moving = sortable.find((g) => g.id === move.groupId)!
  const rest = sortable.filter((g) => g !== moving)
  const order = [...rest.slice(0, move.index), moving, ...rest.slice(move.index)]
  let next = 0
  return groups.map((g) => (g.sortable ? order[next++]! : g))
}

/** Whether the group is sortable, the index is in range, and the move changes something. */
export function canApplyNavGroupMove(groups: readonly ReorderableGroup[], move: NavGroupMove): boolean {
  const sortable = groups.filter((g) => g.sortable)
  const from = sortable.findIndex((g) => g.id === move.groupId)
  if (from < 0) return false
  return move.index >= 0 && move.index < sortable.length && move.index !== from
}

/** What a group's menu (and Alt+Up / Alt+Down on its row) offers: one place up, one down. */
export function navGroupMoveChoices(groups: readonly ReorderableGroup[], groupId: string): { up: NavGroupMove | null; down: NavGroupMove | null } {
  const sortable = groups.filter((g) => g.sortable)
  const from = sortable.findIndex((g) => g.id === groupId)
  const step = (index: number): NavGroupMove | null => {
    const move = { groupId, index }
    return from >= 0 && canApplyNavGroupMove(groups, move) ? move : null
  }
  return { up: step(from - 1), down: step(from + 1) }
}

/** A sortable group as drawn when a group drag starts: its row and its open entries (px, any shared origin). */
export interface NavGroupDragBlock {
  readonly groupId: string
  readonly top: number
  readonly bottom: number
}

/**
 * Where a group dragged with the pointer at `y` would go among the drawn
 * sortable groups (`blocks`, top to bottom, the dragged one among them): its
 * index among them once it has left its place. Read against the layout with
 * the dragged group taken out, so the gap opening never moves the spot.
 */
export function navGroupDragIndex(blocks: readonly NavGroupDragBlock[], groupId: string, y: number): number {
  const from = blocks.findIndex((b) => b.groupId === groupId)
  if (from < 0) return -1
  const dragged = blocks[from]!
  const pitch = dragged.bottom - dragged.top + gapBetween(blocks)
  const rest = blocks
    .map((b, i) => (i > from ? { top: b.top - pitch, bottom: b.bottom - pitch } : b))
    .filter((_, i) => i !== from)
  return dropIndexAt(rest, y)
}

function gapBetween(blocks: readonly NavGroupDragBlock[]): number {
  return blocks.length > 1 ? Math.max(0, blocks[1]!.top - blocks[0]!.bottom) : 0
}

/**
 * How far each drawn sortable group slides with the dragged one over `index`
 * (by its place in `blocks`; the dragged one's own is 0), and how far the
 * dragged one moves to settle there.
 */
export function navGroupDragShifts(blocks: readonly NavGroupDragBlock[], groupId: string, index: number): NavDragShifts {
  const shifts = blocks.map(() => 0)
  const from = blocks.findIndex((b) => b.groupId === groupId)
  if (from < 0 || index === from || index < 0 || index >= blocks.length) return { shifts, landing: 0 }
  const dragged = blocks[from]!
  const pitch = dragged.bottom - dragged.top + gapBetween(blocks)
  if (index < from) {
    for (let i = index; i < from; i += 1) shifts[i] = pitch
    return { shifts, landing: blocks[index]!.top - dragged.top }
  }
  for (let i = from + 1; i <= index; i += 1) shifts[i] = -pitch
  return { shifts, landing: blocks[index]!.bottom - dragged.bottom }
}
