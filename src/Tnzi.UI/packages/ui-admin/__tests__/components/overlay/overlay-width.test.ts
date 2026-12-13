import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { OVERLAY_WIDTHS, isOverlayWidthPreset, resolveOverlayWidth } from '../../../src/components/overlay/overlay-width'
import TModalShell from '../../../src/components/overlay/TModalShell.vue'

describe('overlay widths', () => {
  it('names four steps', () => {
    expect(OVERLAY_WIDTHS).toEqual({ sm: 440, md: 560, lg: 720, xl: 860 })
  })

  it.each([
    ['sm', 440],
    ['lg', 720],
    [600, 600],
    ['60vw', '60vw'],
  ])('resolves %s to %s', (input, expected) => {
    expect(resolveOverlayWidth(input as never)).toBe(expected)
  })

  it('recognises only the preset names', () => {
    expect(isOverlayWidthPreset('md')).toBe(true)
    expect(isOverlayWidthPreset('toString')).toBe(false)
    expect(isOverlayWidthPreset(560)).toBe(false)
  })

  it('TModalShell sizes itself from a preset', () => {
    const w = mount(TModalShell, {
      props: { show: true, width: 'lg', title: 'T' },
      global: { stubs: { Modal: { name: 'Modal', props: ['show', 'style'], template: '<div><slot /></div>' } } },
    })
    const style = w.findComponent({ name: 'Modal' }).props('style') as Record<string, string>
    expect(style.width).toContain('720px')
  })
})
