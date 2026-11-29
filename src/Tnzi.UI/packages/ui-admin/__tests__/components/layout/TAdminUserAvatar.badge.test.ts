import { describe, it, expect, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { h, render, type VNodeChild } from 'vue'

vi.mock('naive-ui', async () => {
  const actual = await vi.importActual<Record<string, unknown>>('naive-ui')
  return { ...actual, useDialog: () => ({ info: vi.fn() }) }
})

import { NBadge, NDropdown, type DropdownOption } from 'naive-ui'
import TAdminUserAvatar from '../../../src/components/layout/TAdminUserAvatar.vue'
import type { NavBadgeValue } from '../../../src/utils/nav-badge'

function mountAvatar(userCenterBadge?: NavBadgeValue) {
  return mount(TAdminUserAvatar, { props: { userName: 'Alice', userCenterBadge } })
}

function userCenterItem(wrapper: ReturnType<typeof mountAvatar>): DropdownOption {
  const options = wrapper.findComponent(NDropdown).props('options') as DropdownOption[]
  return options.find((o) => o.key === 'user-center')!
}

/** Render a dropdown label (plain string or render function) to its DOM. */
function labelDom(label: DropdownOption['label']): HTMLElement {
  const el = document.createElement('div')
  if (typeof label === 'function') render(h('div', null, [(label as () => VNodeChild)()]), el)
  else el.textContent = String(label)
  return el
}

describe('TAdminUserAvatar: User Center attention', () => {
  it('shows nothing when no badge is handed in', () => {
    const wrapper = mountAvatar()
    expect(wrapper.findComponent(NBadge).props('show')).toBe(false)
    expect(userCenterItem(wrapper).label).toBe('User Center')
  })

  it.each([0, null, '  '])('treats %p as nothing waiting', (value) => {
    const wrapper = mountAvatar(value)
    expect(wrapper.findComponent(NBadge).props('show')).toBe(false)
    expect(labelDom(userCenterItem(wrapper).label).querySelector('.t-nav-badge')).toBeNull()
  })

  it('a count lights the avatar dot and chips the User Center item (capped at 99+)', () => {
    const wrapper = mountAvatar(120)
    const badge = wrapper.findComponent(NBadge)
    expect(badge.props('show')).toBe(true)
    expect(badge.props('dot')).toBe(true)
    const dom = labelDom(userCenterItem(wrapper).label)
    expect(dom.textContent).toContain('User Center')
    expect(dom.querySelector('.t-nav-badge')?.textContent).toBe('99+')
  })

  it('follows prop changes', async () => {
    const wrapper = mountAvatar(2)
    await wrapper.setProps({ userCenterBadge: 0 })
    expect(wrapper.findComponent(NBadge).props('show')).toBe(false)
    expect(userCenterItem(wrapper).label).toBe('User Center')
  })
})
