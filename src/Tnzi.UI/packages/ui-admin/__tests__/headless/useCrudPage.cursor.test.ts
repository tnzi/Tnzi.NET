import { describe, it, expect, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { useCrudPage, type CrudPageQuery } from '../../src/headless/useCrudPage'

interface Row {
  id: string
}

/** 5 rows, cursor = id of the last row sent. */
function cursorFetch() {
  const rows: Row[] = Array.from({ length: 5 }, (_, i) => ({ id: String(i + 1) }))
  return vi.fn(async (q: CrudPageQuery) => {
    const after = q.cursor ? Number(q.cursor) : 0
    const items = rows.filter((r) => Number(r.id) > after).slice(0, q.pageSize)
    const last = items.at(-1)
    return { items, nextCursor: last && Number(last.id) < rows.length ? last.id : null }
  })
}

function makeCrud(fetchData = cursorFetch()) {
  const crud = useCrudPage<Row, string>({
    pageId: 'cursor-test',
    columns: [{ key: 'id', title: 'ID' }],
    rowKey: (r) => r.id,
    paging: 'cursor',
    initialPageSize: 2,
    fetchData,
    retryFetch: 0,
  })
  return { crud, fetchData }
}

describe('useCrudPage cursor paging', () => {
  it('publishes the paging mode and whether a next page exists', async () => {
    const { crud, fetchData } = makeCrud()
    await crud.refresh()
    expect(crud.paging).toBe('cursor')
    expect(fetchData.mock.calls.every((c) => c[0].cursor === undefined)).toBe(true)
    expect(crud.items.value.map((r) => r.id)).toEqual(['1', '2'])
    expect(crud.hasNextPage!.value).toBe(true)
  })

  it('pages forward with the cursor and back with the ones seen', async () => {
    const { crud, fetchData } = makeCrud()
    await crud.refresh()
    crud.setPage(2)
    await flushPromises()
    expect(fetchData.mock.calls.at(-1)![0]).toMatchObject({ cursor: '2', pageIndex: 2 })
    crud.setPage(3)
    await flushPromises()
    expect(crud.items.value.map((r) => r.id)).toEqual(['5'])
    expect(crud.hasNextPage!.value).toBe(false)
    crud.setPage(1)
    await flushPromises()
    expect(fetchData.mock.calls.at(-1)![0].cursor).toBeUndefined()
  })

  it('a new search starts again from the first page', async () => {
    const { crud, fetchData } = makeCrud()
    await crud.refresh()
    crud.setPage(2)
    await flushPromises()
    crud.setSearch('x')
    await crud.refresh()
    expect(crud.query.value.pageIndex).toBe(1)
    expect(fetchData.mock.calls.at(-1)![0]).toMatchObject({ searchText: 'x' })
    expect(fetchData.mock.calls.at(-1)![0].cursor).toBeUndefined()
  })

  it('stays in offset mode by default', async () => {
    const crud = useCrudPage<Row, string>({
      pageId: 'offset-test',
      columns: [],
      rowKey: (r) => r.id,
      fetchData: async () => ({ items: [], totalCount: 0, pageIndex: 1, pageSize: 20, totalPages: 0, hasPreviousPage: false, hasNextPage: false }),
    })
    expect(crud.paging).toBe('offset')
  })
})
