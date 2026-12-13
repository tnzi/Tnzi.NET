import { describe, it, expect, vi } from 'vitest';
import { DataQueryController } from '../../src/headless/data-query';
import type { CursorPage } from '../../src/headless/data-query';

interface Row {
  id: string;
}

/** A server of 7 rows, 3 per page, whose cursor is the id of the last row sent. */
function cursorServer() {
  const rows: Row[] = Array.from({ length: 7 }, (_, i) => ({ id: String(i + 1) }));
  return vi.fn(async (query: Record<string, unknown>): Promise<CursorPage<Row>> => {
    const size = Number(query.pageSize);
    const after = typeof query.cursor === 'string' ? Number(query.cursor) : 0;
    const items = rows.filter((r) => Number(r.id) > after).slice(0, size);
    const last = items[items.length - 1];
    const more = last !== undefined && Number(last.id) < rows.length;
    return { items, nextCursor: more ? last.id : null };
  });
}

function controller(fetchFn = cursorServer()) {
  const query = new DataQueryController<Row>({ fetchFn, paging: 'cursor', pagination: { initialPageSize: 3 } });
  return { query, fetchFn };
}

const ids = (rows: Row[]) => rows.map((r) => r.id);

describe('DataQueryController cursor paging', () => {
  it('asks for page 1 without a cursor and records the next one', async () => {
    const { query, fetchFn } = controller();
    await query.fetch();
    expect(fetchFn.mock.calls[0]![0]).toEqual({ pageSize: 3 });
    expect(ids(query.items)).toEqual(['1', '2', '3']);
    expect(query.nextCursor).toBe('3');
    expect(query.hasNextPage).toBe(true);
    expect(query.hasPrevPage).toBe(false);
  });

  it('walks forward with each cursor and back with the cursors it has seen', async () => {
    const { query, fetchFn } = controller();
    await query.fetch();
    await query.nextPage();
    expect(fetchFn.mock.calls[1]![0]).toMatchObject({ cursor: '3' });
    expect(ids(query.items)).toEqual(['4', '5', '6']);
    await query.nextPage();
    expect(ids(query.items)).toEqual(['7']);
    expect(query.hasNextPage).toBe(false);
    expect(query.pagination.pageIndex).toBe(3);

    await query.nextPage();
    expect(fetchFn).toHaveBeenCalledTimes(3);

    await query.prevPage();
    expect(fetchFn.mock.calls[3]![0]).toMatchObject({ cursor: '3' });
    expect(ids(query.items)).toEqual(['4', '5', '6']);
    await query.changePage(1);
    expect(fetchFn.mock.calls[4]![0]).toEqual({ pageSize: 3 });
  });

  it('ignores a page whose cursor is not known yet', async () => {
    const { query, fetchFn } = controller();
    await query.fetch();
    await query.changePage(3);
    expect(fetchFn).toHaveBeenCalledTimes(1);
    expect(query.pagination.pageIndex).toBe(1);
  });

  it('starts over on a filter, a sort or a page size', async () => {
    const { query, fetchFn } = controller();
    await query.fetch();
    await query.nextPage();
    await query.applyFilter({ level: 'error' });
    expect(query.pagination.pageIndex).toBe(1);
    expect(fetchFn.mock.calls[2]![0]).toEqual({ pageSize: 3, level: 'error' });

    await query.nextPage();
    await query.changeSort('id');
    expect(query.pagination.pageIndex).toBe(1);
    expect(fetchFn.mock.calls[4]![0]).not.toHaveProperty('cursor');

    await query.nextPage();
    await query.changePageSize(5);
    expect(fetchFn.mock.calls[6]![0]).toMatchObject({ pageSize: 5 });
    expect(fetchFn.mock.calls[6]![0]).not.toHaveProperty('cursor');
  });

  it('restart() drops the cursors without fetching', async () => {
    const { query, fetchFn } = controller();
    await query.fetch();
    await query.nextPage();
    query.restart();
    expect(query.pagination.pageIndex).toBe(1);
    expect(query.nextCursor).toBeNull();
    expect(fetchFn).toHaveBeenCalledTimes(2);
  });

  it('sends the cursor under cursorParam and hands it to buildQuery', async () => {
    const fetchFn = cursorServer();
    const query = new DataQueryController<Row>({
      fetchFn: (q) => fetchFn({ ...q, cursor: q.after }),
      paging: 'cursor',
      cursorParam: 'after',
      pagination: { initialPageSize: 3 },
    });
    await query.fetch();
    await query.nextPage();
    expect(fetchFn.mock.calls[1]![0]).toMatchObject({ after: '3' });

    const built = vi.fn((ctx: { cursor: string | null }) => ({ from: ctx.cursor }));
    const custom = new DataQueryController<Row>({
      fetchFn: async () => ({ items: [{ id: 'a' }], nextCursor: 'n1' }),
      paging: 'cursor',
      buildQuery: built,
    });
    await custom.fetch();
    await custom.nextPage();
    expect(built.mock.calls.map((c) => c[0].cursor)).toEqual([null, 'n1']);
  });

  it('reads the envelope, keeps a total when one is sent, and treats an empty cursor as the end', async () => {
    const query = new DataQueryController<Row>({
      fetchFn: async () => ({ succeeded: true, success: true, code: 200, data: { items: [{ id: '1' }], nextCursor: '', totalCount: 41 } }) as never,
      paging: 'cursor',
    });
    await query.fetch();
    expect(query.isSuccess).toBe(true);
    expect(query.nextCursor).toBeNull();
    expect(query.hasNextPage).toBe(false);
    expect(query.pagination.totalCount).toBe(41);
  });

  it('leaves offset paging as it was', async () => {
    const fetchFn = vi.fn(async () => ({ items: [{ id: '1' }], totalCount: 30, pageIndex: 1, pageSize: 10, totalPages: 3, hasPreviousPage: false, hasNextPage: true }));
    const query = new DataQueryController<Row>({ fetchFn, pagination: { initialPageSize: 10 } });
    await query.fetch();
    expect(query.paging).toBe('offset');
    expect(query.nextCursor).toBeNull();
    expect(query.hasNextPage).toBe(true);
    await query.nextPage();
    expect(fetchFn.mock.calls[1]![0]).toMatchObject({ pageIndex: 2, pageSize: 10 });
  });
});
