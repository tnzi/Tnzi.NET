import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import TUnreadBadge from '../../../src/components/chat/TUnreadBadge.vue'

function badge(props: { count: number; max?: number; dot?: boolean }) {
  return mount(TUnreadBadge, { props, slots: { default: '<i class="host" />' } })
}

describe('TUnreadBadge', () => {
  it('renders its host content and no badge at zero', () => {
    const w = badge({ count: 0 })
    expect(w.find('.host').exists()).toBe(true)
    expect(w.find('.t-unread-badge__sup').exists()).toBe(false)
  })

  it('caps the number at max', () => {
    expect(badge({ count: 7 }).find('.t-unread-badge__sup').text()).toBe('7')
    expect(badge({ count: 100 }).find('.t-unread-badge__sup').text()).toBe('99+')
    expect(badge({ count: 12, max: 9 }).find('.t-unread-badge__sup').text()).toBe('9+')
  })

  it('renders a dot without a number', () => {
    const sup = badge({ count: 3, dot: true }).find('.t-unread-badge__sup')
    expect(sup.classes()).toContain('t-unread-badge__sup--dot')
    expect(sup.text()).toBe('')
  })

  it('updates the number in place instead of re-creating the badge', async () => {
    const w = badge({ count: 1 })
    const before = w.find('.t-unread-badge__sup').element
    await w.setProps({ count: 2 })
    const after = w.find('.t-unread-badge__sup').element
    expect(after).toBe(before)
    expect(after.textContent).toBe('2')
  })

  it('is hidden from assistive tech (the host carries the label)', () => {
    expect(badge({ count: 4 }).find('.t-unread-badge__sup').attributes('aria-hidden')).toBe('true')
  })
})
