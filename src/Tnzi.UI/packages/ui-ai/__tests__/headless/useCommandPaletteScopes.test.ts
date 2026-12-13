/**
 * Scopes of `useCommandPalette`: the choices offered on an empty query (the
 * groups, then the page's scopes), chips that narrow every row (OR within a
 * kind, AND across kinds), sources told the chips, and chips dropped on close.
 */
import { describe, it, expect, vi } from 'vitest'
import { ref } from 'vue'
import {
  useCommandPalette,
  defaultScopeMatcher,
  type CommandAction,
  type CommandScope,
  type CommandSource,
} from '../../src/headless/useCommandPalette'

const action = (id: string, label: string, extra: Partial<CommandAction> = {}): CommandAction => ({ id, label, run: vi.fn(), ...extra })

const makeActions = (): CommandAction[] => [
  action('new-chat', 'New chat'),
  action('c-alpha', 'Alpha plan', { category: 'Chats', scopeIds: ['p1'] }),
  action('c-beta', 'Beta notes', { category: 'Chats', scopeIds: ['p2'] }),
  action('f-alpha', 'alpha.md', { category: 'Files', scopeIds: ['p1'] }),
  action('f-gamma', 'gamma.md', { category: 'Files', scopeIds: ['p3'] }),
]

const projects: CommandScope[] = [
  { id: 'p1', label: 'Project One', icon: 'lucide:folder' },
  { id: 'p2', label: 'Project Two' },
]

function setup(extra: Partial<Parameters<typeof useCommandPalette>[0]> = {}) {
  const palette = useCommandPalette({
    actions: ref(makeActions()),
    scopes: ref(projects),
    categoryOrder: ref(['Files', 'Chats']),
    ...extra,
  })
  palette.show()
  return palette
}

const ids = (list: readonly CommandAction[]) => list.map((a) => a.id)

describe('useCommandPalette scopes', () => {
  it('offers the groups in section order, then the page scopes', () => {
    const palette = setup()
    expect(palette.scopeChoices.value.map((c) => c.key)).toEqual(['group:Files', 'group:Chats', 'scope:p1', 'scope:p2'])
    expect(palette.scopeChoices.value[2]).toEqual({ key: 'scope:p1', kind: 'scope', id: 'p1', label: 'Project One', icon: 'lucide:folder' })
  })

  it('offers no groups with groupScopes false', () => {
    const palette = setup({ groupScopes: ref(false) })
    expect(palette.scopeChoices.value.map((c) => c.kind)).toEqual(['scope', 'scope'])
  })

  it('opens the picker only on an empty query with something to choose', () => {
    const palette = setup()
    palette.query.value = 'al'
    expect(palette.openScopePicker()).toBe(false)
    expect(palette.scopePickerOpen.value).toBe(false)
    palette.query.value = ''
    expect(palette.openScopePicker()).toBe(true)
    expect(palette.scopePickerOpen.value).toBe(true)

    const bare = useCommandPalette({ actions: ref([action('a', 'A')]) })
    bare.show()
    expect(bare.openScopePicker()).toBe(false)
  })

  it('walks the picker with the arrows and picks with activate, leaving the query alone', async () => {
    const palette = setup()
    palette.openScopePicker()
    palette.moveDown()
    palette.moveDown()
    expect(palette.scopeHighlightedIndex.value).toBe(2)
    palette.moveUp()
    expect(palette.scopeHighlightedIndex.value).toBe(1)
    await palette.activate()
    expect(palette.scopePickerOpen.value).toBe(false)
    expect(palette.open.value).toBe(true)
    expect(palette.activeScopes.value.map((c) => c.key)).toEqual(['group:Chats'])
    expect(palette.query.value).toBe('')
    expect(ids(palette.results.value)).toEqual(['c-alpha', 'c-beta'])
  })

  it('filters the picker by what is typed into scopeQuery', () => {
    const palette = setup()
    palette.openScopePicker()
    palette.scopeQuery.value = 'two'
    expect(palette.scopeResults.value.map((c) => c.key)).toEqual(['scope:p2'])
    expect(palette.query.value).toBe('')
    expect(palette.pickScope()).toBe(true)
    expect(palette.scopeQuery.value).toBe('')
    expect(ids(palette.results.value)).toEqual(['c-beta'])
  })

  it('backs out of the picker choosing nothing', () => {
    const palette = setup()
    palette.openScopePicker()
    palette.closeScopePicker()
    expect(palette.scopePickerOpen.value).toBe(false)
    expect(palette.activeScopes.value).toEqual([])
    expect(palette.open.value).toBe(true)
  })

  it('ORs within a kind and ANDs across kinds, on an empty query and under one', () => {
    const palette = setup()
    const pick = (key: string) => {
      palette.openScopePicker()
      palette.pickScope(palette.scopeResults.value.findIndex((c) => c.key === key))
    }
    pick('scope:p1')
    pick('scope:p2')
    expect(ids(palette.results.value).sort()).toEqual(['c-alpha', 'c-beta', 'f-alpha'])
    pick('group:Files')
    expect(ids(palette.results.value)).toEqual(['f-alpha'])
    pick('group:Chats')
    expect(ids(palette.results.value)).toEqual(['f-alpha', 'c-alpha', 'c-beta'])
    palette.query.value = 'alpha'
    expect(ids(palette.results.value).sort()).toEqual(['c-alpha', 'f-alpha'])
  })

  it('does not offer a chosen scope again', () => {
    const palette = setup()
    palette.openScopePicker()
    palette.pickScope(0)
    expect(palette.scopeChoices.value.map((c) => c.key)).not.toContain('group:Files')
  })

  it('removes chips by key and the last one by removeLastScope', () => {
    const palette = setup()
    palette.openScopePicker()
    palette.pickScope(0)
    palette.openScopePicker()
    palette.pickScope(1)
    expect(palette.activeScopes.value.map((c) => c.key)).toEqual(['group:Files', 'scope:p1'])
    expect(palette.removeLastScope()).toBe(true)
    expect(palette.activeScopes.value.map((c) => c.key)).toEqual(['group:Files'])
    palette.removeScope('group:Files')
    expect(palette.activeScopes.value).toEqual([])
    expect(palette.removeLastScope()).toBe(false)
    expect(palette.results.value).toHaveLength(5)
  })

  it('drops the chips and the picker on close, and starts without any', () => {
    const palette = setup()
    palette.openScopePicker()
    palette.pickScope(0)
    palette.openScopePicker()
    palette.hide()
    expect(palette.activeScopes.value).toEqual([])
    expect(palette.scopePickerOpen.value).toBe(false)
    palette.show()
    expect(palette.activeScopes.value).toEqual([])
    expect(palette.results.value).toHaveLength(5)
  })

  it('filters pinned and recent rows too', () => {
    localStorage.setItem('scopes-recent', JSON.stringify(['c-beta']))
    const pinned = ref({ label: 'Needs you', actions: [action('c-alpha', 'Alpha plan', { category: 'Chats', scopeIds: ['p1'] })] })
    const palette = setup({ pinned, recentStorageKey: 'scopes-recent' })
    expect(palette.sections.value.map((s) => s.kind)).toEqual(['pinned', 'recent', undefined, undefined])
    palette.openScopePicker()
    palette.pickScope(palette.scopeResults.value.findIndex((c) => c.key === 'scope:p2'))
    expect(palette.sections.value.map((s) => s.kind ?? s.category)).toEqual(['recent'])
    expect(ids(palette.results.value)).toEqual(['c-beta'])
    localStorage.clear()
  })

  it('uses a scopeMatcher in place of scopeIds', () => {
    const palette = setup({ scopeMatcher: (a, scope) => a.label.toLowerCase().includes(scope.id === 'p2' ? 'gamma' : 'zzz') })
    palette.openScopePicker()
    palette.pickScope(palette.scopeResults.value.findIndex((c) => c.key === 'scope:p2'))
    expect(ids(palette.results.value)).toEqual(['f-gamma'])
  })

  it('defaultScopeMatcher reads scopeIds', () => {
    expect(defaultScopeMatcher(action('a', 'A', { scopeIds: ['x'] }), { id: 'x', label: 'X' })).toBe(true)
    expect(defaultScopeMatcher(action('a', 'A'), { id: 'x', label: 'X' })).toBe(false)
  })

  it('tells sources the chips, asks again when they change, and filters their results by group only', async () => {
    vi.useFakeTimers()
    const search = vi.fn(async (_q: string, _s: AbortSignal) => [
      action('r1', 'alpha remote', { category: 'Chats' }),
      action('r2', 'alpha web'),
    ])
    const source: CommandSource = { id: 'remote', category: 'Web', search, debounce: 0 }
    const palette = setup({ sources: ref([source]) })
    expect(palette.scopeChoices.value.map((c) => c.key)).toContain('group:Web')
    palette.openScopePicker()
    palette.pickScope(palette.scopeResults.value.findIndex((c) => c.key === 'scope:p1'))
    palette.query.value = 'alpha'
    await vi.advanceTimersByTimeAsync(0)
    expect(search).toHaveBeenLastCalledWith('alpha', expect.any(AbortSignal), { scopes: [projects[0]], groups: [] })
    /* Page scopes are the source's to apply: its results stay. */
    expect(ids(palette.results.value)).toEqual(['f-alpha', 'c-alpha', 'r1', 'r2'])

    palette.removeLastScope()
    palette.query.value = ''
    palette.openScopePicker()
    palette.pickScope(palette.scopeResults.value.findIndex((c) => c.key === 'group:Web'))
    palette.query.value = 'alpha'
    await vi.advanceTimersByTimeAsync(0)
    expect(search).toHaveBeenLastCalledWith('alpha', expect.any(AbortSignal), { scopes: [], groups: ['Web'] })
    expect(ids(palette.results.value)).toEqual(['r2'])
    vi.useRealTimers()
  })
})
