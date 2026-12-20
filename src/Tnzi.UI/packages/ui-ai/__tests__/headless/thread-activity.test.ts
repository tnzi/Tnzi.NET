import { describe, expect, it } from 'vitest'
import { formatActivityTime } from '../../src/headless/relative-time'
import { lastActiveAt, threadActivityTooltip } from '../../src/headless/thread-activity'
import { en } from '../../src/locales/en'
import { zhCn } from '../../src/locales/zh-cn'

/* Mid-June, local time, so a week either way stays in the same year whatever the time zone. */
const NOW = new Date(2026, 5, 15, 12, 0, 0).getTime()
const MIN = 60_000
const DAY = 86_400_000

describe('formatActivityTime', () => {
  it.each([
    [5 * MIN, '5 minutes ago'],
    [3 * 60 * MIN, '3 hours ago'],
    [DAY, 'yesterday'],
    [3 * DAY, '3 days ago'],
    [6 * DAY + 23 * 60 * MIN, '7 days ago'],
  ])('reads relative within a week: %i ms ago is "%s"', (ms, words) => {
    expect(formatActivityTime(NOW - ms, NOW, 'en-US')).toBe(words)
  })

  it('reads as month and day from a week on, in the same year', () => {
    expect(formatActivityTime(NOW - 7 * DAY, NOW, 'en-US')).toBe('Jun 8')
    expect(formatActivityTime(new Date(2026, 0, 3, 9), NOW, 'en-US')).toBe('Jan 3')
    expect(formatActivityTime(new Date(2026, 0, 3, 9), NOW, 'zh-CN')).toBe('1月3日')
  })

  it('adds the year for another year', () => {
    expect(formatActivityTime(new Date(2025, 11, 3, 9), NOW, 'en-US')).toBe('Dec 3, 2025')
    expect(formatActivityTime(new Date(2025, 11, 3, 9), NOW, 'zh-CN')).toBe('2025年12月3日')
  })

  it('is empty for an invalid date', () => {
    expect(formatActivityTime('not a date', NOW, 'en-US')).toBe('')
  })
})

describe('threadActivityTooltip', () => {
  const at = new Date(NOW - 5 * MIN).toISOString()

  it('says when it was last active, then the origin on a second line', () => {
    expect(threadActivityTooltip({ updatedAt: at }, { now: NOW, messages: en, origin: 'Email' })).toBe('Last active 5 minutes ago\nEmail')
    expect(threadActivityTooltip({ updatedAt: at }, { now: NOW, messages: zhCn })).toBe('最后活动：5分钟前')
  })

  it('falls back to the last user message, then creation', () => {
    expect(lastActiveAt({ userMessageAt: at, createdAt: 'x' })).toBe(at)
    expect(lastActiveAt({ createdAt: at })).toBe(at)
    expect(lastActiveAt({})).toBeNull()
  })

  it('shows only the origin without a time, and nothing without either', () => {
    expect(threadActivityTooltip({}, { now: NOW, messages: en, origin: 'Email' })).toBe('Email')
    expect(threadActivityTooltip({ updatedAt: 'bad' }, { now: NOW, messages: en, origin: '  ' })).toBe('')
  })
})
