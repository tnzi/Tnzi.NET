import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import TKpiCard from '../../../src/components/data/TKpiCard.vue'

describe('TKpiCard hint', () => {
  it('has no ⓘ without a hint', () => {
    const w = mount(TKpiCard, { props: { label: 'Uptime', value: 99.9 } })
    expect(w.find('.t-stat-card__hint').exists()).toBe(false)
  })

  it('puts an ⓘ named after the label beside it', () => {
    const w = mount(TKpiCard, { props: { label: 'Uptime', value: 99.9, hint: 'Last 30 days.' } })
    const hint = w.find('.t-stat-card__hint')
    expect(hint.exists()).toBe(true)
    expect(hint.find('[aria-label="Uptime"]').exists()).toBe(true)
  })

  it('does not activate an interactive card when the ⓘ is clicked', async () => {
    const w = mount(TKpiCard, { props: { label: 'Uptime', value: 1, hint: 'Why', interactive: true } })
    await w.find('.t-stat-card__hint').trigger('click')
    expect(w.emitted('click')).toBeUndefined()
    await w.find('.t-stat-card').trigger('click')
    expect(w.emitted('click')).toHaveLength(1)
  })
})
