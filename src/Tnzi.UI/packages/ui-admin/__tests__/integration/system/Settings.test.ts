import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { NPopconfirm } from 'naive-ui'
import type { SettingsCenterGroupDto } from '@tnzi/core/services/system'
import type { AdminSettingsConfig } from '../../../src/plugin/settings-config'

const getDefinitions = vi.fn()
const saveGroup = vi.fn()
const resetGroup = vi.fn()
// Parameters.vue (the lazy "advanced" section) consumes bridge.settings.* - the
// mock must stay complete so activating that section never throws.
const settingsFetch = vi.fn(async () => ({ items: [], totalCount: 0, pageIndex: 1, pageSize: 20 }))

vi.mock('../../../src/plugin/client', () => ({
  useAdminClient: () => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() }),
}))
vi.mock('../../../src/services/bridges/system-bridge', () => ({
  createSystemBridge: () => ({
    settingsCenter: { getDefinitions, saveGroup, resetGroup },
    settings: {
      fetch: settingsFetch,
      create: vi.fn(),
      update: vi.fn(),
      delete: vi.fn(),
    },
    accessLogs: { fetch: vi.fn() },
    scheduledJobs: { fetch: vi.fn(), trigger: vi.fn() },
  }),
}))

// Imports of mocked-module consumers must come AFTER the vi.mock calls so the
// factories see initialised spies (same ordering as AgentDetail.test.ts).
import TSettingsPage from '../../../src/components/settings/TSettingsPage.vue'
import TDetailLayout from '../../../src/components/detail/TDetailLayout.vue'
import { ADMIN_SETTINGS_CONFIG_KEY } from '../../../src/plugin/settings-config'
import { useAdminRouteStore } from '../../../src/stores/useAdminRouteStore'
import { useAdminAppStore } from '../../../src/stores/useAdminAppStore'
import { useAdminAuthStore } from '../../../src/stores/useAdminAuthStore'

const demoGroup: SettingsCenterGroupDto = {
  key: 'system-general',
  moduleName: 'System',
  displayName: 'General',
  i18nKey: null,
  description: null,
  icon: 'mdi:web',
  order: 0,
  isBuiltIn: true,
  fields: [
    {
      key: 'System:SiteName', label: 'Site Name', i18nKey: null, description: null, type: 'String',
      isEncrypted: false, isReadOnly: false, isRequired: false, min: null, max: null, options: null,
      value: 'Tnzi.NET', defaultValue: 'Tnzi.NET', isOverridden: false, isSet: false,
    },
    {
      key: 'System:BoolFlag', label: 'Bool Flag', i18nKey: null, description: null, type: 'Boolean',
      isEncrypted: false, isReadOnly: false, isRequired: false, min: null, max: null, options: null,
      value: 'false', defaultValue: 'false', isOverridden: false, isSet: false,
    },
  ],
}

const clone = <T>(v: T): T => structuredClone(v)

// Minimal complete field DTO factory for the search/subsection/duration cases.
function makeField(
  over: Partial<SettingsCenterGroupDto['fields'][number]> & { key: string; label: string },
): SettingsCenterGroupDto['fields'][number] {
  return {
    key: over.key, label: over.label, i18nKey: null, description: null, type: 'String',
    isEncrypted: false, isReadOnly: false, isRequired: false, min: null, max: null, options: null,
    subsection: null, value: null, defaultValue: null, isOverridden: false, isSet: false, ...over,
  }
}

const budgetGroup: SettingsCenterGroupDto = {
  key: 'ai-budget', moduleName: 'AI', displayName: 'Budget', i18nKey: null, description: null,
  icon: null, order: 1,
  fields: [makeField({ key: 'AI:Budget:CacheTtl', label: 'Cache TTL' })],
}

const retryGroup: SettingsCenterGroupDto = {
  key: 'ai-retry', moduleName: 'AI', displayName: 'Retry', i18nKey: null, description: null,
  icon: null, order: 2,
  fields: [
    makeField({ key: 'AI:Retry:BaseDelay', label: 'Base Delay', type: 'Duration', value: '00:00:05' }),
    makeField({ key: 'AI:Retry:MaxJitter', label: 'Max Jitter', type: 'Duration', subsection: 'Backoff' }),
  ],
}

function findButton(wrapper: ReturnType<typeof mount>, label: string) {
  return wrapper.findAll('button').find((b) => b.text() === label)
}

describe('Settings page (TSettingsPage integration)', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    getDefinitions.mockReset()
    saveGroup.mockReset()
    resetGroup.mockReset()
    getDefinitions.mockResolvedValue([clone(demoGroup)])
    // Echo the saved overrides back as the server would: changed keys become
    // overridden with the new value.
    saveGroup.mockImplementation(async (_groupKey: string, changed: Record<string, string | null>) => ({
      ...clone(demoGroup),
      fields: demoGroup.fields.map((f) =>
        f.key in changed
          ? { ...clone(f), value: changed[f.key], isOverridden: true, isSet: true }
          : clone(f),
      ),
    }))
    resetGroup.mockResolvedValue(clone(demoGroup))
  })

  it('loads definitions on mount and renders the group nav + fields', async () => {
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    expect(getDefinitions).toHaveBeenCalledTimes(1)
    // Group label in the left nav / active panel title.
    expect(wrapper.text()).toContain('General')
    // First schema group auto-activates and renders its fields.
    expect(wrapper.text()).toContain('Site Name')
    expect(wrapper.text()).toContain('Bool Flag')
  })

  it('saves only changed fields and shows the Modified tag from the response', async () => {
    const wrapper = mount(TSettingsPage)
    await flushPromises()
    expect(wrapper.text()).not.toContain('Modified')

    // The only <input> in the group panel is the String field (Boolean → NSwitch).
    const input = wrapper.find('.t-settings-group input')
    expect(input.exists()).toBe(true)
    await input.setValue('New')

    const save = findButton(wrapper, 'Save')
    expect(save).toBeTruthy()
    await save!.trigger('click')
    await flushPromises()

    expect(saveGroup).toHaveBeenCalledTimes(1)
    expect(saveGroup.mock.calls[0]?.[0]).toBe('system-general')
    // BoolFlag is untouched - payload contains the changed field only.
    expect(saveGroup.mock.calls[0]?.[1]).toEqual({ 'System:SiteName': 'New' })

    // The resolved group (isOverridden: true) re-hydrates the panel.
    expect(wrapper.text()).toContain('Modified')
  })

  it('discard restores the original value without calling saveGroup', async () => {
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    const input = wrapper.find('.t-settings-group input')
    await input.setValue('Changed')

    const discard = findButton(wrapper, 'Discard')
    expect(discard).toBeTruthy()
    await discard!.trigger('click')

    expect((wrapper.find('.t-settings-group input').element as HTMLInputElement).value).toBe('Tnzi.NET')
    expect(saveGroup).not.toHaveBeenCalled()
  })

  it('restore defaults calls resetGroup for the active group', async () => {
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    // Drive the NPopconfirm confirmation the way its action button would -
    // emitting positive-click invokes the @positive-click="onReset" binding
    // without simulating the teleported popover in happy-dom.
    const popconfirm = wrapper.findComponent(NPopconfirm)
    expect(popconfirm.exists()).toBe(true)
    popconfirm.vm.$emit('positive-click')
    await flushPromises()

    expect(resetGroup).toHaveBeenCalledTimes(1)
    expect(resetGroup.mock.calls[0]?.[0]).toBe('system-general')
  })

  it('renders consumer-provided custom sections (custom leads the nav → default active)', async () => {
    const config: AdminSettingsConfig = {
      sections: [
        {
          key: 'biz',
          label: 'Biz Section',
          component: { template: '<div class="biz-panel">biz</div>' },
        },
      ],
    }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    // Custom sections lead the nav now, so the first one is the default panel.
    expect(wrapper.text()).toContain('Biz Section')
    expect(wrapper.find('.biz-panel').exists()).toBe(true)

    // The built-in schema group is still reachable by activating its nav entry.
    const layout = wrapper.findComponent(TDetailLayout)
    ;(layout.vm as unknown as { onSection: (k: string) => void }).onSection('system-general')
    await flushPromises()
    expect(wrapper.text()).toContain('Site Name')
  })

  it('hideGroups removes the built-in schema group from the nav', async () => {
    const config: AdminSettingsConfig = { hideGroups: ['system-general'] }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    expect(wrapper.text()).not.toContain('General')
    expect(wrapper.text()).not.toContain('Site Name')
    // The advanced parameters section is still offered.
    expect(wrapper.text()).toContain('Parameters')
  })

  it('★ hideSettings hides one field and keeps the rest of its group', async () => {
    const config: AdminSettingsConfig = { hideSettings: ['system-general.System:SiteName'] }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    expect(wrapper.text()).toContain('General')
    expect(wrapper.text()).toContain('Bool Flag')
    expect(wrapper.text()).not.toContain('Site Name')
  })

  it('hideSettings takes a bare field key or a predicate; a group left empty drops out', async () => {
    getDefinitions.mockResolvedValue([clone(demoGroup), clone(budgetGroup)])
    const byKey: AdminSettingsConfig = { hideSettings: ['AI:Budget:CacheTtl'] }
    const w1 = mount(TSettingsPage, { global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: byKey } } })
    await flushPromises()
    expect(w1.text()).not.toContain('Budget')

    const byPredicate: AdminSettingsConfig = { hideSettings: (field) => field.type === 'Boolean' }
    const w2 = mount(TSettingsPage, { global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: byPredicate } } })
    await flushPromises()
    expect(w2.text()).toContain('Site Name')
    expect(w2.text()).not.toContain('Bool Flag')
  })

  it('★ restore defaults on a group with hidden fields resets only the fields on screen', async () => {
    const group = clone(demoGroup)
    group.fields = group.fields.map((f) => ({ ...f, isOverridden: true, isSet: true }))
    getDefinitions.mockResolvedValue([group])
    const config: AdminSettingsConfig = { hideSettings: ['System:SiteName'] }
    const wrapper = mount(TSettingsPage, { global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } } })
    await flushPromises()

    wrapper.findComponent(NPopconfirm).vm.$emit('positive-click')
    await flushPromises()

    expect(resetGroup).not.toHaveBeenCalled()
    expect(saveGroup).toHaveBeenCalledWith('system-general', { 'System:BoolFlag': null })
  })

  it('★ the nav shows module names in the active language', async () => {
    getDefinitions.mockResolvedValue([{ ...clone(demoGroup), moduleName: 'Operations' }])
    const app = useAdminAppStore()
    app.extendLocaleMessages({
      'zh-cn': { admin: { modules: { system: { settings: { moduleNames: { Operations: '运营' } } } } } },
    })
    app.setLocale('zh-cn')
    const wrapper = mount(TSettingsPage)
    await flushPromises()
    expect(wrapper.text()).toContain('运营')
    expect(wrapper.text()).not.toContain('Operations')
  })

  it("★ an app's own AI settings join the framework's AI group in the nav, from a section or a backend module", async () => {
    const appGroup: SettingsCenterGroupDto = {
      key: 'app-ai-services', moduleName: 'AiServices', displayName: 'Providers', i18nKey: null, description: null,
      icon: null, order: 5, fields: [makeField({ key: 'AiServices:Endpoint', label: 'Endpoint' })],
    }
    getDefinitions.mockResolvedValue([clone(budgetGroup), appGroup])
    const app = useAdminAppStore()
    // The app's backend module reads as the framework's AI group (or declare Module = "AI" on the backend).
    app.extendLocaleMessages({
      en: { admin: { modules: { system: { settings: { moduleNames: { AiServices: 'AI' } } } } } },
    })
    const config: AdminSettingsConfig = {
      sections: [{ key: 'keys', label: 'API keys', group: 'AI', component: { template: '<div />' } }],
    }
    const wrapper = mount(TSettingsPage, { global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } } })
    await flushPromises()

    const sections = wrapper.findComponent(TDetailLayout).props('sections') as { key: string; group?: string }[]
    const groupOf = (key: string) => sections.find((s) => s.key === key)?.group
    expect(groupOf('custom:keys')).toBe('AI')
    expect(groupOf('ai-budget')).toBe('AI')
    expect(groupOf('app-ai-services')).toBe('AI')
    const titles = wrapper.findAll('.n-menu-item-group-title').map((n) => n.text().trim())
    expect(titles.filter((text) => text === 'AI')).toHaveLength(1)
  })

  it('hideAdvanced drops the built-in Advanced Parameters entry', async () => {
    const config: AdminSettingsConfig = { hideAdvanced: true }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    // Schema group still renders; the Advanced/Parameters entry is gone.
    expect(wrapper.text()).toContain('General')
    expect(wrapper.text()).not.toContain('Parameters')
  })

  it('orders consumer custom sections before the framework schema groups', async () => {
    const config: AdminSettingsConfig = {
      sections: [{ key: 'biz', label: 'Biz Section', component: { template: '<div>biz</div>' } }],
    }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    const layout = wrapper.findComponent(TDetailLayout)
    const keys = (layout.props('sections') as { key: string }[]).map((s) => s.key)
    // Custom section leads; the built-in schema group follows.
    expect(keys.indexOf('custom:biz')).toBeLessThan(keys.indexOf('system-general'))
    expect(keys[0]).toBe('custom:biz')
  })

  it('super admin "built-in menus" OFF hides framework groups + Advanced, keeps consumer config', async () => {
    useAdminAuthStore().setSuperUser(true)
    useAdminAppStore().setShowBuiltInMenus(false)
    // A consumer's own backend [RuntimeSetting] group (isBuiltIn: false) alongside
    // the framework "System" group (isBuiltIn: true).
    const consumerGroup: SettingsCenterGroupDto = {
      key: 'blog-general', moduleName: 'Blog', displayName: 'Blog', i18nKey: null, description: null,
      icon: 'mdi:post-outline', order: 900, isBuiltIn: false,
      fields: [makeField({ key: 'Blog:PublicPageSize', label: 'Public Page Size', type: 'Int', value: '12' })],
    }
    getDefinitions.mockResolvedValue([clone(demoGroup), consumerGroup])
    const config: AdminSettingsConfig = {
      sections: [{ key: 'biz', label: 'Biz Section', component: { template: '<div class="biz-panel">biz</div>' } }],
    }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    const layout = wrapper.findComponent(TDetailLayout)
    const keys = (layout.props('sections') as { key: string }[]).map((s) => s.key)
    // Framework built-in config (schema group + Advanced) is gone.
    expect(keys).not.toContain('system-general')
    expect(keys).not.toContain('advanced:parameters')
    // The consumer's own backend group + custom section both survive.
    expect(keys).toContain('blog-general')
    expect(keys).toContain('custom:biz')
    // Custom sections still lead the nav.
    expect(keys[0]).toBe('custom:biz')
  })

  it('super admin "built-in menus" OFF with only framework config shows the empty state', async () => {
    useAdminAuthStore().setSuperUser(true)
    useAdminAppStore().setShowBuiltInMenus(false)
    // Only the framework "System" group exists (isBuiltIn: true) → all hidden.
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    const layout = wrapper.findComponent(TDetailLayout)
    expect((layout.props('sections') as unknown[]).length).toBe(0)
    // The panel shows the friendly "built-in hidden" empty state, not a blank.
    expect(wrapper.text()).toContain('Built-in settings are hidden')
  })

  it('non-super user is unaffected by a persisted built-in-menus OFF', async () => {
    // Not a super user → the toggle never gates their settings side-nav.
    useAdminAppStore().setShowBuiltInMenus(false)
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    expect(wrapper.text()).toContain('General')
    expect(wrapper.text()).toContain('Parameters')
  })

  it('gates a custom section on module availability (hidden when module unloaded)', async () => {
    // availableModules is a Set that excludes 'chat' → the chat-gated section
    // is filtered out of the nav (fail-CLOSED because the signal IS present).
    const routeStore = useAdminRouteStore()
    routeStore.setAvailableModules(new Set(['system']))

    const config: AdminSettingsConfig = {
      sections: [
        { key: 'gated', label: 'Chat Extras', module: 'chat', component: { template: '<div>x</div>' } },
        { key: 'open', label: 'System Extras', module: 'system', component: { template: '<div>y</div>' } },
      ],
    }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    expect(wrapper.text()).not.toContain('Chat Extras')
    expect(wrapper.text()).toContain('System Extras')
  })

  it('gates a custom section on roles (any-of, case-insensitive) for a non-super administrator', async () => {
    const auth = useAdminAuthStore()
    auth.setUserInfo({ id: 'u1', username: 'ops', displayName: 'ops', roles: ['Admin'], permissions: ['system.parameter.view'] })
    auth.setSuperUser(false)

    const config: AdminSettingsConfig = {
      sections: [
        { key: 'root', label: 'Root Only', roles: ['SuperAdmin'], component: { template: '<div>r</div>' } },
        { key: 'admins', label: 'Admins Section', roles: ['superadmin', 'admin'], component: { template: '<div>a</div>' } },
      ],
    }
    const wrapper = mount(TSettingsPage, {
      global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } },
    })
    await flushPromises()

    const keys = (wrapper.findComponent(TDetailLayout).props('sections') as { key: string }[]).map((s) => s.key)
    expect(keys).not.toContain('custom:root')
    expect(keys).toContain('custom:admins')
  })

  it('global search finds custom sections by their translated label and group, following a language switch', async () => {
    getDefinitions.mockResolvedValue([])
    const app = useAdminAppStore()
    app.extendLocaleMessages({
      en: { admin: { myapp: { settings: { channels: 'Channels', credentials: 'Credentials', group: 'Connectors' } } } },
      'zh-cn': { admin: { myapp: { settings: { channels: '渠道', credentials: '凭据', group: '连接器' } } } },
    })
    app.setLocale('zh-cn')

    const config: AdminSettingsConfig = {
      sections: [
        { key: 'channels', label: 'admin.myapp.settings.channels', group: 'admin.myapp.settings.group', component: { template: '<div />' } },
        { key: 'credentials', label: 'admin.myapp.settings.credentials', group: 'admin.myapp.settings.group', component: { template: '<div />' } },
      ],
    }
    const wrapper = mount(TSettingsPage, { global: { provide: { [ADMIN_SETTINGS_CONFIG_KEY]: config } } })
    await flushPromises()
    const layout = wrapper.findComponent(TDetailLayout)
    const search = wrapper.find('.t-detail-layout__nav-header input')
    const found = async (q: string) => {
      await search.setValue(q)
      await flushPromises()
      return (layout.props('sections') as { key: string }[]).map((s) => s.key)
    }

    expect(await found('渠道')).toEqual(['custom:channels'])
    expect(await found('凭据')).toEqual(['custom:credentials'])
    expect(await found('连接器')).toEqual(['custom:channels', 'custom:credentials'])
    // The key is not what the reader sees: it must not match.
    expect(await found('admin')).toEqual([])

    app.setLocale('en')
    expect(await found('channels')).toEqual(['custom:channels'])
    expect(await found('connectors')).toEqual(['custom:channels', 'custom:credentials'])
    expect(await found('渠道')).toEqual([])
  })

  it('global search filters the left nav to matching groups (deep-link engine keeps full list)', async () => {
    getDefinitions.mockResolvedValue([clone(demoGroup), clone(budgetGroup)])
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    const layout = wrapper.findComponent(TDetailLayout)
    const keys = () => (layout.props('sections') as { key: string }[]).map((s) => s.key)
    expect(keys()).toContain('system-general')
    expect(keys()).toContain('ai-budget')

    // Type into the nav-header search box → only the matching group stays in the nav.
    const search = wrapper.find('.t-detail-layout__nav-header input')
    expect(search.exists()).toBe(true)
    await search.setValue('Budget')
    await flushPromises()

    expect(keys()).toEqual(['ai-budget'])
    // Clearing restores the full nav.
    await search.setValue('')
    await flushPromises()
    expect(keys()).toContain('system-general')
    expect(keys()).toContain('ai-budget')
  })

  it('renders subsection fields in a collapsible section and duration inputs with a format hint', async () => {
    getDefinitions.mockResolvedValue([clone(retryGroup)])
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    // Default-area duration field.
    expect(wrapper.text()).toContain('Base Delay')
    // Duration placeholder hint.
    expect(wrapper.find('.t-settings-group input[placeholder="d.hh:mm:ss / hh:mm:ss"]').exists()).toBe(true)
    // Subsection title + its field (NCollapse default-expanded).
    expect(wrapper.text()).toContain('Backoff')
    expect(wrapper.text()).toContain('Max Jitter')
  })

  it('rejects an invalid duration client-side without calling saveGroup', async () => {
    getDefinitions.mockResolvedValue([clone(retryGroup)])
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    const input = wrapper.find('.t-settings-group input[placeholder="d.hh:mm:ss / hh:mm:ss"]')
    await input.setValue('not-a-duration')

    const save = findButton(wrapper, 'Save')
    await save!.trigger('click')
    await flushPromises()

    expect(saveGroup).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('valid duration')
  })

  it('still renders the page (advanced section intact) when getDefinitions rejects', async () => {
    getDefinitions.mockRejectedValueOnce(new Error('boom'))
    const wrapper = mount(TSettingsPage)
    await flushPromises()

    expect(wrapper.find('.t-detail-layout').exists()).toBe(true)
    // No schema groups, but the advanced parameters entry remains navigable.
    expect(wrapper.text()).toContain('Parameters')
    expect(wrapper.text()).not.toContain('General')
  })
})
