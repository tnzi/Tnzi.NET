/**
 * TPickerTrigger: the quiet trigger of a choice (icon, name, down chevron),
 * the one TModelPicker's borderless trigger is built on. Its accessible name
 * says what is picked and what is chosen; with nothing chosen it shows the
 * placeholder in the quieter colour; attributes and listeners reach the button
 * (a menu's trigger attrs).
 */
import { describe, expect, it, vi } from 'vitest'
import { mount } from '../support/mini-mount'
import TPickerTrigger from '../../src/components/controls/TPickerTrigger.vue'

describe('TPickerTrigger', () => {
  it('shows the icon, the choice and a chevron, named "label: text"', () => {
    const wrapper = mount(TPickerTrigger, { props: { label: 'Project', text: 'Tnzi.NET', icon: 'lucide:folder' } })
    expect(wrapper.element.tagName).toBe('BUTTON')
    expect(wrapper.attributes('type')).toBe('button')
    expect(wrapper.attributes('aria-label')).toBe('Project: Tnzi.NET')
    expect(wrapper.find('.t-picker-trigger__text').text()).toBe('Tnzi.NET')
    expect(wrapper.find('.t-picker-trigger__icon').exists()).toBe(true)
    expect(wrapper.find('.t-picker-trigger__chevron').exists()).toBe(true)
    expect(wrapper.classes()).not.toContain('is-empty')
    expect(wrapper.attributes('style')).toContain('max-width: 220px')
    wrapper.unmount()
  })

  it('shows the placeholder, or the label, when nothing is chosen', () => {
    const empty = mount(TPickerTrigger, { props: { label: 'Branch', placeholder: 'Choose a branch' } })
    expect(empty.find('.t-picker-trigger__text').text()).toBe('Choose a branch')
    expect(empty.attributes('aria-label')).toBe('Choose a branch')
    expect(empty.classes()).toContain('is-empty')
    empty.unmount()
    const bare = mount(TPickerTrigger, { props: { label: 'Branch' } })
    expect(bare.find('.t-picker-trigger__text').text()).toBe('Branch')
    bare.unmount()
  })

  it('passes a menu\'s trigger attributes and the click to the button', async () => {
    const onClick = vi.fn()
    const wrapper = mount(TPickerTrigger, {
      props: { label: 'Project', text: 'A', onClick },
      attrs: { 'aria-haspopup': 'menu', 'aria-expanded': true },
    })
    expect(wrapper.attributes('aria-haspopup')).toBe('menu')
    expect(wrapper.attributes('aria-expanded')).toBe('true')
    ;(wrapper.element as HTMLButtonElement).click()
    expect(onClick).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })

  it('is the model picker\'s quiet trigger', async () => {
    const { default: TComposerModelPicker } = await import('../../src/components/chat/TComposerModelPicker.vue')
    const wrapper = mount(TComposerModelPicker, { props: { models: [{ id: 'a', displayName: 'Opus 5.5' }, { id: 'b', displayName: 'Sonnet 5.5' }], modelValue: 'a' } })
    const trigger = wrapper.find('.t-model-picker__trigger')
    expect(trigger.classes()).toContain('t-picker-trigger')
    expect(trigger.attributes('aria-label')).toMatch(/: Opus 5\.5$/)
    wrapper.unmount()
  })
})
