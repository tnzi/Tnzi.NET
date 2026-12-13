import { describe, it, expect, vi, afterEach } from 'vitest'
import { ref } from 'vue'
import { useCommandPalette, type CommandAction } from '../../src/headless/useCommandPalette'

const makeActions = (): CommandAction[] => [
  { id: 'new-chat', label: 'New Chat', category: 'chat', keywords: ['create', 'start'], run: vi.fn() },
  { id: 'open-settings', label: 'Open Settings', category: 'app', keywords: ['preferences'], run: vi.fn() },
  { id: 'toggle-theme', label: 'Toggle Theme', category: 'app', keywords: ['dark', 'light'], run: vi.fn() },
  { id: 'switch-scenario', label: 'Switch Scenario', category: 'scenario', run: vi.fn() },
]

describe('useCommandPalette', () => {
  afterEach(() => vi.restoreAllMocks())

  it('starts closed', () => {
    const actions = ref(makeActions())
    const { open } = useCommandPalette({ actions })
    expect(open.value).toBe(false)
  })

  it('opens and closes via methods', () => {
    const actions = ref(makeActions())
    const { open, show, hide } = useCommandPalette({ actions })
    show()
    expect(open.value).toBe(true)
    hide()
    expect(open.value).toBe(false)
  })

  it('toggle flips open state', () => {
    const actions = ref(makeActions())
    const { open, toggle } = useCommandPalette({ actions })
    toggle()
    expect(open.value).toBe(true)
    toggle()
    expect(open.value).toBe(false)
  })

  it('empty query returns all actions', () => {
    const actions = ref(makeActions())
    const { results } = useCommandPalette({ actions })
    expect(results.value.length).toBe(4)
  })

  it('filters by label substring case-insensitively', () => {
    const actions = ref(makeActions())
    const { query, results } = useCommandPalette({ actions })
    query.value = 'CHAT'
    expect(results.value.length).toBe(1)
    expect(results.value[0]?.id).toBe('new-chat')
  })

  it('matches against keywords', () => {
    const actions = ref(makeActions())
    const { query, results } = useCommandPalette({ actions })
    query.value = 'preferences'
    expect(results.value.length).toBe(1)
    expect(results.value[0]?.id).toBe('open-settings')
  })

  it('matches against category', () => {
    const actions = ref(makeActions())
    const { query, results } = useCommandPalette({ actions })
    query.value = 'scenario'
    expect(results.value.some((a) => a.id === 'switch-scenario')).toBe(true)
  })

  it('truncates results to maxResults', () => {
    const many: CommandAction[] = Array.from({ length: 100 }, (_, i) => ({
      id: `action-${i}`,
      label: `Action ${i}`,
      run: vi.fn(),
    }))
    const actions = ref(many)
    const { results } = useCommandPalette({ actions, maxResults: 10 })
    expect(results.value.length).toBe(10)
  })

  it('highlightedIndex starts at 0 and clamps within results', () => {
    const actions = ref(makeActions())
    const { highlightedIndex, moveDown, moveUp } = useCommandPalette({ actions })
    expect(highlightedIndex.value).toBe(0)
    moveDown()
    expect(highlightedIndex.value).toBe(1)
    moveDown()
    moveDown()
    moveDown()
    expect(highlightedIndex.value).toBe(3)
    moveUp()
    expect(highlightedIndex.value).toBe(2)
  })

  it('query change resets highlightedIndex to 0', () => {
    const actions = ref(makeActions())
    const { query, highlightedIndex, moveDown } = useCommandPalette({ actions })
    moveDown()
    moveDown()
    expect(highlightedIndex.value).toBe(2)
    query.value = 'theme'
    expect(highlightedIndex.value).toBe(0)
  })

  it('activate runs the highlighted action and closes palette', async () => {
    const actions = ref(makeActions())
    const runSpy = actions.value[0]!.run as ReturnType<typeof vi.fn>
    const { open, show, activate } = useCommandPalette({ actions })
    show()
    await activate()
    expect(runSpy).toHaveBeenCalledOnce()
    expect(open.value).toBe(false)
  })

  it('activate on empty results is a no-op', async () => {
    const actions = ref(makeActions())
    const { query, show, activate, open } = useCommandPalette({ actions })
    show()
    query.value = 'zzzzz' // no matches
    await activate()
    expect(open.value).toBe(true)
  })

  it('opening the palette resets query and index', () => {
    const actions = ref(makeActions())
    const { query, highlightedIndex, show, hide, moveDown } = useCommandPalette({ actions })
    show()
    query.value = 'theme'
    moveDown()
    hide()
    show()
    expect(query.value).toBe('')
    expect(highlightedIndex.value).toBe(0)
  })
})

describe('useCommandPalette ranking', () => {
  const a = (id: string, label: string, extra: Partial<CommandAction> = {}): CommandAction => ({ id, label, run: vi.fn(), ...extra })

  it('lists a label starting with the word before a description that holds it', () => {
    const actions = ref([
      a('clone', 'Clone repository', { description: 'Make a git copy of a repository' }),
      a('hub', 'GitHub sync'),
      a('status', 'Git status'),
    ])
    const { query, results } = useCommandPalette({ actions })
    query.value = 'git'
    expect(results.value.map((x) => x.id)).toEqual(['status', 'hub', 'clone'])
  })

  it('puts the more recently used of two equal matches first, else keeps the given order', () => {
    const now = Date.now()
    const actions = ref([
      a('old', 'Deploy site', { lastUsedAt: now - 40 * 86_400_000 }),
      a('fresh', 'Deploy site', { lastUsedAt: new Date(now - 60_000).toISOString() }),
      a('never', 'Deploy site'),
    ])
    const { query, results } = useCommandPalette({ actions })
    query.value = 'deploy'
    expect(results.value.map((x) => x.id)).toEqual(['fresh', 'old', 'never'])
  })

  it('finds a name of five letters or more typed with one letter wrong, after the exact matches', () => {
    const actions = ref([a('n', 'Notifications'), a('s', 'Settings')])
    const { query, results } = useCommandPalette({ actions })
    query.value = 'setitngs'
    expect(results.value.map((x) => x.id)).toEqual(['s'])
    query.value = 'set'
    expect(results.value.map((x) => x.id)).toEqual(['s'])
  })

  it('scores tier first, label over evidence second', async () => {
    const { scoreCommand, matchCommand } = await import('../../src/headless/useCommandPalette')
    expect(matchCommand(a('x', 'New chat'), 'new chat')).toEqual({ tier: 0, onLabel: true })
    expect(matchCommand(a('x', 'Open', { keywords: ['preferences'] }), 'preferences')).toEqual({ tier: 2, onLabel: false })
    expect(matchCommand(a('x', 'Open'), 'zzz')).toBeNull()
    expect(scoreCommand(a('x', 'Git'), 'git')).toBeGreaterThan(scoreCommand(a('y', 'Open', { description: 'git' }), 'git'))
  })
})

describe('useCommandPalette pinned group and frozen listing', () => {
  const a = (id: string, label: string, extra: Partial<CommandAction> = {}): CommandAction => ({ id, label, run: vi.fn(), ...extra })

  it('leads an empty search with the pinned group (6 at most, numbered), then recent, then the rest', () => {
    localStorage.setItem('cmdk-test', JSON.stringify(['c3']))
    const actions = ref([a('c1', 'Chat 1'), a('c2', 'Chat 2'), a('c3', 'Chat 3')])
    const needs = Array.from({ length: 8 }, (_, i) => a(`s${i}`, `Session ${i}`))
    const pinned = ref({ label: 'Needs you', actions: needs })
    const p = useCommandPalette({ actions, pinned, recentStorageKey: 'cmdk-test', recentLabel: ref('Recent') })
    p.show()
    expect(p.sections.value.map((s) => [s.kind, s.category])).toEqual([
      ['pinned', 'Needs you'],
      ['recent', 'Recent'],
      [undefined, ''],
    ])
    expect(p.sections.value[0]!.items.map((i) => i.number)).toEqual([1, 2, 3, 4, 5, 6])
    expect(p.results.value[0]!.id).toBe('s0')
    expect(p.pinnedCount.value).toBe(6)
    localStorage.clear()
  })

  it('keeps rows and order while open; listed rows refresh, new ones join the end of their section', () => {
    const actions = ref([a('c1', 'Chat 1')])
    const pinned = ref({ label: 'Needs you', actions: [a('s1', 'One', { icon: 'i:wait' }), a('s2', 'Two', { icon: 'i:wait' })] })
    const p = useCommandPalette({ actions, pinned })
    p.show()
    p.moveDown()
    expect(p.highlightedIndex.value).toBe(1)
    /* A poll: s2 changed state and moved first, a new one arrived, s1 left. */
    pinned.value = { label: 'Needs you', actions: [a('s2', 'Two', { icon: 'i:done' }), a('s3', 'Three'), a('s1', 'One', { icon: 'i:wait' })] }
    actions.value = [a('c1', 'Chat 1'), a('c9', 'Chat 9')]
    expect(p.results.value.map((x) => x.id)).toEqual(['s1', 's2', 's3', 'c1', 'c9'])
    expect(p.results.value[1]!.icon).toBe('i:done')
    expect(p.sections.value[0]!.items.map((i) => i.number)).toEqual([1, 2, 3])
    expect(p.highlightedIndex.value).toBe(1)
    /* Typing retakes it. */
    p.query.value = 'chat'
    expect(p.results.value.map((x) => x.id)).toEqual(['c1', 'c9'])
    p.query.value = ''
    expect(p.results.value.map((x) => x.id)).toEqual(['s2', 's3', 's1', 'c1', 'c9'])
  })

  it('retakes on a scope change and on refresh, and fills an empty listing when data arrives', () => {
    const actions = ref<CommandAction[]>([])
    const scope = ref('a')
    const p = useCommandPalette({ actions, scope })
    p.show()
    expect(p.results.value).toEqual([])
    actions.value = [a('x', 'X')]
    expect(p.results.value.map((x) => x.id)).toEqual(['x'])
    actions.value = [a('y', 'Y'), a('x', 'X')]
    expect(p.results.value.map((x) => x.id)).toEqual(['x', 'y'])
    scope.value = 'b'
    expect(p.results.value.map((x) => x.id)).toEqual(['y', 'x'])
    actions.value = [a('x', 'X'), a('y', 'Y')]
    p.refresh()
    expect(p.results.value.map((x) => x.id)).toEqual(['x', 'y'])
  })

  it('an empty search takes in what arrives after opening, and the highlighted row stays highlighted', () => {
    const actions = ref<CommandAction[]>([a('new', 'New chat', { category: 'Actions' })])
    const pinned = ref({ label: 'Needs you', actions: [a('s1', 'One')] })
    const p = useCommandPalette({ actions, pinned, categoryOrder: ref(['Chats', 'Actions']) })
    p.show()
    expect(p.results.value.map((x) => x.id)).toEqual(['s1', 'new'])
    p.moveDown()
    expect(p.results.value[p.highlightedIndex.value]!.id).toBe('new')
    /* The page's lists load: a pinned item and a section that sorts before the listed one. */
    pinned.value = { label: 'Needs you', actions: [a('s0', 'Zero'), a('s1', 'One')] }
    actions.value = [a('c1', 'Chat 1', { category: 'Chats' }), a('new', 'New chat', { category: 'Actions' })]
    expect(p.results.value.map((x) => x.id)).toEqual(['s1', 's0', 'new', 'c1'])
    expect(p.results.value[p.highlightedIndex.value]!.id).toBe('new')
    /* Not highlighted by hand: the top row stays the top row. */
    p.hide()
    p.show()
    expect(p.highlightedIndex.value).toBe(0)
    const top = p.results.value[0]!.id
    actions.value = [...actions.value, a('c2', 'Chat 2', { category: 'Chats' })]
    expect(p.results.value[0]!.id).toBe(top)
    expect(p.highlightedIndex.value).toBe(0)
  })

  it('the pinned group keeps its limit when items arrive, and a listed row that left the data stays (even read only after)', () => {
    const needs = (n: number) => Array.from({ length: n }, (_, i) => a(`s${i}`, `Session ${i}`))
    const pinned = ref({ label: 'Needs you', actions: needs(6) })
    const p = useCommandPalette({ actions: ref([]), pinned })
    p.show()
    pinned.value = { label: 'Needs you', actions: [a('late', 'Late'), ...needs(6)] }
    expect(p.sections.value[0]!.items.map((i) => i.action.id)).toEqual(['s0', 's1', 's2', 's3', 's4', 's5'])
  })

  it('a source asked on an empty search (minQueryLength 0) adds its rows as it answers; the highlight stays', async () => {
    vi.useFakeTimers()
    try {
      let answer: (rows: CommandAction[]) => void = () => {}
      const search = vi.fn((_q: string) => new Promise<readonly CommandAction[]>((r) => (answer = r)))
      const p = useCommandPalette({
        actions: ref([a('new', 'New chat'), a('settings', 'Settings')]),
        sources: ref([{ id: 'recent-files', category: 'Files', minQueryLength: 0, debounce: 0, search }]),
        categoryOrder: ref(['Files', '']),
      })
      p.show()
      await vi.advanceTimersByTimeAsync(0)
      expect(search).toHaveBeenCalledWith('', expect.any(AbortSignal), expect.anything())
      p.moveDown()
      expect(p.results.value.map((x) => x.id)).toEqual(['new', 'settings'])
      answer([a('f1', 'notes.md'), a('new', 'New chat')])
      await vi.advanceTimersByTimeAsync(0)
      /* The Files section sorts first but joins after what was listed; a duplicate is not listed twice. */
      expect(p.results.value.map((x) => x.id)).toEqual(['new', 'settings', 'f1'])
      expect(p.results.value[p.highlightedIndex.value]!.id).toBe('settings')
      /* Typing then clearing retakes the listing, the source's rows still in it. */
      p.query.value = 'x'
      p.query.value = ''
      expect([...p.results.value.map((x) => x.id)].sort()).toEqual(['f1', 'new', 'settings'])
      expect(p.highlightedIndex.value).toBe(0)
    } finally {
      vi.useRealTimers()
    }
  })

  it('under a query, rows that newly match join the end; listed ones stay', () => {
    const actions = ref([a('a', 'Alpha one')])
    const p = useCommandPalette({ actions })
    p.show()
    p.query.value = 'alpha'
    actions.value = [a('b', 'Alpha'), a('a', 'Alpha one')]
    expect(p.results.value.map((x) => x.id)).toEqual(['a', 'b'])
  })

  it('activatePinned runs the numbered row', async () => {
    const run = vi.fn()
    const pinned = ref({ label: 'Needs you', actions: [a('s1', 'One'), a('s2', 'Two', { run })] })
    const p = useCommandPalette({ actions: ref([]), pinned })
    p.show()
    expect(await p.activatePinned(2)).toBe(true)
    expect(run).toHaveBeenCalledOnce()
    expect(p.open.value).toBe(false)
    p.show()
    expect(await p.activatePinned(5)).toBe(false)
  })
})

describe('useCommandPalette createFromQuery', () => {
  const a = (id: string, label: string, extra: Partial<CommandAction> = {}): CommandAction => ({ id, label, run: vi.fn(), ...extra })

  it('with no match, Enter alone does not create; picking the row does, with the query', async () => {
    const create = vi.fn()
    const createFromQuery = ref((q: string) => ({ label: `New session: ${q}`, run: create }))
    const p = useCommandPalette({ actions: ref([a('x', 'Settings')]), createFromQuery })
    p.show()
    expect(p.createIndex.value).toBe(-1)
    p.query.value = '修登录页'
    expect(p.results.value.map((r) => r.label)).toEqual(['New session: 修登录页'])
    expect(p.highlightedIndex.value).toBe(-1)
    await p.activate()
    expect(create).not.toHaveBeenCalled()
    expect(p.open.value).toBe(true)
    p.moveDown()
    expect(p.highlightedIndex.value).toBe(0)
    await p.activate()
    expect(create).toHaveBeenCalledWith('修登录页')
  })

  it('with a match, it is the last row and Enter opens the match', async () => {
    const create = vi.fn()
    const open = vi.fn()
    const p = useCommandPalette({
      actions: ref([a('x', 'Fix login page', { run: open })]),
      createFromQuery: ref((q: string) => ({ label: `New: ${q}`, run: create })),
    })
    p.show()
    p.query.value = 'Fix login page'
    expect(p.results.value.map((r) => r.id)).toEqual(['x', '__tnzi_create_from_query__'])
    expect(p.sections.value.at(-1)!.kind).toBe('create')
    await p.activate()
    expect(open).toHaveBeenCalledOnce()
    expect(create).not.toHaveBeenCalled()
  })

  it('a pointer passing over the row is not a pick; the page can change the row by the query', async () => {
    const create = vi.fn()
    const p = useCommandPalette({
      actions: ref([]),
      createFromQuery: ref((q: string) =>
        /github\.com\/.+\/issues\/\d+/.test(q) ? { id: 'from-issue', label: 'New session from this issue', run: create } : null,
      ),
    })
    p.show()
    p.query.value = 'plain words'
    expect(p.results.value).toEqual([])
    p.query.value = 'https://github.com/o/r/issues/12'
    expect(p.results.value.map((r) => r.id)).toEqual(['from-issue'])
    p.moveTo(0, { explicit: false })
    await p.activate()
    expect(create).not.toHaveBeenCalled()
    p.moveTo(0)
    await p.activate()
    expect(create).toHaveBeenCalledWith('https://github.com/o/r/issues/12')
  })
})
