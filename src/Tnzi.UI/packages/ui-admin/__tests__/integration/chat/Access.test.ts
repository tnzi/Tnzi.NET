import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'

vi.mock('vue-router', () => ({
  useRoute: () => ({ meta: {}, query: {}, params: {} }),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
}))
const messageError = vi.hoisted(() => vi.fn())
vi.mock('../../../src/headless/useSafeMessage', () => ({
  useSafeMessage: () => ({ success: vi.fn(), error: messageError, warning: vi.fn(), info: vi.fn() }),
}))
vi.mock('../../../src/plugin/client', () => ({
  useAdminClient: () => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() }),
}))

const overview = vi.fn(async () => ({
  gateActive: true,
  canManage: true,
  roles: [
    { roleId: 'r-admin', name: 'Admin', memberCount: 1, canUse: false, isSuperAdmin: true },
    { roleId: 'r-sales', name: 'Sales', description: 'Sales team', memberCount: 4, canUse: true, isSuperAdmin: false },
    { roleId: 'r-hr', name: 'HR', memberCount: 2, canUse: false, isSuperAdmin: false },
  ],
}))
const setRole = vi.fn(async () => undefined)
vi.mock('../../../src/services/bridges/chat-bridge', () => ({
  createChatBridge: () => ({ access: { overview, setRole } }),
}))

const group = (showUserRoles: string, displayRoles: string | null) => ({
  key: 'chat-general',
  moduleName: 'Chat',
  displayName: 'General',
  order: 450,
  canEdit: true,
  fields: [
    { key: 'Chat:ShowUserRoles', label: 'Show User Roles', type: 'Boolean', value: showUserRoles, isEncrypted: false, isReadOnly: false, isRequired: false, isOverridden: true, isSet: true },
    { key: 'Chat:DisplayRoles', label: 'Displayed Roles', type: 'String', value: displayRoles, isEncrypted: false, isReadOnly: false, isRequired: false, isOverridden: false, isSet: false },
  ],
})
const getDefinitions = vi.fn(async () => [group('true', null)])
const saveGroup = vi.fn(async (_key: string, changed: Record<string, string | null>) =>
  group(changed['Chat:ShowUserRoles'] ?? 'true', changed['Chat:DisplayRoles'] ?? null))
vi.mock('../../../src/services/bridges/system-bridge', () => ({
  createSystemBridge: () => ({ settingsCenter: { getDefinitions, saveGroup } }),
}))

import Access from '../../../src/pages/chat/Access.vue'

function switches(wrapper: ReturnType<typeof mount>) {
  return wrapper.findAllComponents({ name: 'Switch' })
}

describe('Chat Access page', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    overview.mockClear()
    setRole.mockClear()
    saveGroup.mockClear()
    messageError.mockClear()
  })

  it('lists roles with their chat use and the display switch', async () => {
    const wrapper = mount(Access)
    await flushPromises()
    expect(wrapper.text()).toContain('Sales')
    expect(wrapper.text()).toContain('Sales team')
    expect(wrapper.text()).toContain('Show roles in chat')
    // header switch + (use, shown) per role
    expect(switches(wrapper)).toHaveLength(1 + 3 * 2)
  })

  it('granting a role calls the bridge and updates the row', async () => {
    const wrapper = mount(Access)
    await flushPromises()
    // switches: [header, admin.use, admin.shown, sales.use, sales.shown, hr.use, hr.shown]
    const hrUse = switches(wrapper)[5]
    hrUse.vm.$emit('update:value', true)
    await flushPromises()
    expect(setRole).toHaveBeenCalledWith('r-hr', true)
    expect(switches(wrapper)[5].props('value')).toBe(true)
  })

  it('a refused grant says why and leaves the row as it was', async () => {
    setRole.mockRejectedValueOnce(new Error('You cannot manage this role'))
    const wrapper = mount(Access)
    await flushPromises()
    switches(wrapper)[5].vm.$emit('update:value', true)
    await flushPromises()
    expect(messageError).toHaveBeenCalledWith('You cannot manage this role')
    expect(switches(wrapper)[5].props('value')).toBe(false)
  })

  it('super admin role switches are read-only', async () => {
    const wrapper = mount(Access)
    await flushPromises()
    expect(switches(wrapper)[1].props('disabled')).toBe(true)
    expect(switches(wrapper)[1].props('value')).toBe(true)
    expect(switches(wrapper)[2].props('disabled')).toBe(true)
  })

  it('hiding one role writes the remaining ones to DisplayRoles', async () => {
    const wrapper = mount(Access)
    await flushPromises()
    switches(wrapper)[6].vm.$emit('update:value', false)
    await flushPromises()
    expect(saveGroup).toHaveBeenCalledWith('chat-general', { 'Chat:DisplayRoles': 'Sales' })
  })

  it('the header switch saves ShowUserRoles', async () => {
    const wrapper = mount(Access)
    await flushPromises()
    switches(wrapper)[0].vm.$emit('update:value', false)
    await flushPromises()
    expect(saveGroup).toHaveBeenCalledWith('chat-general', { 'Chat:ShowUserRoles': 'false' })
    // the "shown in chat" column goes away
    expect(switches(wrapper)).toHaveLength(1 + 3)
  })

  it('without readable chat settings the display controls are not shown', async () => {
    getDefinitions.mockRejectedValueOnce(new Error('403'))
    const wrapper = mount(Access)
    await flushPromises()
    expect(wrapper.text()).not.toContain('Show roles in chat')
    expect(switches(wrapper)).toHaveLength(3)
    expect(messageError).not.toHaveBeenCalled()
  })
})
