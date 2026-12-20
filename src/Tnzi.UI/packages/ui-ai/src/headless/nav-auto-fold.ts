/**
 * Folding the pinned nav's top run into "More" while the sidebar is short
 * (`TChatApp` `navAutoFoldRecentRows`): how many of its last entries go into
 * More so that the list under the nav (the recent conversations) keeps room
 * for a few rows.
 *
 * The count is read from the room the list has now and the count that is
 * drawn now, through the room it would have with nothing folded. That base
 * does not depend on the answer, so folding never changes the answer it was
 * folded for (no back and forth while the sidebar settles).
 *
 * Imports nothing.
 */

export interface NavAutoFoldInput {
  /** The height (px) the list under the nav has now. */
  readonly room: number
  /** How many entries are folded in what is drawn now. */
  readonly folded: number
  /** The height (px) the list needs: its heading and its minimum rows. */
  readonly need: number
  /** One nav row and the gap after it (px): what each folded entry gives back. */
  readonly pitch: number
  /** How many top-run entries may fold (the fixed ones never do). */
  readonly foldable: number
  /**
   * Whether the folded More row is drawn without anything folded into it. When
   * it is not, the first entry folded only makes room for that row.
   */
  readonly moreDrawn: boolean
}

/** The room (px) folding `count` entries gives the list under the nav. */
export function navAutoFoldGain(count: number, pitch: number, moreDrawn: boolean): number {
  if (count <= 0) return 0
  return count * pitch - (moreDrawn ? 0 : pitch)
}

/**
 * How many of the top run's last entries to fold: the fewest that give the
 * list its `need`, all of them when even that is not enough, none when the
 * list has room without folding (or folding all of them gives no room).
 */
export function navAutoFoldCount(input: NavAutoFoldInput): number {
  const { room, folded, need, pitch, foldable, moreDrawn } = input
  if (!(pitch > 0) || foldable <= 0 || !Number.isFinite(room) || !Number.isFinite(need)) return 0
  const base = room - navAutoFoldGain(Math.min(folded, foldable), pitch, moreDrawn)
  if (base >= need) return 0
  for (let count = 1; count <= foldable; count += 1) {
    if (base + navAutoFoldGain(count, pitch, moreDrawn) >= need) return count
  }
  /* Folding a lone entry into a More row that was not there gives nothing back. */
  return navAutoFoldGain(foldable, pitch, moreDrawn) > 0 ? foldable : 0
}
