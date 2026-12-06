/**
 * `TMobileChips`: the choice (one, or several toggled), the pills as pressed
 * buttons in a named group, counts, disabled pills, and the sideways scroll
 * that brings a chosen pill into view. The row under a real finger is in
 * `browser/chips.browser.test.ts`.
 */
import { describe, expect, it } from 'vitest'
import { nextTick } from 'vue'
import { mount } from '@vue/test-utils'
import TMobileChips from '../src/components/form/TMobileChips.vue'
import { MOBILE_COMPONENTS } from '../src/components/register'
import { chipsAfterPress, isChipChosen, scrollLeftToShow } from '../src/headless/chips'

const options = [
  { label: 'All', value: 'all' },
  { label: 'AI coding tools', value: 'tools', count: 5 },
  { label: 'Chips', value: 'chips', count: 0 },
  { label: 'Archived', value: 'old', disabled: true },
]

describe('chips rules', () => {
  it('one choice takes the value; several toggle it in a new array', () => {
    expect(chipsAfterPress('all', 'tools', false)).toBe('tools')
    expect(chipsAfterPress('tools', 'tools', false)).toBe('tools')
    const before = ['a'] as const
    const after = chipsAfterPress(before, 'b', true)
    expect(after).toEqual(['a', 'b'])
    expect(before).toEqual(['a'])
    expect(chipsAfterPress(['a', 'b'], 'a', true)).toEqual(['b'])
    expect(chipsAfterPress(null, 'a', true)).toEqual(['a'])
    expect(chipsAfterPress('x', 'a', true)).toEqual(['x', 'a'])
    expect(isChipChosen(['a', 2], 2)).toBe(true)
    expect(isChipChosen('a', 'b')).toBe(false)
  })

  it('scrolls a pill into view as little as needed, clear of the edges', () => {
    const row = { left: 0, right: 390 }
    expect(scrollLeftToShow(row, { left: 100, right: 180 }, 0, 16)).toBeNull()
    expect(scrollLeftToShow(row, { left: 350, right: 430 }, 0, 16)).toBe(56)
    expect(scrollLeftToShow(row, { left: -40, right: 40 }, 200, 16)).toBe(144)
    expect(scrollLeftToShow(row, { left: -40, right: 40 }, 20, 16)).toBe(0)
  })
})

describe('TMobileChips', () => {
  it('is a named group of pressed buttons with counts; one choice by default', async () => {
    const wrapper = mount(TMobileChips, {
      props: { options, label: 'Topics', modelValue: 'all', 'onUpdate:modelValue': (v: unknown) => wrapper.setProps({ modelValue: v as string }) },
    })
    expect(wrapper.attributes('role')).toBe('group')
    expect(wrapper.attributes('aria-label')).toBe('Topics')
    const pills = wrapper.findAll('button')
    expect(pills.map((p) => p.attributes('aria-pressed'))).toEqual(['true', 'false', 'false', 'false'])
    expect(pills[1]!.find('.tnzi-mobile-chip__count').text()).toBe('5')
    expect(pills[2]!.find('.tnzi-mobile-chip__count').text()).toBe('0')
    expect(pills[0]!.find('.tnzi-mobile-chip__count').exists()).toBe(false)
    await pills[1]!.trigger('click')
    expect(wrapper.props('modelValue')).toBe('tools')
    expect(wrapper.findAll('button')[1]!.attributes('aria-pressed')).toBe('true')
    expect(pills[3]!.attributes('disabled')).toBeDefined()
    expect(MOBILE_COMPONENTS.TMobileChips).toBe(TMobileChips)
  })

  it('toggles several with multiple', async () => {
    const wrapper = mount(TMobileChips, {
      props: { options, label: 'Topics', multiple: true, modelValue: ['tools'], 'onUpdate:modelValue': (v: unknown) => wrapper.setProps({ modelValue: v as string[] }) },
    })
    await wrapper.findAll('button')[2]!.trigger('click')
    expect(wrapper.props('modelValue')).toEqual(['tools', 'chips'])
    await wrapper.findAll('button')[1]!.trigger('click')
    expect(wrapper.props('modelValue')).toEqual(['chips'])
  })

  it('scrolls the row (only the row) to a chosen pill out of view', async () => {
    const wrapper = mount(TMobileChips, { props: { options, label: 'Topics', modelValue: 'all', inset: 12 }, attachTo: document.body })
    const row = wrapper.element as HTMLElement
    const calls: ScrollToOptions[] = []
    row.scrollTo = ((options: ScrollToOptions) => void calls.push(options)) as typeof row.scrollTo
    row.getBoundingClientRect = () => ({ left: 0, right: 300 }) as DOMRect
    const last = wrapper.findAll('button')[2]!.element as HTMLElement
    last.getBoundingClientRect = () => ({ left: 280, right: 360 }) as DOMRect
    expect(row.getAttribute('style')).toContain('--tnzi-mobile-chips-inset: 12px')
    await wrapper.setProps({ modelValue: 'chips' })
    await nextTick()
    expect(calls).toEqual([{ left: 72, behavior: 'smooth' }])
    wrapper.unmount()
  })
})
