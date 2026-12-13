import { describe, it, expect, beforeEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { humanise } from '../../src/i18n/translate'
import TAdminTabs from '../../src/components/layout/TAdminTabs.vue'
import TPageHeader from '../../src/components/layout/TPageHeader.vue'
import { useAdminTabStore } from '../../src/stores/useAdminTabStore'
import { useAdminDesktopStore } from '../../src/stores/useAdminDesktopStore'
import { resolveWindowTitle } from '../../src/components/desktop/desktop-labels'

/**
 * A record's name used as a title (a user `tan@tnzi.test`, a customer
 * `acme.com`) is display text. The missing-key fallback that turns
 * `admin.modules.foo.loginLogs` into "Login Logs" must never reach it: taking
 * the last dotted segment shows "Test" for an email address.
 */

describe('humanise', () => {
  it('humanises key-shaped strings', () => {
    expect(humanise('admin.crud.searchPlaceholder')).toBe('Search Placeholder')
    expect(humanise('loginLogs')).toBe('Login Logs')
    expect(humanise('admin.modules.identity.users.title')).toBe('Users')
  })

  it('★ returns display text unchanged', () => {
    expect(humanise('tan@tnzi.test')).toBe('tan@tnzi.test')
    expect(humanise('Smith v. Jones')).toBe('Smith v. Jones')
    expect(humanise('张三')).toBe('张三')
    expect(humanise('INV-2026.001 (draft)')).toBe('INV-2026.001 (draft)')
  })
})

const tabStubs = {
  VueDraggable: { name: 'VueDraggable', props: ['modelValue'], template: '<div><slot /></div>' },
  Dropdown: { name: 'Dropdown', template: '<div />' },
}

describe('tab bar titles', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('★ a record name set through updateTabTitle is shown as it is, even when shaped like a key', () => {
    const store = useAdminTabStore()
    store.homeTab = { id: 'home', title: 'Home', fullPath: '/' }
    store.tabs = [
      { id: '/u/1', title: 'admin.modules.identity.users.detail.title', fullPath: '/u/1' },
      { id: '/c/2', title: 'admin.modules.crm.customers.detail.title', fullPath: '/c/2' },
    ]
    store.updateTabTitle('/u/1', 'tan@tnzi.test')
    store.updateTabTitle('/c/2', 'acme.com')
    expect(store.tabs[0].titleIsText).toBe(true)

    const w = mount(TAdminTabs, { global: { stubs: tabStubs } })
    const titles = w.findAll('.t-admin-tabs__title').map((t) => t.text())
    expect(titles).toContain('tan@tnzi.test')
    expect(titles).toContain('acme.com')
  })

  it('a route title that is an untranslated key is still humanised', () => {
    const store = useAdminTabStore()
    store.homeTab = { id: 'home', title: 'Home', fullPath: '/' }
    store.tabs = [{ id: 'x', title: 'admin.modules.reports.salesByRegion', fullPath: '/x' }]
    const w = mount(TAdminTabs, { global: { stubs: tabStubs } })
    expect(w.findAll('.t-admin-tabs__title').map((t) => t.text())).toContain('Sales By Region')
  })
})

describe('desktop window titles', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('★ setTitle marks the entry as text; navigating away and back keeps each entry right', () => {
    const s = useAdminDesktopStore()
    const a = s.open({ name: 'identity.users', path: '/u', title: 'admin.modules.identity.users.title' })
    s.navigate(a, { name: 'identity.users.detail', path: '/u/1', title: 'admin.modules.identity.users.detail.title', params: { id: '1' } })
    s.setTitle(a, 'acme.com')
    expect(s.find(a)!.titleIsText).toBe(true)
    expect(resolveWindowTitle(s.find(a)!.title, undefined, s.find(a)!.titleIsText)).toBe('acme.com')

    s.back(a)
    expect(s.find(a)!.titleIsText).toBe(false)
    s.forward(a)
    expect(s.find(a)!.title).toBe('acme.com')
    expect(s.find(a)!.titleIsText).toBe(true)
  })

  it('resolveWindowTitle humanises a key but not text', () => {
    expect(resolveWindowTitle('admin.modules.reports.salesByRegion')).toBe('Sales By Region')
    expect(resolveWindowTitle('acme.com', undefined, true)).toBe('acme.com')
    expect(resolveWindowTitle('tan@tnzi.test')).toBe('tan@tnzi.test')
  })
})

describe('TPageHeader titleIsText', () => {
  const stubs = { Popover: { template: '<div><slot name="trigger" /><slot /></div>' }, SvgIcon: true }
  const translate = (k: string) => humanise(k)

  it('★ a key-shaped record name is not translated when titleIsText', () => {
    const w = mount(TPageHeader, { props: { title: 'acme.com', titleIsText: true, translate }, global: { stubs } })
    expect(w.find('.t-page-header__title').text()).toBe('acme.com')
  })

  it('without it a key-shaped title still goes through translate', () => {
    const w = mount(TPageHeader, { props: { title: 'admin.crud.list', translate: () => 'List' }, global: { stubs } })
    expect(w.find('.t-page-header__title').text()).toBe('List')
  })
})
