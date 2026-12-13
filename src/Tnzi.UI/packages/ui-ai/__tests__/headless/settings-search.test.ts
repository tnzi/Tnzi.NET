import { describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { createSettingsCommandSource, searchSettings, type SettingsIndexEntry } from '../../src/headless/settings-search'
import { useCommandPalette } from '../../src/headless/useCommandPalette'

const sections = [
  { id: 'usage', label: '用量' },
  { id: 'account', label: 'Account' },
  { id: 'mail', label: 'Mail' },
]

const index: SettingsIndexEntry[] = [
  { anchor: 'weekly', section: 'usage', title: '每周用量', altTitles: ['Weekly usage'], synonyms: ['额度', 'quota', 'limit'], path: ['限制'] },
  { anchor: 'session', section: 'usage', title: '五小时用量', altTitles: ['Session usage'], synonyms: ['额度', 'quota'] },
  { anchor: 'name', section: 'account', title: 'Display name', description: 'The name others see, also on usage reports' },
  { anchor: 'ai-replies', section: 'mail', title: 'AI replies', synonyms: ['assistant'] },
  { anchor: 'signature', section: 'mail', title: 'Signature', description: 'Added under every mail' },
  { anchor: 'quota-alerts', section: 'account', title: 'Quota alerts' },
]

const anchors = (query: string) => searchSettings(index, query, { sections }).map((r) => r.entry.anchor)

describe('searchSettings', () => {
  it('finds settings by a synonym in either language', () => {
    expect(anchors('额度')).toEqual(['weekly', 'session'])
    expect(anchors('quota')).toEqual(['quota-alerts', 'weekly', 'session'])
  })

  it('ranks the title before a synonym, the section name and the description', () => {
    const results = searchSettings(index, 'usage', { sections })
    expect(results.map((r) => [r.entry.anchor, r.field, r.kind])).toEqual([
      ['weekly', 'title', 'prefix'],
      ['session', 'title', 'prefix'],
      ['name', 'description', 'prefix'],
    ])
    expect(anchors('用量')).toEqual(['weekly', 'session'])
    expect(searchSettings(index, '用量', { sections })[0]!.kind).toBe('substring')
    expect(searchSettings(index, 'mail', { sections }).map((r) => [r.entry.anchor, r.field])).toEqual([
      ['ai-replies', 'section'],
      ['signature', 'section'],
    ])
  })

  it('within a field, exact before prefix before substring', () => {
    const list: SettingsIndexEntry[] = [
      { anchor: 'c', section: 's', title: 'Autosave' },
      { anchor: 'b', section: 's', title: 'Save drafts' },
      { anchor: 'a', section: 's', title: 'Save' },
    ]
    expect(searchSettings(list, 'save').map((r) => [r.entry.anchor, r.kind])).toEqual([
      ['a', 'exact'],
      ['b', 'prefix'],
      ['c', 'substring'],
    ])
  })

  it('needs a whole word for a Latin word under three letters, not for Chinese', () => {
    expect(anchors('ai')).toEqual(['ai-replies'])
    expect(anchors('五')).toEqual(['session'])
  })

  it('needs every word, ranks by the weakest, and keeps 50 at most', () => {
    expect(anchors('weekly quota')).toEqual(['weekly'])
    expect(anchors('weekly nothing')).toEqual([])
    expect(anchors('')).toEqual([])
    const many = Array.from({ length: 80 }, (_, i): SettingsIndexEntry => ({ anchor: `r${i}`, section: 's', title: `Row ${i}` }))
    expect(searchSettings(many, 'row')).toHaveLength(50)
    expect(searchSettings(many, 'row', { limit: 3 }).map((r) => r.entry.anchor)).toEqual(['r0', 'r1', 'r2'])
  })

  it('marks the words found in the title', () => {
    expect(searchSettings(index, 'display')[0]!.titleRanges).toEqual([{ start: 0, end: 7 }])
  })
})

describe('createSettingsCommandSource', () => {
  it('lists the settings found as palette rows that lead to them', async () => {
    const onSelect = vi.fn()
    const source = createSettingsCommandSource(index, { onSelect, sections, category: 'Settings' })
    const rows = await source.search('quota', new AbortController().signal)
    expect(rows.map((r) => r.label)).toEqual(['Quota alerts', '每周用量', '五小时用量'])
    expect(rows[1]!.description).toBe('用量 › 限制')
    expect(rows[1]!.id).toBe('settings:usage:weekly')
    await rows[1]!.run()
    expect(onSelect).toHaveBeenCalledWith(index[0])
    expect(source.debounce).toBe(0)
  })

  it('works as a source of the palette, reading the index each time when given a function', async () => {
    vi.useFakeTimers()
    const onSelect = vi.fn()
    const list = ref<SettingsIndexEntry[]>([])
    const palette = useCommandPalette({
      actions: ref([]),
      sources: ref([createSettingsCommandSource(() => list.value, { onSelect, sections, category: 'Settings' })]),
    })
    list.value = index
    palette.show()
    palette.query.value = '额度'
    await vi.advanceTimersByTimeAsync(1)
    expect(palette.sections.value.map((s) => s.category)).toEqual(['Settings'])
    expect(palette.results.value.map((r) => r.label)).toEqual(['每周用量', '五小时用量'])
    await palette.activate()
    expect(onSelect).toHaveBeenCalledWith(index[0])
    vi.useRealTimers()
  })
})
