import { describe, expect, it, vi } from 'vitest'
import { formatFullDateTime, formatRelativeTime } from '../../src/headless/relative-time'

const NOW = new Date('2026-11-28T10:00:00Z').getTime()
const ago = (ms: number) => new Date(NOW - ms)

describe('formatRelativeTime', () => {
  it.each([
    [20_000, 'now'],
    [5 * 60_000, '5 minutes ago'],
    [3 * 3_600_000, '3 hours ago'],
    [24 * 3_600_000, 'yesterday'],
    [5 * 86_400_000, '5 days ago'],
    [14 * 86_400_000, '2 weeks ago'],
    [90 * 86_400_000, '3 months ago'],
    [400 * 86_400_000, 'last year'],
  ])('%i ms ago reads "%s"', (ms, words) => {
    expect(formatRelativeTime(ago(ms), NOW, 'en')).toBe(words)
  })

  it('speaks the interface language', () => {
    expect(formatRelativeTime(ago(5 * 86_400_000), NOW, 'zh-CN')).toBe('5天前')
  })

  it('builds one formatter per language, however many times it formats', () => {
    const built = vi.spyOn(Intl, 'RelativeTimeFormat')
    const full = vi.spyOn(Intl, 'DateTimeFormat')
    for (let i = 0; i < 20; i += 1) {
      formatRelativeTime(ago(i * 3_600_000), NOW, 'fr')
      formatFullDateTime(ago(i * 3_600_000), 'fr')
    }
    expect(formatRelativeTime(ago(5 * 86_400_000), NOW, 'fr')).toBe('il y a 5 jours')
    expect(built).toHaveBeenCalledTimes(1)
    expect(full).toHaveBeenCalledTimes(1)
    built.mockRestore()
    full.mockRestore()
  })

  it('is empty for a date it cannot read', () => {
    expect(formatRelativeTime('not a date', NOW, 'en')).toBe('')
  })
})

describe('formatFullDateTime', () => {
  it('writes the long date and the time in the interface language', () => {
    const value = new Date(2026, 10, 23, 10, 27)
    expect(formatFullDateTime(value, 'zh-CN')).toBe('2026年11月23日 10:27')
    expect(formatFullDateTime(value, 'en-US')).toMatch(/^November 23, 2026(,| at) 10:27\s?AM$/)
  })
})
