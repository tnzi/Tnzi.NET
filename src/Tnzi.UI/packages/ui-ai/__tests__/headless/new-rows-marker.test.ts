import { afterEach, describe, expect, it, vi } from 'vitest';
import { effectScope, nextTick, ref } from 'vue';
import { firstMissedRowId, isPageAway, useNewRowsMarker, type NewRowsMarkerRow } from '../../src/headless/new-rows-marker';

const row = (id: string, role = 'assistant'): NewRowsMarkerRow => ({ id, role });

describe('firstMissedRowId', () => {
  const rows = [row('u1', 'user'), row('a1'), row('u2', 'user'), row('a2')];

  it('is the first row after the read one that is not the reader\'s own', () => {
    expect(firstMissedRowId(rows, 'a1')).toBe('a2');
    expect(firstMissedRowId(rows, 'u1')).toBe('a1');
  });

  it('is null with nothing missed, or a read row no longer there', () => {
    expect(firstMissedRowId(rows, 'a2')).toBeNull();
    expect(firstMissedRowId(rows, 'gone')).toBeNull();
    expect(firstMissedRowId([row('u1', 'user')], null)).toBeNull();
  });

  it('counts from the start when nothing was on screen', () => {
    expect(firstMissedRowId(rows, null)).toBe('a1');
  });
});

describe('useNewRowsMarker', () => {
  afterEach(() => vi.restoreAllMocks());

  function setup(enabled = true) {
    const rows = ref<NewRowsMarkerRow[]>([row('u1', 'user'), row('a1')]);
    const key = ref('t1');
    const text = ref('');
    const scope = effectScope();
    const marker = scope.run(() =>
      useNewRowsMarker({ rows: () => rows.value, key, typing: text, enabled: () => enabled }),
    )!;
    return { rows, key, text, marker, scope };
  }

  it('marks the first row that came while away, not the reader\'s own', () => {
    const { rows, marker } = setup();
    marker.leave();
    rows.value = [...rows.value, row('u2', 'user'), row('a2'), row('a3')];
    marker.arrive();
    expect(marker.markerRowId.value).toBe('a2');
  });

  it('draws nothing when only the reader\'s own rows came', () => {
    const { rows, marker } = setup();
    marker.leave();
    rows.value = [...rows.value, row('u2', 'user')];
    marker.arrive();
    expect(marker.markerRowId.value).toBeNull();
  });

  it('goes when the reader types, sends or the conversation changes', async () => {
    const { rows, text, key, marker } = setup();
    const show = () => {
      marker.leave();
      rows.value = [...rows.value, row(`a${rows.value.length}`)];
      marker.arrive();
    };
    show();
    expect(marker.markerRowId.value).not.toBeNull();
    text.value = 'h';
    await nextTick();
    expect(marker.markerRowId.value).toBeNull();

    show();
    marker.clear();
    expect(marker.markerRowId.value).toBeNull();

    show();
    key.value = 't2';
    await nextTick();
    expect(marker.markerRowId.value).toBeNull();
  });

  it('keeps the earlier read point when leaving again with the line drawn', () => {
    const { rows, marker } = setup();
    marker.leave();
    rows.value = [...rows.value, row('a2')];
    marker.arrive();
    marker.leave();
    rows.value = [...rows.value, row('a3')];
    marker.arrive();
    expect(marker.markerRowId.value).toBe('a2');
  });

  it('does nothing when off', () => {
    const { rows, marker } = setup(false);
    marker.leave();
    rows.value = [...rows.value, row('a2')];
    marker.arrive();
    expect(marker.markerRowId.value).toBeNull();
  });

  it('follows the page losing and getting focus', () => {
    const { rows, marker, scope } = setup();
    const hasFocus = vi.spyOn(document, 'hasFocus').mockReturnValue(false);
    window.dispatchEvent(new Event('blur'));
    rows.value = [...rows.value, row('a2')];
    hasFocus.mockReturnValue(true);
    window.dispatchEvent(new Event('focus'));
    expect(marker.markerRowId.value).toBe('a2');
    scope.stop();
  });

  it('isPageAway reads visibility and focus', () => {
    vi.spyOn(document, 'hasFocus').mockReturnValue(true);
    expect(isPageAway()).toBe(false);
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    expect(isPageAway()).toBe(true);
  });
});
