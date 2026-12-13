import { describe, expect, it } from 'vitest';
import {
  applyNavMove,
  canApplyNavMove,
  dropIndexAt,
  isNavItemMovable,
  navMoveChoices,
  type ReorderableGroup,
} from '../../src/headless/nav-reorder';

const GROUPS: ReorderableGroup[] = [
  { id: 'top', reorderable: true, items: [{ id: 'new', fixed: true }, { id: 'a' }, { id: 'b' }, { id: 'c' }] },
  { id: 'more', reorderable: true, items: [{ id: 'x' }] },
  { id: 'static', items: [{ id: 's' }] },
];
const ids = (groups: readonly ReorderableGroup[], id: string) => groups.find((g) => g.id === id)!.items.map((i) => i.id);

describe('applyNavMove', () => {
  it('reorders within a group without touching the input', () => {
    const after = applyNavMove(GROUPS, { itemId: 'c', fromGroupId: 'top', toGroupId: 'top', index: 1 });
    expect(ids(after, 'top')).toEqual(['new', 'c', 'a', 'b']);
    expect(ids(GROUPS, 'top')).toEqual(['new', 'a', 'b', 'c']);
    expect(after[1]).toBe(GROUPS[1]);
  });

  it('moves across groups', () => {
    const after = applyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'top', toGroupId: 'more', index: 0 });
    expect(ids(after, 'top')).toEqual(['new', 'b', 'c']);
    expect(ids(after, 'more')).toEqual(['a', 'x']);
  });

  it('returns the groups unchanged for an unknown entry', () => {
    expect(applyNavMove(GROUPS, { itemId: 'zz', fromGroupId: 'top', toGroupId: 'top', index: 0 })).toBe(GROUPS);
  });
});

describe('canApplyNavMove', () => {
  it('refuses to move a fixed entry or to put anything above it', () => {
    expect(canApplyNavMove(GROUPS, { itemId: 'new', fromGroupId: 'top', toGroupId: 'top', index: 2 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'b', fromGroupId: 'top', toGroupId: 'top', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'x', fromGroupId: 'more', toGroupId: 'top', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'x', fromGroupId: 'more', toGroupId: 'top', index: 1 })).toBe(true);
  });

  it('refuses groups that are not reorderable, no-op moves and out-of-range indexes', () => {
    expect(canApplyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'top', toGroupId: 'static', index: 0 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'top', toGroupId: 'top', index: 1 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'top', toGroupId: 'top', index: 4 })).toBe(false);
    expect(canApplyNavMove(GROUPS, { itemId: 'a', fromGroupId: 'more', toGroupId: 'top', index: 2 })).toBe(false);
  });
});

describe('navMoveChoices', () => {
  it('offers up, down and the other reorderable groups', () => {
    const choices = navMoveChoices(GROUPS, 'b');
    expect(choices.up?.index).toBe(1);
    expect(choices.down?.index).toBe(3);
    expect(choices.toGroups).toEqual([{ itemId: 'b', fromGroupId: 'top', toGroupId: 'more', index: 1 }]);
  });

  it('offers no up for the entry under a fixed one, and nothing for a fixed entry', () => {
    expect(navMoveChoices(GROUPS, 'a').up).toBeNull();
    expect(isNavItemMovable(GROUPS, 'new')).toBe(false);
    expect(isNavItemMovable(GROUPS, 's')).toBe(false);
    expect(isNavItemMovable(GROUPS, 'x')).toBe(true);
  });
});

describe('dropIndexAt', () => {
  const rows = [{ top: 0, bottom: 30 }, { top: 30, bottom: 60 }];
  it('drops before the first row whose middle is below the pointer', () => {
    expect(dropIndexAt(rows, 5)).toBe(0);
    expect(dropIndexAt(rows, 20)).toBe(1);
    expect(dropIndexAt(rows, 50)).toBe(2);
    expect(dropIndexAt([], 10)).toBe(0);
  });
});
