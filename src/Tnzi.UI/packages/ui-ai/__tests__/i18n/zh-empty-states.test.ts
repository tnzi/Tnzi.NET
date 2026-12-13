/**
 * Empty states in Chinese are a phrase, not a sentence: no full stop
 * (「暂无会话记录」, 「没有匹配的设置」), the way the shorter ones already read.
 */
import { describe, expect, it } from 'vitest'
import { zhCn } from '../../src/locales/zh-cn'

const EMPTY_STATES: ReadonlyArray<readonly [string, string]> = [
  ['recents', 'emptyActive'],
  ['recents', 'emptyArchived'],
  ['settings', 'noResults'],
  ['securitySettings', 'noSessions'],
  ['usageSettings', 'noLimits'],
  ['palette', 'noResults'],
  ['approvals', 'planEmpty'],
  ['tasks', 'reportPending'],
  ['tasks', 'listEmpty'],
  ['tasks', 'noneRunning'],
]

describe('zh-CN empty states', () => {
  it.each(EMPTY_STATES)('%s.%s has no full stop', (section, key) => {
    const value = (zhCn as unknown as Record<string, Record<string, unknown>>)[section]?.[key]
    expect(typeof value).toBe('string')
    expect(value as string).not.toMatch(/[。.]$/)
  })
})
