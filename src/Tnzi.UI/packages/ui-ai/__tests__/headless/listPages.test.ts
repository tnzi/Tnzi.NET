import { afterEach, describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import { useInfiniteList } from '../../src/headless/useInfiniteList'
import { useListDetail, type ListDetailRouter } from '../../src/headless/useListDetail'

const flush = () => new Promise((resolve) => setTimeout(resolve, 0))

describe('useInfiniteList', () => {
  it('loads pages in order until there is no next cursor', async () => {
    const load = vi.fn(async (cursor: number | null) => ({ items: [cursor ?? 0], next: cursor === null ? 1 : cursor < 2 ? cursor + 1 : null }))
    const list = useInfiniteList<number, number>(load)
    await flush()
    expect(list.items.value).toEqual([0])
    await list.loadMore()
    await list.loadMore()
    expect(list.items.value).toEqual([0, 1, 2])
    expect(list.status.value).toBe('done')
    expect(list.pages.value).toBe(3)
    await list.loadMore()
    expect(load).toHaveBeenCalledTimes(3)
  })

  it('keeps one load at a time', async () => {
    let finish: (() => void) | undefined
    const load = vi.fn(() => new Promise<{ items: number[]; next: null }>((resolve) => (finish = () => resolve({ items: [1], next: null }))))
    const list = useInfiniteList(load)
    void list.loadMore()
    expect(load).toHaveBeenCalledTimes(1)
    finish!()
    await flush()
    expect(list.status.value).toBe('done')
  })

  it('says it failed and loads the same page again on retry', async () => {
    let fail = true
    const load = vi.fn(async (cursor: string | null) => {
      if (fail) throw new Error('offline')
      return { items: [cursor ?? 'first'], next: null }
    })
    const list = useInfiniteList(load)
    await flush()
    expect(list.status.value).toBe('error')
    fail = false
    await list.retry()
    expect(list.items.value).toEqual(['first'])
    expect(load).toHaveBeenLastCalledWith(null, expect.any(AbortSignal))
  })

  it('drops a late answer for the old query after a reset', async () => {
    const resolvers: ((value: { items: string[]; next: null }) => void)[] = []
    const load = vi.fn(() => new Promise<{ items: string[]; next: null }>((resolve) => resolvers.push(resolve)))
    const list = useInfiniteList(load)
    void list.reset()
    resolvers[1]!({ items: ['new'], next: null })
    resolvers[0]!({ items: ['old'], next: null })
    await flush()
    expect(list.items.value).toEqual(['new'])
  })
})

describe('useListDetail without a router', () => {
  afterEach(() => window.history.replaceState(null, '', '/'))

  it('opens by pushing ?item, and closes by going back when it opened here', async () => {
    window.history.replaceState(null, '', '/projects?tab=cards')
    const scope = effectScope()
    const detail = scope.run(() => useListDetail())!
    expect(detail.selectedId.value).toBeNull()
    detail.open('p1')
    expect(window.location.search).toBe('?tab=cards&item=p1')
    expect(detail.selectedId.value).toBe('p1')
    const back = vi.spyOn(window.history, 'back').mockImplementation(() => undefined)
    detail.close()
    expect(back).toHaveBeenCalled()
    back.mockRestore()
    scope.stop()
  })

  it('opened on the detail (a shared link), closes by replacing the address with the list', () => {
    window.history.replaceState(null, '', '/projects?item=p9')
    const scope = effectScope()
    const detail = scope.run(() => useListDetail())!
    expect(detail.selectedId.value).toBe('p9')
    const back = vi.spyOn(window.history, 'back')
    detail.close()
    expect(back).not.toHaveBeenCalled()
    expect(window.location.search).toBe('')
    expect(detail.selectedId.value).toBeNull()
    back.mockRestore()
    scope.stop()
  })
})

describe('useListDetail with a router', () => {
  function fakeRouter(query: Record<string, unknown>) {
    const currentRoute = ref({ query })
    const router: ListDetailRouter & { calls: string[] } = {
      calls: [],
      currentRoute,
      push: async (to) => {
        router.calls.push('push')
        currentRoute.value = { query: to.query }
      },
      replace: async (to) => {
        router.calls.push('replace')
        currentRoute.value = { query: to.query }
      },
      back: () => router.calls.push('back'),
    }
    return router
  }

  it('reads and writes the query of the current route, keeping the rest', async () => {
    const router = fakeRouter({ q: 'x' })
    const detail = useListDetail({ router, param: 'project' })
    detail.open('p1')
    await nextTick()
    expect(router.currentRoute.value.query).toEqual({ q: 'x', project: 'p1' })
    expect(detail.selectedId.value).toBe('p1')
    detail.close()
    expect(router.calls).toEqual(['push', 'back'])
  })

  it('replaces when the detail was the first page', async () => {
    const router = fakeRouter({ project: 'p2' })
    const detail = useListDetail({ router, param: 'project' })
    detail.close()
    await nextTick()
    expect(router.calls).toEqual(['replace'])
    expect(router.currentRoute.value.query).toEqual({})
  })
})
