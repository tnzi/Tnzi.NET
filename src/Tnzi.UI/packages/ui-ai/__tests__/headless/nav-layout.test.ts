import { describe, expect, it } from 'vitest';
import { arrangeNavLayout, deleteNavLayoutGroup, putNavLayoutGroup, readNavLayout, unfoldNavLayout, type ChatNavLayout } from '../../src/headless/nav-layout';

const entries = ['a', 'b', 'c', 'd', 'e'].map((id) => ({ id }));
const ids = (list: readonly { id: string }[]) => list.map((e) => e.id);
const work = { id: 'work', label: 'Work', icon: 'lucide:briefcase', items: ['c', 'gone'] };
const empty = { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: [] };

describe('arrangeNavLayout', () => {
  it('keeps everything in the top run without a layout', () => {
    const arranged = arrangeNavLayout(entries, null);
    expect(ids(arranged.main)).toEqual(['a', 'b', 'c', 'd', 'e']);
    expect(arranged.groups).toEqual([]);
    expect(arranged.more).toEqual([]);
    expect(arranged.hidden).toEqual([]);
  });

  it('places each entry where it is listed first, unlisted ones at the end of the top run', () => {
    const arranged = arrangeNavLayout(entries, {
      main: ['b'],
      groups: [work, empty],
      more: ['d', 'c'],
      hidden: ['e', 'b'],
    });
    expect(ids(arranged.main)).toEqual(['b', 'a']);
    expect(arranged.groups.map((g) => [g.group.id, ids(g.items)])).toEqual([['work', ['c']], ['empty', []]]);
    expect(ids(arranged.more)).toEqual(['d']);
    expect(ids(arranged.hidden)).toEqual(['e']);
  });

  it('returns the entries themselves, not copies', () => {
    expect(arrangeNavLayout(entries, { hidden: ['a'] }).hidden[0]).toBe(entries[0]);
  });
});

describe('readNavLayout', () => {
  const navIds = { main: 'top', more: 'more', hidden: 'hidden', skip: ['new'] };

  it('reads each part back, the person’s groups in the nav’s order with their name and icon', () => {
    const nav = [
      { id: 'top', items: [{ id: 'new' }, { id: 'a' }] },
      { id: 'empty', items: [] },
      { id: 'work', items: [{ id: 'c' }, { id: 'b' }] },
      { id: 'more', items: [{ id: 'd' }] },
      { id: 'hidden', items: [{ id: 'e' }] },
    ];
    expect(readNavLayout(nav, navIds, [work, empty])).toEqual({
      main: ['a'],
      groups: [
        { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: [] },
        { id: 'work', label: 'Work', icon: 'lucide:briefcase', items: ['c', 'b'] },
      ],
      more: ['d'],
      hidden: ['e'],
    });
  });

  it('lists every part, empty when the nav lacks it', () => {
    expect(readNavLayout([], navIds, [])).toEqual({ main: [], groups: [], more: [], hidden: [] });
  });
});

describe('deleteNavLayoutGroup', () => {
  it('drops the group and puts its entries at the end of More', () => {
    const layout: ChatNavLayout = { main: ['a'], groups: [work, empty], more: ['d'] };
    expect(deleteNavLayoutGroup(layout, 'work')).toEqual({ main: ['a'], groups: [empty], more: ['d', 'c', 'gone'] });
    expect(layout.groups).toHaveLength(2);
  });

  it('leaves the layout as it is for an unknown group', () => {
    const layout: ChatNavLayout = { main: ['a'] };
    expect(deleteNavLayoutGroup(layout, 'nope')).toBe(layout);
  });
});

describe('putNavLayoutGroup', () => {
  it('adds a new group at the end, taking its entries from wherever they were', () => {
    const layout: ChatNavLayout = { main: ['a', 'b'], groups: [work], more: ['d'], hidden: ['e'] };
    const next = putNavLayoutGroup(layout, { id: 'new', label: 'New', icon: 'lucide:star', items: ['b', 'c', 'e'] });
    expect(next.main).toEqual(['a']);
    expect(next.groups!.map((g) => [g.id, g.items])).toEqual([['work', ['gone']], ['new', ['b', 'c', 'e']]]);
    expect(next.hidden).toEqual([]);
    expect(next.more).toEqual(['d']);
  });

  it('renames an existing group and keeps its entries', () => {
    const next = putNavLayoutGroup({ groups: [work] }, { id: 'work', label: 'Job', icon: 'lucide:hammer', items: [] });
    expect(next.groups).toEqual([{ id: 'work', label: 'Job', icon: 'lucide:hammer', items: ['c', 'gone'] }]);
  });
});

describe('unfoldNavLayout', () => {
  const layout: ChatNavLayout = { main: ['home'], more: ['b', 'c', 'x'], groups: [], hidden: [] };

  it('puts the auto-folded entries back at the end of the top run, in order', () => {
    expect(unfoldNavLayout(layout, ['b', 'c'])).toEqual({ main: ['home', 'b', 'c'], more: ['x'], groups: [], hidden: [] });
  });

  it('leaves the moved entry where it was put', () => {
    expect(unfoldNavLayout(layout, ['b', 'c'], 'c')).toEqual({ main: ['home', 'b'], more: ['c', 'x'], groups: [], hidden: [] });
  });

  it('leaves an auto-folded entry moved out of More where it went', () => {
    const moved: ChatNavLayout = { main: ['c', 'home'], more: ['b', 'x'], groups: [], hidden: [] };
    expect(unfoldNavLayout(moved, ['b', 'c'], 'c')).toEqual({ main: ['c', 'home', 'b'], more: ['x'], groups: [], hidden: [] });
  });

  it('returns the layout itself when nothing is folded', () => {
    expect(unfoldNavLayout(layout, [])).toBe(layout);
  });
});
