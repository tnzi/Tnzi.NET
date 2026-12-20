/**
 * Dragging a sidebar entry (`navDragTarget`, `navDragShifts`): where the pointer
 * drops it, how far every heading and row slides to open the gap, and where the
 * dragged row settles.
 *
 * The layout: an untitled group of four 32px rows one pixel apart (New chat
 * fixed on top), then 12px of section gap, a "More" heading 28px high, 5px,
 * and its one row.
 */
import { describe, expect, it } from 'vitest';
import {
  navDragPitch,
  navDragShifts,
  navDragTarget,
  type NavDragBlock,
  type NavDragLayout,
  type ReorderableGroup,
} from '../../src/headless/nav-reorder';

const GROUPS: ReorderableGroup[] = [
  { id: 'top', reorderable: true, items: [{ id: 'new', fixed: true }, { id: 'a' }, { id: 'b' }, { id: 'c' }] },
  { id: 'more', reorderable: true, items: [{ id: 'x' }] },
];

const row = (groupId: string, itemId: string, top: number): NavDragBlock => ({ kind: 'row', groupId, itemId, top, bottom: top + 32 });
const BLOCKS: NavDragBlock[] = [
  row('top', 'new', 0),
  row('top', 'a', 33),
  row('top', 'b', 66),
  row('top', 'c', 99),
  { kind: 'heading', groupId: 'more', top: 143, bottom: 171 },
  row('more', 'x', 176),
];
const LAYOUT: NavDragLayout = { blocks: BLOCKS, collapsedGroups: [] };
const FOLDED: NavDragLayout = { blocks: BLOCKS.slice(0, 5), collapsedGroups: ['more'] };

/** The shift of each block by its key (`head:<group>` or the row's id), the zeros left out. */
function moved(layout: NavDragLayout, shifts: readonly number[]): Record<string, number> {
  const out: Record<string, number> = {};
  layout.blocks.forEach((b, i) => {
    if (shifts[i] !== 0) out[b.itemId ?? `head:${b.groupId}`] = shifts[i]!;
  });
  return out;
}

describe('navDragTarget', () => {
  it('drops before the first row whose middle is below the pointer, read with the dragged row taken out', () => {
    expect(navDragTarget(GROUPS, LAYOUT, 'c', 40)).toEqual({ groupId: 'top', index: 1, intoHeading: false, home: false });
    // Without a, b is at 33..65 and c at 66..98 (middle 82): 70 is before c, 85 past it.
    expect(navDragTarget(GROUPS, LAYOUT, 'a', 70)).toEqual({ groupId: 'top', index: 2, intoHeading: false, home: false });
    expect(navDragTarget(GROUPS, LAYOUT, 'a', 85)).toEqual({ groupId: 'top', index: 3, intoHeading: false, home: false });
  });

  it('never above a fixed entry: the nearest place a move may go', () => {
    expect(navDragTarget(GROUPS, LAYOUT, 'c', 5)).toEqual({ groupId: 'top', index: 1, intoHeading: false, home: false });
  });

  it('is the entry\'s own place where it started, and where nothing may go', () => {
    expect(navDragTarget(GROUPS, LAYOUT, 'b', 80)).toEqual({ groupId: 'top', index: 2, intoHeading: false, home: true });
    expect(navDragTarget(GROUPS, LAYOUT, 'a', 5)).toEqual({ groupId: 'top', index: 1, intoHeading: false, home: true });
    const fixedOnly: ReorderableGroup[] = [{ id: 'g', items: [{ id: 'p' }, { id: 'q' }] }];
    const plain: NavDragLayout = { blocks: [row('g', 'p', 0), row('g', 'q', 33)], collapsedGroups: [] };
    expect(navDragTarget(fixedOnly, plain, 'q', 0)).toEqual({ groupId: 'g', index: 1, intoHeading: false, home: true });
  });

  it('moves into another group, the nearest one when the pointer is between or past them', () => {
    expect(navDragTarget(GROUPS, LAYOUT, 'a', 300)).toEqual({ groupId: 'more', index: 1, intoHeading: false, home: false });
    expect(navDragTarget(GROUPS, LAYOUT, 'a', 120)).toEqual({ groupId: 'more', index: 0, intoHeading: false, home: false });
    expect(navDragTarget(GROUPS, LAYOUT, 'x', -50)).toEqual({ groupId: 'top', index: 1, intoHeading: false, home: false });
  });

  it('onto a folded group: its end, no gap', () => {
    expect(navDragTarget(GROUPS, FOLDED, 'a', 120)).toEqual({ groupId: 'more', index: 1, intoHeading: true, home: false });
  });

  it('into an empty open group: its first place', () => {
    const groups: ReorderableGroup[] = [GROUPS[0]!, { id: 'more', reorderable: true, items: [] }];
    const layout: NavDragLayout = { blocks: BLOCKS.slice(0, 5), collapsedGroups: [] };
    expect(navDragTarget(groups, layout, 'b', 150)).toEqual({ groupId: 'more', index: 0, intoHeading: false, home: false });
  });

  it('is null for an entry it does not know', () => {
    expect(navDragTarget(GROUPS, LAYOUT, 'nope', 10)).toBeNull();
  });
});

describe('navDragShifts', () => {
  it('a pitch is the row and the gap below it', () => {
    expect(navDragPitch(LAYOUT, 'a')).toBe(33);
    expect(navDragPitch({ ...LAYOUT, gap: 4 }, 'a')).toBe(36);
  });

  it('moving up: the rows it passes slide down, the row settles in their old place', () => {
    const target = navDragTarget(GROUPS, LAYOUT, 'c', 40)!;
    const { shifts, landing } = navDragShifts(LAYOUT, 'c', target);
    expect(moved(LAYOUT, shifts)).toEqual({ a: 33, b: 33 });
    expect(landing).toBe(-66);
  });

  it('moving down: the rows it passes slide up', () => {
    const target = navDragTarget(GROUPS, LAYOUT, 'a', 70)!;
    const { shifts, landing } = navDragShifts(LAYOUT, 'a', target);
    expect(moved(LAYOUT, shifts)).toEqual({ b: -33 });
    expect(landing).toBe(33);
  });

  it('into another group: everything between closes up, the gap opens at the target', () => {
    const end = navDragShifts(LAYOUT, 'a', navDragTarget(GROUPS, LAYOUT, 'a', 300)!);
    expect(moved(LAYOUT, end.shifts)).toEqual({ b: -33, c: -33, 'head:more': -33, x: -33 });
    // Below x, which has closed up to 143..175: 176, from a's top at 33.
    expect(end.landing).toBe(176 - 33);
    const first = navDragShifts(LAYOUT, 'a', navDragTarget(GROUPS, LAYOUT, 'a', 120)!);
    expect(moved(LAYOUT, first.shifts)).toEqual({ b: -33, c: -33, 'head:more': -33 });
    expect(first.landing).toBe(176 - 33 - 33);
  });

  it('onto a folded heading: the rest closes up and the row settles onto the heading', () => {
    const { shifts, landing } = navDragShifts(FOLDED, 'a', navDragTarget(GROUPS, FOLDED, 'a', 150)!);
    expect(moved(FOLDED, shifts)).toEqual({ b: -33, c: -33, 'head:more': -33 });
    expect(landing).toBe(143 - 33 - 33);
  });

  it('into an empty group: settles below the heading, as far as a heading is from its first row', () => {
    const groups: ReorderableGroup[] = [
      { id: 'top', reorderable: true, items: [{ id: 'a' }] },
      { id: 'other', reorderable: true, items: [{ id: 'y' }] },
      { id: 'more', reorderable: true, items: [] },
    ];
    const layout: NavDragLayout = {
      blocks: [
        row('top', 'a', 0),
        { kind: 'heading', groupId: 'other', top: 44, bottom: 72 },
        row('other', 'y', 77),
        { kind: 'heading', groupId: 'more', top: 121, bottom: 149 },
      ],
      collapsedGroups: [],
    };
    const target = navDragTarget(groups, layout, 'a', 140)!;
    expect(target).toEqual({ groupId: 'more', index: 0, intoHeading: false, home: false });
    const { landing } = navDragShifts(layout, 'a', target);
    expect(landing).toBe(149 - 33 + 5);
  });

  it('over its own place nothing moves', () => {
    const { shifts, landing } = navDragShifts(LAYOUT, 'b', navDragTarget(GROUPS, LAYOUT, 'b', 80)!);
    expect(moved(LAYOUT, shifts)).toEqual({});
    expect(landing).toBe(0);
  });
});
