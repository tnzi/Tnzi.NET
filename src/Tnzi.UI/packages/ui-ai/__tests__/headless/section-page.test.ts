import { afterEach, describe, expect, it, vi } from 'vitest'
import { effectScope, ref } from 'vue'
import { groupSections, hasSectionBadge, useSectionAddress, type SectionAddressRouter } from '../../src/headless/section-page'
import { useQueryDialog } from '../../src/headless/useQueryDialog'
import { formatNavCount, readCollapsedGroups, summarizeNavBadges, writeCollapsedGroups } from '../../src/headless/nav-group-summary'
import { STATUS_KINDS, isStatusKind, statusTone, statusUrgency } from '../../src/components/controls/status'

function fakeRouter(path: string, query: Record<string, unknown> = {}) {
  const current = ref({ path, query })
  const record = (to: { path?: string; query: Record<string, never> }) => {
    current.value = { path: to.path ?? current.value.path, query: { ...to.query } }
    return Promise.resolve()
  }
  const router = {
    currentRoute: current,
    push: vi.fn(record),
    replace: vi.fn(record),
  }
  return router as typeof router & SectionAddressRouter
}

describe('groupSections', () => {
  it('puts ungrouped sections first and merges a group even when its sections are apart', () => {
    const groups = groupSections(
      [
        { id: 'a', label: 'A', group: 'work' },
        { id: 'b', label: 'B' },
        { id: 'c', label: 'C', group: 'setup' },
        { id: 'd', label: 'D', group: 'work' },
      ],
      { work: 'Work' },
    )
    expect(groups.map((g) => [g.key, g.label, g.sections.map((s) => s.id)])).toEqual([
      ['', '', ['b']],
      ['work', 'Work', ['a', 'd']],
      ['setup', '', ['c']],
    ])
  })

  it('leaves out an empty leading group', () => {
    expect(groupSections([{ id: 'a', label: 'A', group: 'g' }]).map((g) => g.key)).toEqual(['g'])
  })

  it('shows a badge only when there is something in it', () => {
    expect(hasSectionBadge({ id: 'a', label: 'A', badge: 0 })).toBe(false)
    expect(hasSectionBadge({ id: 'a', label: 'A', badge: '' })).toBe(false)
    expect(hasSectionBadge({ id: 'a', label: 'A' })).toBe(false)
    expect(hasSectionBadge({ id: 'a', label: 'A', badge: 3 })).toBe(true)
    expect(hasSectionBadge({ id: 'a', label: 'A', badge: 'New' })).toBe(true)
  })
})

describe('useSectionAddress', () => {
  const ids = () => ['activity', 'pending', 'database']

  it('reads the query parameter, and falls back to the first section for none or an unknown one', () => {
    const router = fakeRouter('/projects/42', { section: 'database' })
    const active = useSectionAddress({ router, sections: ids })
    expect(active.value).toBe('database')
    router.currentRoute.value = { path: '/projects/42', query: { section: 'nope' } }
    expect(active.value).toBe('activity')
    router.currentRoute.value = { path: '/projects/42', query: {} }
    expect(active.value).toBe('activity')
  })

  it('pushes the section, drops a section detail, keeps the rest, and leaves the first section out of the address', () => {
    const router = fakeRouter('/projects/42', { mode: 'dark', item: 'x1' })
    const active = useSectionAddress({ router, sections: ids })
    active.value = 'pending'
    expect(router.push).toHaveBeenLastCalledWith({ query: { mode: 'dark', section: 'pending' } })
    active.value = 'activity'
    expect(router.push).toHaveBeenLastCalledWith({ query: { mode: 'dark' } })
    active.value = 'activity'
    active.value = 'unknown'
    expect(router.push).toHaveBeenCalledTimes(2)
  })

  it('replaces instead when asked', () => {
    const router = fakeRouter('/p', {})
    const active = useSectionAddress({ router, sections: ids, history: 'replace', param: 'tab' })
    active.value = 'database'
    expect(router.replace).toHaveBeenCalledWith({ query: { tab: 'database' } })
    expect(router.push).not.toHaveBeenCalled()
  })

  it('keeps the section as the path segment after a base path', () => {
    const router = fakeRouter('/projects/42/database', {})
    const active = useSectionAddress({ router, sections: ids, basePath: () => '/projects/42' })
    expect(active.value).toBe('database')
    active.value = 'pending'
    expect(router.push).toHaveBeenLastCalledWith({ path: '/projects/42/pending', query: {} })
    active.value = 'activity'
    expect(router.push).toHaveBeenLastCalledWith({ path: '/projects/42', query: {} })
    router.currentRoute.value = { path: '/projects/42/database/extra', query: {} }
    expect(active.value).toBe('activity')
  })
})

describe('useQueryDialog', () => {
  afterEach(() => window.history.replaceState(null, '', '/'))

  it('opens by pushing the parameter, and closes through the model by going back', () => {
    window.history.replaceState(null, '', '/files?view=grid')
    const scope = effectScope()
    const dialog = scope.run(() => useQueryDialog({ param: 'file' }))!
    expect(dialog.isOpen.value).toBe(false)
    dialog.open('f1')
    expect(window.location.search).toBe('?view=grid&file=f1')
    expect(dialog.value.value).toBe('f1')
    expect(dialog.isOpen.value).toBe(true)
    const back = vi.spyOn(window.history, 'back').mockImplementation(() => undefined)
    dialog.isOpen.value = false
    expect(back).toHaveBeenCalled()
    back.mockRestore()
    scope.stop()
  })

  it('opened from a shared link, closes by replacing the address', () => {
    window.history.replaceState(null, '', '/automations?run=r7')
    const scope = effectScope()
    const dialog = scope.run(() => useQueryDialog({ param: 'run' }))!
    expect(dialog.isOpen.value).toBe(true)
    dialog.close()
    expect(window.location.search).toBe('')
    expect(dialog.isOpen.value).toBe(false)
    scope.stop()
  })

  it('setting the model true does nothing (opening needs an id)', () => {
    window.history.replaceState(null, '', '/files')
    const scope = effectScope()
    const dialog = scope.run(() => useQueryDialog({ param: 'file' }))!
    dialog.isOpen.value = true
    expect(window.location.search).toBe('')
    scope.stop()
  })

  it('refuses an empty parameter name', () => {
    expect(() => useQueryDialog({ param: '' })).toThrow(/param/)
  })
})

describe('summarizeNavBadges', () => {
  it('adds the counts up, in the most urgent tone', () => {
    expect(summarizeNavBadges([{ badge: 2 }, { badge: '3', badgeTone: 'warning' }, { badge: 1, badgeTone: 'danger' }, {}])).toEqual({
      count: 6,
      tone: 'danger',
    })
    expect(summarizeNavBadges([{ badge: 4, badgeTone: 'warning' }, { badge: 1 }])).toEqual({ count: 5, tone: 'warning' })
  })

  it('is a dot when a badge is not a number, and quiet with no tone', () => {
    expect(summarizeNavBadges([{ badge: 'New' }, { badge: 2 }])).toEqual({ count: null, tone: undefined })
  })

  it('is nothing when no item has a badge (0 and empty count as none)', () => {
    expect(summarizeNavBadges([{}, { badge: 0 }, { badge: '' }])).toBeNull()
  })

  it('shows 99+ past 99', () => {
    expect(formatNavCount(99)).toBe('99')
    expect(formatNavCount(100)).toBe('99+')
  })
})

describe('collapsed groups in storage', () => {
  afterEach(() => localStorage.clear())

  it('round-trips the map and ignores what is not a boolean', () => {
    writeCollapsedGroups('k', { apps: true, projects: false })
    expect(readCollapsedGroups('k')).toEqual({ apps: true, projects: false })
    localStorage.setItem('k', JSON.stringify({ apps: 'yes', x: true }))
    expect(readCollapsedGroups('k')).toEqual({ x: true })
  })

  it('gives an empty map for no key, nothing stored, or broken JSON', () => {
    expect(readCollapsedGroups(null)).toEqual({})
    expect(readCollapsedGroups('missing')).toEqual({})
    localStorage.setItem('bad', '{')
    expect(readCollapsedGroups('bad')).toEqual({})
    localStorage.setItem('arr', '[1]')
    expect(readCollapsedGroups('arr')).toEqual({})
  })

  it('writes nothing without a key', () => {
    writeCollapsedGroups(null, { a: true })
    expect(localStorage.length).toBe(0)
  })
})

describe('the status vocabulary', () => {
  it('gives every status its tone', () => {
    expect(Object.fromEntries(STATUS_KINDS.map((s) => [s, statusTone(s)]))).toEqual({
      pending: 'neutral',
      running: 'info',
      success: 'success',
      attention: 'warning',
      failed: 'danger',
      ended: 'neutral',
    })
  })

  it('orders urgency failed > attention > running > pending > success > ended', () => {
    const order = [...STATUS_KINDS].sort((a, b) => statusUrgency(b) - statusUrgency(a))
    expect(order).toEqual(['failed', 'attention', 'running', 'pending', 'success', 'ended'])
  })

  it('tells a status word from anything else', () => {
    expect(isStatusKind('failed')).toBe(true)
    expect(isStatusKind('error')).toBe(false)
    expect(isStatusKind(3)).toBe(false)
  })
})
