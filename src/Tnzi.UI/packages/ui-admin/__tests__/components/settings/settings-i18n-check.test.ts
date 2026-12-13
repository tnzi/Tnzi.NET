import { describe, it, expect, vi, beforeEach } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

// The active language: keys under `known.` are translated, nothing else is.
vi.mock('../../../src/i18n/translate', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../src/i18n/translate')>()
  return {
    ...actual,
    translatePageKey: (_ns: string, key: string) => (key.startsWith('known.') ? `T(${key})` : actual.humanise(key)),
    translateChromeKey: (key: string, fallback?: string) =>
      key === 'admin.crud.list' ? 'List'
        : key === 'admin.modules.system.settings.moduleNames.App' ? 'App'
          : (fallback ?? key),
  }
})
import {
  findUntranslatedSettings,
  resetUntranslatedSettingsReport,
  warnUntranslatedSettings,
} from '../../../src/components/settings/settings-i18n-check'

const group = (over: Record<string, unknown> = {}) => ({
  key: 'Blog',
  moduleName: 'App',
  displayName: 'Blog',
  i18nKey: 'known.blog',
  fields: [
    { key: 'PostsPerPage', label: 'Posts per page', i18nKey: 'known.postsPerPage', type: 'Int' },
  ],
  ...over,
}) as never

describe('settings i18n check', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    resetUntranslatedSettingsReport()
  })

  it('finds nothing when every label resolves', () => {
    expect(findUntranslatedSettings([group()])).toEqual([])
  })

  it('★ names a module whose name the language has no translation for, once', () => {
    const problems = findUntranslatedSettings([
      group({ moduleName: 'Operations' }),
      group({ key: 'Other', moduleName: 'Operations' }),
    ])
    expect(problems).toHaveLength(1)
    expect(problems[0]).toContain('admin.modules.system.settings.moduleNames.Operations')
  })

  it('names a group and a field without a key, and keys the language lacks', () => {
    const problems = findUntranslatedSettings([
      group({
        i18nKey: null,
        fields: [
          { key: 'A', label: 'Alpha', i18nKey: null },
          { key: 'B', label: 'Beta', i18nKey: 'admin.blog.settings.nope' },
        ],
      }),
    ])
    expect(problems).toHaveLength(3)
    expect(problems[0]).toContain('group "Blog" has no I18n key')
    expect(problems[1]).toContain('setting "Blog.A" has no I18n key')
    expect(problems[2]).toContain('"admin.blog.settings.nope"')
  })

  it('warns once per problem', () => {
    const warn = vi.fn()
    const groups = [group({ i18nKey: null })]
    warnUntranslatedSettings(groups, warn)
    warnUntranslatedSettings(groups, warn)
    expect(warn).toHaveBeenCalledTimes(1)
    expect(warn.mock.calls[0]![0]).toContain('[tnzi-admin] Settings center')
  })

  it('stays silent in a production build', () => {
    const before = process.env.NODE_ENV
    process.env.NODE_ENV = 'production'
    try {
      const warn = vi.fn()
      warnUntranslatedSettings([group({ i18nKey: null })], warn)
      expect(warn).not.toHaveBeenCalled()
    } finally {
      process.env.NODE_ENV = before
    }
  })
})
