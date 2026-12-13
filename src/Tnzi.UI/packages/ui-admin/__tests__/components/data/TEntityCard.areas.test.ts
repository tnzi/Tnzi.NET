import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { h } from 'vue'
import TEntityCard from '../../../src/components/data/TEntityCard.vue'

describe('TEntityCard head and facts', () => {
  it('renders no head or facts without them (the card body only)', () => {
    const w = mount(TEntityCard, { slots: { default: () => h('p', 'body') } })
    expect(w.find('.t-entity-card__head').exists()).toBe(false)
    expect(w.find('.t-entity-card__facts').exists()).toBe(false)
  })

  it('renders the title and tags in the head', () => {
    const w = mount(TEntityCard, { props: { title: 'Acme Ltd', tags: [{ label: 'Active', type: 'success' }] } })
    expect(w.find('.t-entity-card__title').text()).toBe('Acme Ltd')
    expect(w.find('.t-entity-card__tags').text()).toContain('Active')
  })

  it('renders facts as label / value pairs, a dash for an empty value, the tone on the value', () => {
    const w = mount(TEntityCard, {
      props: {
        facts: [
          { label: 'Owner', value: 'Lee' },
          { label: 'Due', value: '2026-11-30', tone: 'error' },
          { label: 'Phone', value: null },
          { label: 'Count', value: 0 },
        ],
      },
    })
    const values = w.findAll('dd')
    expect(w.findAll('dt').map((d) => d.text())).toEqual(['Owner', 'Due', 'Phone', 'Count'])
    expect(values.map((d) => d.text())).toEqual(['Lee', '2026-11-30', '-', '0'])
    expect(values[1]!.classes()).toContain('t-entity-card__fact-value--error')
  })

  it('lets slots replace the title, tags and facts', () => {
    const w = mount(TEntityCard, {
      slots: {
        title: () => h('strong', 'Custom'),
        facts: () => h('div', [h('dt', 'A'), h('dd', 'B')]),
      },
    })
    expect(w.find('.t-entity-card__title strong').text()).toBe('Custom')
    expect(w.find('.t-entity-card__facts dd').text()).toBe('B')
  })
})
