import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import TRoleTags from '../../../src/components/chat/TRoleTags.vue'

describe('TRoleTags', () => {
  it('renders nothing without roles', () => {
    expect(mount(TRoleTags, { props: { roles: null } }).find('.t-role-tags').exists()).toBe(false)
    expect(mount(TRoleTags, { props: { roles: [] } }).find('.t-role-tags').exists()).toBe(false)
  })

  it('shows up to max tags and collapses the rest, with every role in the tooltip', () => {
    const w = mount(TRoleTags, { props: { roles: ['Finance', 'HR', 'Sales'], max: 2 } })
    const tags = w.findAll('.t-role-tags__tag')
    expect(tags.map((t) => t.text())).toEqual(['Finance', 'HR', '+1'])
    expect(w.find('.t-role-tags').attributes('title')).toBe('Finance, HR, Sales')
  })
})
