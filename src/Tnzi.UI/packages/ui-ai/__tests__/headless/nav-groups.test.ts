/**
 * The person's own nav groups and hidden entries in `nav-reorder`: Hide and
 * Show (`hiddenEntries` / `showTo`), what a drag may do with them, and moving
 * a `sortable` group among the others (by its menu and by dragging).
 */
import { describe, expect, it } from 'vitest';
import {
  applyNavGroupMove,
  canApplyNavGroupMove,
  canApplyNavMove,
  isNavItemDraggable,
  isNavItemMovable,
  navDragTarget,
  navGroupDragIndex,
  navGroupDragShifts,
  navGroupMoveChoices,
  navMoveChoices,
  type NavDragBlock,
  type NavGroupDragBlock,
  type ReorderableGroup,
} from '../../src/headless/nav-reorder';

const GROUPS: ReorderableGroup[] = [
  { id: 'top', reorderable: true, items: [{ id: 'new', fixed: true }, { id: 'a' }, { id: 'b' }] },
  { id: 'work', reorderable: true, sortable: true, items: [{ id: 'c' }] },
  { id: 'home', reorderable: true, sortable: true, items: [] },
  { id: 'more', reorderable: true, items: [{ id: 'x' }] },
  { id: 'hidden', reorderable: true, hiddenEntries: true, showTo: 'more', items: [{ id: 'h' }] },
];

describe('Hide and Show', () => {
  it('offers Hide (to the end of Hidden) and every other group, empty ones too, but not Hidden in Move to', () => {
    const choices = navMoveChoices(GROUPS, 'a');
    expect(choices.hide).toEqual({ itemId: 'a', fromGroupId: 'top', toGroupId: 'hidden', index: 1 });
    expect(choices.show).toBeNull();
    expect(choices.toGroups.map((m) => m.toGroupId)).toEqual(['work', 'home', 'more']);
  });

  it('offers only Show (to the end of showTo) on a hidden entry', () => {
    expect(navMoveChoices(GROUPS, 'h')).toEqual({
      up: null,
      down: null,
      toGroups: [],
      hide: null,
      show: { itemId: 'h', fromGroupId: 'hidden', toGroupId: 'more', index: 1 },
    });
  });

  it('offers no Hide on a fixed entry, and none at all without a Hidden group', () => {
    expect(navMoveChoices(GROUPS, 'new').hide).toBeNull();
    expect(navMoveChoices(GROUPS.slice(0, 4), 'a').hide).toBeNull();
  });

  it('allows into Hidden only at its end and out of it only to the end of showTo', () => {
    expect(canApplyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'top', toGroupId: 'hidden', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'h', fromGroupId: 'hidden', toGroupId: 'top', index: 1 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'h', fromGroupId: 'hidden', toGroupId: 'more', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'h', fromGroupId: 'hidden', toGroupId: 'hidden', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'h', fromGroupId: 'hidden', toGroupId: 'more', index: 1 })).toBe(true);
  });

  it('a hidden entry can be shown but not dragged; a fixed one neither', () => {
    expect(isNavItemMovable(GROUPS, 'h')).toBe(true);
    expect(isNavItemDraggable(GROUPS, 'h')).toBe(false);
    expect(isNavItemDraggable(GROUPS, 'a')).toBe(true);
    expect(isNavItemMovable(GROUPS, 'new')).toBe(false);
  });

  it('never drops a dragged entry into Hidden', () => {
    const row = (groupId: string, itemId: string, top: number): NavDragBlock => ({ kind: 'row', groupId, itemId, top, bottom: top + 32 });
    const blocks: NavDragBlock[] = [
      row('top', 'new', 0),
      row('top', 'a', 33),
      row('top', 'b', 66),
      { kind: 'heading', groupId: 'more', top: 99, bottom: 131 },
      { kind: 'heading', groupId: 'hidden', top: 132, bottom: 164 },
      row('hidden', 'h', 165),
    ];
    const target = navDragTarget(GROUPS, { blocks, collapsedGroups: ['more'] }, 'a', 180);
    expect(target).toEqual({ groupId: 'more', index: 1, intoHeading: true, home: false });
  });
});

describe('moving a group', () => {
  const three: ReorderableGroup[] = [
    { id: 'top', items: [] },
    { id: 'g1', sortable: true, items: [] },
    { id: 'g2', sortable: true, items: [] },
    { id: 'g3', sortable: true, items: [] },
    { id: 'more', items: [] },
  ];

  it('moves a sortable group among the sortable ones, the others keeping their places', () => {
    expect(applyNavGroupMove(three, { groupId: 'g3', index: 0 }).map((g) => g.id)).toEqual(['top', 'g3', 'g1', 'g2', 'more']);
    expect(applyNavGroupMove(three, { groupId: 'g1', index: 2 }).map((g) => g.id)).toEqual(['top', 'g2', 'g3', 'g1', 'more']);
  });

  it('refuses a group that is not sortable, an index out of range, or no change', () => {
    expect(canApplyNavGroupMove(three, { groupId: 'more', index: 0 })).toBe(false);
    expect(canApplyNavGroupMove(three, { groupId: 'g1', index: 3 })).toBe(false);
    expect(canApplyNavGroupMove(three, { groupId: 'g1', index: -1 })).toBe(false);
    expect(canApplyNavGroupMove(three, { groupId: 'g2', index: 1 })).toBe(false);
    expect(applyNavGroupMove(three, { groupId: 'g2', index: 1 })).toBe(three);
  });

  it('offers up and down within the sortable run', () => {
    expect(navGroupMoveChoices(three, 'g1')).toEqual({ up: null, down: { groupId: 'g1', index: 1 } });
    expect(navGroupMoveChoices(three, 'g2')).toEqual({ up: { groupId: 'g2', index: 0 }, down: { groupId: 'g2', index: 2 } });
    expect(navGroupMoveChoices(three, 'more')).toEqual({ up: null, down: null });
  });

  /* Three groups: g1 a 32px row, g2 a row and two open entries (98px), g3 a row; 1px apart. */
  const BLOCKS: NavGroupDragBlock[] = [
    { groupId: 'g1', top: 0, bottom: 32 },
    { groupId: 'g2', top: 33, bottom: 131 },
    { groupId: 'g3', top: 132, bottom: 164 },
  ];

  it('reads the drop against the layout with the dragged group taken out', () => {
    // g1 out: g2 at 0..98, g3 at 99..131.
    expect(navGroupDragIndex(BLOCKS, 'g1', 10)).toBe(0);
    expect(navGroupDragIndex(BLOCKS, 'g1', 60)).toBe(1);
    expect(navGroupDragIndex(BLOCKS, 'g1', 150)).toBe(2);
    expect(navGroupDragIndex(BLOCKS, 'g3', 5)).toBe(0);
    expect(navGroupDragIndex(BLOCKS, 'g3', 70)).toBe(1);
    expect(navGroupDragIndex(BLOCKS, 'g3', 90)).toBe(2);
    expect(navGroupDragIndex(BLOCKS, 'nope', 90)).toBe(-1);
  });

  it('slides the groups passed by one pitch of the dragged group and settles it in the gap', () => {
    // g1 below g2: g2 slides up 33, g1 lands with its bottom where g2's was.
    expect(navGroupDragShifts(BLOCKS, 'g1', 1)).toEqual({ shifts: [0, -33, 0], landing: 99 });
    // g3 above g1 and g2: both slide down 33, g3 lands at g1's top.
    expect(navGroupDragShifts(BLOCKS, 'g3', 0)).toEqual({ shifts: [33, 33, 0], landing: -132 });
    // g2 (99px with its gap) after g3.
    expect(navGroupDragShifts(BLOCKS, 'g2', 2)).toEqual({ shifts: [0, 0, -99], landing: 33 });
    expect(navGroupDragShifts(BLOCKS, 'g2', 1)).toEqual({ shifts: [0, 0, 0], landing: 0 });
  });
});
