import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import TChatLauncher from '../../../src/components/chat/TChatLauncher.vue'
import { ChatNewMessageEffect } from '@tnzi/core/services/chat'

const badgeStub = { stubs: { Icon: true } }

describe('TChatLauncher', () => {
  it('emits open on click', async () => {
    const w = mount(TChatLauncher, { props: { unreadCount: 0 }, global: badgeStub })
    await w.find('button').trigger('click')
    expect(w.emitted('open')).toBeTruthy()
  })
  it('shows the unread number and puts it in the button label', () => {
    const w = mount(TChatLauncher, { props: { unreadCount: 5 }, global: badgeStub })
    expect(w.find('.t-unread-badge__sup').text()).toBe('5')
    expect(w.find('button').attributes('aria-label')).toContain('5')
  })

  it('shows a dot when only muted conversations have unread messages', () => {
    const w = mount(TChatLauncher, { props: { unreadCount: 0, mutedUnread: 3 }, global: badgeStub })
    const sup = w.find('.t-unread-badge__sup')
    expect(sup.classes()).toContain('t-unread-badge__sup--dot')
    expect(sup.text()).toBe('')
  })

  it('keeps the badge outside the animated button', async () => {
    const w = mount(TChatLauncher, {
      props: { unreadCount: 2, effect: ChatNewMessageEffect.Shake, attention: 0 },
      global: badgeStub,
    })
    await w.setProps({ attention: 1 })
    expect(w.find('.t-chat-launcher').find('.t-unread-badge__sup').exists()).toBe(false)
  })

  it('plays the configured effect animation when attention bumps', async () => {
    const w = mount(TChatLauncher, {
      props: { unreadCount: 1, effect: ChatNewMessageEffect.Shake, attention: 0 },
      global: badgeStub,
    })
    expect(w.find('.t-chat-launcher').classes()).not.toContain('t-chat-launcher--shake')
    await w.setProps({ attention: 1 })
    expect(w.find('.t-chat-launcher').classes()).toContain('t-chat-launcher--shake')
  })

  it('does not animate when the effect is None', async () => {
    const w = mount(TChatLauncher, {
      props: { unreadCount: 1, effect: ChatNewMessageEffect.None, attention: 0 },
      global: badgeStub,
    })
    await w.setProps({ attention: 1 })
    const animated = w.find('.t-chat-launcher').classes().some((c) => c.startsWith('t-chat-launcher--'))
    expect(animated).toBe(false)
  })
})
