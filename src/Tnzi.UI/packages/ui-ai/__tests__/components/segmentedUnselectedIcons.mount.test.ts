/**
 * TSegmented `iconOnly="unselected"`: the chosen option shows its icon and its
 * label, the others their icon alone with the label as accessible name and
 * tooltip; counts stay visible on every option. Choosing another option moves
 * the label to it.
 */
import { describe, expect, it } from 'vitest'
import { mount } from '../support/mini-mount'
import TSegmented from '../../src/components/layout/TSegmented.vue'

const options = [
  { value: 'files', label: 'Files', icon: 'lucide:folder', count: 12, countLabel: '12 files' },
  { value: 'changes', label: 'Changes', icon: 'lucide:git-compare', count: 3 },
  { value: 'preview', label: 'Preview', icon: 'lucide:eye' },
]

describe('TSegmented iconOnly="unselected"', () => {
  it('spells out the chosen option only, and keeps every count', () => {
    const wrapper = mount(TSegmented, { props: { modelValue: 'files', label: 'Panel', options, iconOnly: 'unselected' } })
    const [files, changes, preview] = wrapper.findAll('[role="radio"]')
    expect(wrapper.classes()).toContain('t-segmented--compact')
    expect(files!.find('.t-segmented__label').text()).toBe('Files')
    expect(files!.attributes('aria-label')).toBeUndefined()
    expect(files!.find('[data-segment-count] [aria-hidden="true"]').text()).toBe('12')

    expect(changes!.find('.t-segmented__label').exists()).toBe(false)
    expect(changes!.attributes('aria-label')).toBe('Changes, 3')
    expect(changes!.find('[data-segment-count]').text()).toBe('3')
    expect(changes!.classes()).toContain('is-icon-count')

    expect(preview!.find('.t-segmented__label').exists()).toBe(false)
    expect(preview!.attributes('aria-label')).toBe('Preview')
    expect(preview!.classes()).toContain('is-icon')
    wrapper.unmount()
  })

  it('moves the label to the newly chosen option', async () => {
    const wrapper = mount(TSegmented, { props: { modelValue: 'files', label: 'Panel', options, iconOnly: 'unselected' } })
    await wrapper.setProps({ modelValue: 'preview' })
    const [files, , preview] = wrapper.findAll('[role="radio"]')
    expect(files!.find('.t-segmented__label').exists()).toBe(false)
    expect(files!.attributes('aria-label')).toBe('Files, 12 files')
    expect(preview!.find('.t-segmented__label').text()).toBe('Preview')
    wrapper.unmount()
  })

  it('leaves the plain iconOnly as it was: no counts drawn, every option an icon', () => {
    const wrapper = mount(TSegmented, { props: { modelValue: 'files', label: 'Panel', options, iconOnly: true } })
    const radios = wrapper.findAll('[role="radio"]')
    expect(radios.every((r) => !r.find('.t-segmented__label').exists())).toBe(true)
    expect(radios.every((r) => !r.find('[data-segment-count]').exists())).toBe(true)
    expect(wrapper.classes()).toContain('t-segmented--icon-only')
    wrapper.unmount()
  })
})
