import { describe, it, expect, beforeEach } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import type { SettingsCenterGroupDto } from '@tnzi/core/services/system'
import { filterSettingsGroups, visibleFieldsReset } from '../../../src/components/settings/settings-visibility'
import { settingsModuleKey, settingsModuleLabel } from '../../../src/components/settings/settings-module-label'
import { useAdminAppStore } from '../../../src/stores/useAdminAppStore'

const field = (key: string, over: Record<string, unknown> = {}) =>
  ({ key, label: key, type: 'String', isEncrypted: false, isReadOnly: false, isRequired: false, isOverridden: false, isSet: false, ...over }) as SettingsCenterGroupDto['fields'][number]

const group = (key: string, fields: SettingsCenterGroupDto['fields']): SettingsCenterGroupDto =>
  ({ key, moduleName: 'AI', displayName: key, order: 0, fields }) as SettingsCenterGroupDto

describe('filterSettingsGroups', () => {
  const groups = [
    group('ai', [field('Ai:TitleModel'), field('Ai:TitleMaxLength'), field('Ai:TitleMinLength')]),
    group('chat', [field('Chat:Sound')]),
  ]

  it('keeps everything without a config', () => {
    const out = filterSettingsGroups(groups, undefined)
    expect(out.map((e) => e.group)).toEqual(groups)
    expect(out.every((e) => !e.hasHiddenFields)).toBe(true)
  })

  it('hides fields by key, by group-qualified key (case-insensitive) and by predicate', () => {
    expect(filterSettingsGroups(groups, { hideSettings: ['Ai:TitleModel'] })[0].group.fields.map((f) => f.key))
      .toEqual(['Ai:TitleMaxLength', 'Ai:TitleMinLength'])
    expect(filterSettingsGroups(groups, { hideSettings: ['AI.ai:titlemodel'] })[0].group.fields).toHaveLength(2)
    const byFn = filterSettingsGroups(groups, { hideSettings: (f, g) => g.key === 'ai' && f.key.endsWith('Length') })
    expect(byFn[0].group.fields.map((f) => f.key)).toEqual(['Ai:TitleModel'])
    expect(byFn[0].hasHiddenFields).toBe(true)
  })

  it('does not change the groups it was given', () => {
    filterSettingsGroups(groups, { hideSettings: ['Ai:TitleModel'] })
    expect(groups[0].fields).toHaveLength(3)
  })

  it('drops a group with no field left, and whole groups by hideGroups', () => {
    expect(filterSettingsGroups(groups, { hideSettings: ['Chat:Sound'] }).map((e) => e.group.key)).toEqual(['ai'])
    expect(filterSettingsGroups(groups, { hideGroups: ['ai'] }).map((e) => e.group.key)).toEqual(['chat'])
  })

  it('visibleFieldsReset clears only the overridden fields it is given', () => {
    const g = group('ai', [field('A', { isOverridden: true }), field('B')])
    expect(visibleFieldsReset(g)).toEqual({ A: null })
  })
})

describe('settings module names', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('keys a module name under moduleNames, with non-alphanumerics as _', () => {
    expect(settingsModuleKey('System')).toBe('admin.modules.system.settings.moduleNames.System')
    expect(settingsModuleKey('Tnzi.Finance')).toBe('admin.modules.system.settings.moduleNames.Tnzi_Finance')
    expect(settingsModuleKey('admin.myapp.group')).toBe('admin.myapp.group')
  })

  it('uses a consumer translation, else the name itself', () => {
    const app = useAdminAppStore()
    app.extendLocaleMessages({ en: { admin: { modules: { system: { settings: { moduleNames: { Operations: 'Ops' } } } } } } })
    expect(settingsModuleLabel('Operations')).toBe('Ops')
    expect(settingsModuleLabel('Unknown Module')).toBe('Unknown Module')
  })
})
