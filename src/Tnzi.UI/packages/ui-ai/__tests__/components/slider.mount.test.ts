/**
 * `TSlider`: the track arithmetic (`slider.ts`) and the component mounted (the native range under it, `v-model`
 * while moving and `change` on release, the value words, a `TField`'s id / hint / error). The real keys and a drag
 * are in `__tests__/browser/formPieces.browser.test.ts`.
 */
import { describe, expect, it } from 'vitest'
import { h } from 'vue'
import { mount } from '../support/mini-mount'
import TSlider from '../../src/components/controls/TSlider.vue'
import TField from '../../src/components/controls/TField.vue'
import { sliderPercent, sliderRange, snapSliderValue } from '../../src/components/controls/slider'

describe('slider arithmetic', () => {
  it('keeps a value inside the range and on the nearest stop from min', () => {
    const range = sliderRange(0, 10, 2.5)
    expect([-3, 0, 1.2, 1.3, 9.9, 42].map((v) => snapSliderValue(v, range))).toEqual([0, 0, 0, 2.5, 10, 10])
    expect(snapSliderValue(0.30000000000000004, sliderRange(0, 1, 0.1))).toBe(0.3)
    expect(snapSliderValue(Number.NaN, range)).toBe(0)
  })

  it('counts stops from min, and never past max when the step does not divide the range', () => {
    const range = sliderRange(1, 10, 4)
    expect([1, 2.9, 4, 8, 10].map((v) => snapSliderValue(v, range))).toEqual([1, 1, 5, 9, 9])
  })

  it('takes a reversed range as empty and a step that is not positive as 1', () => {
    expect(sliderRange(5, 2, 0)).toEqual({ min: 5, max: 5, step: 1 })
    expect(sliderRange(0, 10, -2).step).toBe(1)
  })

  it('places the value along the track in percent', () => {
    const range = sliderRange(-50, 50, 1)
    expect([-50, 0, 25, 50, 99].map((v) => sliderPercent(v, range))).toEqual([0, 50, 75, 100, 100])
    expect(sliderPercent(3, sliderRange(3, 3, 1))).toBe(0)
  })
})

describe('TSlider', () => {
  function mountSlider(props: Record<string, unknown>) {
    const wrapper = mount(TSlider, {
      props: { ...props, 'onUpdate:modelValue': (v: number) => void wrapper.setProps({ modelValue: v }) },
    })
    return wrapper
  }

  it('is a native range on the track, with the value in words and the fill where the value is', () => {
    const wrapper = mountSlider({ modelValue: 40, min: 0, max: 200, step: 10, label: 'Volume', formatValue: (v: number) => `${v} dB`, showValue: true })
    const input = wrapper.find('input')
    expect(input.attributes('type')).toBe('range')
    expect(input.attributes('min')).toBe('0')
    expect(input.attributes('max')).toBe('200')
    expect(input.attributes('step')).toBe('10')
    expect((input.element as HTMLInputElement).value).toBe('40')
    expect(input.attributes('aria-label')).toBe('Volume')
    expect(input.attributes('aria-valuetext')).toBe('40 dB')
    expect(wrapper.find('.t-slider__value').text()).toBe('40 dB')
    expect((wrapper.element as HTMLElement).style.getPropertyValue('--_slider-fill')).toBe('20%')
  })

  it('updates the model while moving, on a stop, and says change once let go', async () => {
    const wrapper = mountSlider({ modelValue: 5, min: 0, max: 10, step: 0.5 })
    const input = wrapper.find('input')
    ;(input.element as HTMLInputElement).value = '7.3'
    await input.trigger('input')
    expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([7.5])
    expect(wrapper.emitted('change')).toBeUndefined()
    await input.trigger('change')
    expect(wrapper.emitted('change')).toEqual([[7.5]])
  })

  it('shows a value from outside the range at its end, without rewriting the model on its own', () => {
    const wrapper = mountSlider({ modelValue: 140, min: 0, max: 100 })
    expect((wrapper.find('input').element as HTMLInputElement).value).toBe('100')
    expect(wrapper.find('input').attributes('aria-valuetext')).toBe('100')
    expect(wrapper.emitted('update:modelValue')).toBeUndefined()
  })

  it('is off while disabled, and marked in error on its own or by its field', () => {
    const off = mountSlider({ modelValue: 1, disabled: true, invalid: true })
    expect(off.find('input').attributes('disabled')).toBeDefined()
    expect(off.find('input').attributes('aria-invalid')).toBe('true')
    expect(off.classes()).toContain('is-disabled')
  })

  it('takes its field’s id, hint and error', () => {
    const wrapper = mount(TField, {
      props: { label: 'Threshold', hint: 'Alerts above this', error: 'Too low' },
      slots: { default: () => h(TSlider, { modelValue: 10 }) },
    })
    const input = wrapper.find('input')
    expect(wrapper.find('label').attributes('for')).toBe(input.attributes('id'))
    expect(input.attributes('aria-describedby')).toBeTruthy()
    expect(input.attributes('aria-invalid')).toBe('true')
  })

  it('takes its scope’s size, or its own', () => {
    expect(mountSlider({ modelValue: 0, size: 'lg' }).attributes('data-size')).toBe('lg')
  })
})
