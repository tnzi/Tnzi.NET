import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { h } from 'vue'
import { NSwitch } from 'naive-ui'
import TSwitchRow from '../../../src/components/forms/TSwitchRow.vue'

describe('TSwitchRow', () => {
  it('renders the name, the switch labelled by it, and no ⓘ or description by default', () => {
    const w = mount(TSwitchRow, { props: { label: 'Email me', value: true } })
    const name = w.find('.t-switch-row__name')
    expect(name.text()).toBe('Email me')
    const sw = w.findComponent(NSwitch)
    expect(sw.props('value')).toBe(true)
    expect(sw.attributes('aria-labelledby')).toBe(name.attributes('id'))
    expect(w.find('.t-switch-row__hint').exists()).toBe(false)
    expect(w.find('.t-switch-row__description').exists()).toBe(false)
  })

  it('flips from the switch and from the name', async () => {
    const w = mount(TSwitchRow, { props: { label: 'Email me', value: false } })
    w.findComponent(NSwitch).vm.$emit('update:value', true)
    await w.find('.t-switch-row__name').trigger('click')
    expect(w.emitted('update:value')).toEqual([[true], [true]])
  })

  it('ignores the name while disabled or loading', async () => {
    for (const props of [{ disabled: true }, { loading: true }]) {
      const w = mount(TSwitchRow, { props: { label: 'x', ...props } })
      await w.find('.t-switch-row__name').trigger('click')
      expect(w.emitted('update:value')).toBeUndefined()
    }
  })

  it('shows the hint in an ⓘ and the description as a line', () => {
    const w = mount(TSwitchRow, { props: { label: 'x', hint: 'Why', description: 'Takes effect tomorrow.' } })
    expect(w.find('.t-switch-row__hint').exists()).toBe(true)
    expect(w.find('.t-switch-row__description').text()).toBe('Takes effect tomorrow.')
  })

  it('lets the slot replace the switch, and then the name toggles nothing', async () => {
    const w = mount(TSwitchRow, { props: { label: 'Mode' }, slots: { default: () => h('select', { class: 'mine' }) } })
    expect(w.find('.mine').exists()).toBe(true)
    expect(w.findComponent(NSwitch).exists()).toBe(false)
    await w.find('.t-switch-row__name').trigger('click')
    expect(w.emitted('update:value')).toBeUndefined()
  })
})
