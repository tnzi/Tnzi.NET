/**
 * TSegmented's neutral `count`: a plain number after the label, shown whenever set (0 too),
 * with its screen reader words; on an icon-only option it joins the accessible name. The
 * warning-toned `badge` is unchanged beside it.
 */
import { describe, expect, it } from 'vitest'
import { mount } from '../support/mini-mount'
import TSegmented from '../../src/components/layout/TSegmented.vue'

describe('TSegmented count', () => {
  it('shows a neutral count after the label, 0 included, and no count where none is set', () => {
    const wrapper = mount(TSegmented, {
      props: {
        modelValue: 'tools',
        label: 'Topics',
        options: [
          { value: 'tools', label: 'AI coding tools', count: 5, countLabel: '5 articles' },
          { value: 'chips', label: 'Chips', count: 0 },
          { value: 'all', label: 'All' },
        ],
      },
    })
    const options = wrapper.findAll('[role="radio"]')
    const first = options[0]!.find('[data-segment-count]')
    expect(first.exists()).toBe(true)
    expect(first.find('[aria-hidden="true"]').text()).toBe('5')
    expect(first.find('.sr-only').text()).toBe('5 articles')
    expect(first.classes()).not.toContain('t-segmented__badge')
    expect(options[1]!.find('[data-segment-count]').text()).toBe('0')
    expect(options[2]!.find('[data-segment-count]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('keeps the attention badge apart from the count', () => {
    const wrapper = mount(TSegmented, {
      props: {
        modelValue: 'inbox',
        label: 'Mail',
        options: [{ value: 'inbox', label: 'Inbox', count: 120, badge: 3, badgeLabel: '3 unread' }],
      },
    })
    expect(wrapper.find('[data-segment-count]').text()).toBe('120')
    expect(wrapper.find('[data-segment-badge]').text()).toContain('3')
    wrapper.unmount()
  })

  it('names an icon-only option with its count instead of drawing it', () => {
    const wrapper = mount(TSegmented, {
      props: {
        modelValue: 'grid',
        label: 'View',
        iconOnly: true,
        options: [
          { value: 'grid', label: 'Grid', icon: 'lucide:grid-2x2', count: 7, countLabel: '7 items' },
          { value: 'list', label: 'List', icon: 'lucide:list', count: 2 },
        ],
      },
    })
    const options = wrapper.findAll('[role="radio"]')
    expect(options[0]!.attributes('aria-label')).toBe('Grid, 7 items')
    expect(options[1]!.attributes('aria-label')).toBe('List, 2')
    expect(wrapper.find('[data-segment-count]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('mounts with an option whose label is missing (data from an older or newer API)', () => {
    const wrapper = mount(TSegmented, {
      props: {
        modelValue: 'a',
        label: 'Topics',
        options: [
          { value: 'a', label: 'All' },
          { value: 'b', label: undefined as unknown as string, count: 2 },
        ],
      },
    })
    const options = wrapper.findAll('[role="radio"]')
    expect(options).toHaveLength(2)
    expect(options[1]!.find('.t-segmented__label').text()).toBe('')
    wrapper.unmount()
  })

  it('mounts icon-only with an option whose label is missing', () => {
    const wrapper = mount(TSegmented, {
      props: {
        modelValue: 'a',
        label: 'View',
        iconOnly: true,
        options: [
          { value: 'a', label: 'List', icon: 'lucide:list' },
          { value: 'b', label: undefined as unknown as string, icon: 'lucide:grid' },
        ],
      },
    })
    expect(wrapper.findAll('[role="radio"]')).toHaveLength(2)
    wrapper.unmount()
  })
})
