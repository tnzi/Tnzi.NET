import { describe, expect, it } from 'vitest';
import { navAutoFoldCount, navAutoFoldGain } from '../../src/headless/nav-auto-fold';

const pitch = 33;
const need = 28 + 3 * pitch;

describe('navAutoFoldGain', () => {
  it('gives a pitch per folded entry, less the More row it adds', () => {
    expect(navAutoFoldGain(0, pitch, false)).toBe(0);
    expect(navAutoFoldGain(1, pitch, true)).toBe(pitch);
    expect(navAutoFoldGain(1, pitch, false)).toBe(0);
    expect(navAutoFoldGain(3, pitch, false)).toBe(2 * pitch);
  });
});

describe('navAutoFoldCount', () => {
  const base = { folded: 0, need, pitch, foldable: 5, moreDrawn: true };

  it('folds nothing when the list has its room', () => {
    expect(navAutoFoldCount({ ...base, room: need })).toBe(0);
    expect(navAutoFoldCount({ ...base, room: need + 200 })).toBe(0);
  });

  it('folds the fewest entries that give the list its room', () => {
    expect(navAutoFoldCount({ ...base, room: need - 1 })).toBe(1);
    expect(navAutoFoldCount({ ...base, room: need - pitch })).toBe(1);
    expect(navAutoFoldCount({ ...base, room: need - pitch - 1 })).toBe(2);
  });

  it('counts the More row folding brings when More was not drawn', () => {
    expect(navAutoFoldCount({ ...base, moreDrawn: false, room: need - 1 })).toBe(2);
  });

  it('folds every foldable entry when even that is not enough', () => {
    expect(navAutoFoldCount({ ...base, room: 0, need: 500 })).toBe(5);
  });

  it('folds nothing when folding all gives no room', () => {
    expect(navAutoFoldCount({ ...base, foldable: 1, moreDrawn: false, room: 0 })).toBe(0);
    expect(navAutoFoldCount({ ...base, foldable: 0, room: 0 })).toBe(0);
  });

  it('reads the room through what is folded now, so the answer holds still', () => {
    const first = navAutoFoldCount({ ...base, room: need - pitch - 1 });
    const roomAfter = need - pitch - 1 + navAutoFoldGain(first, pitch, true);
    expect(navAutoFoldCount({ ...base, folded: first, room: roomAfter })).toBe(first);
  });

  it('unfolds as the room grows back', () => {
    const folded = 2;
    expect(navAutoFoldCount({ ...base, folded, room: need })).toBe(2);
    expect(navAutoFoldCount({ ...base, folded, room: need + pitch })).toBe(1);
    expect(navAutoFoldCount({ ...base, folded, room: need + 2 * pitch })).toBe(0);
  });

  it('folds nothing on a pitch of zero or a non-finite room', () => {
    expect(navAutoFoldCount({ ...base, pitch: 0, room: 0 })).toBe(0);
    expect(navAutoFoldCount({ ...base, room: Number.NaN })).toBe(0);
  });
});
