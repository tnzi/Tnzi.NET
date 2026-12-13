/**
 * The pieces added for content pages, mounted: `TButton`'s `iconEnd`, `TField`'s
 * `tip` and `#label-end`, `TTagInput`, `TInputNumber`, `TSwatchPicker`, `TCarousel`
 * and `TImage` (with and without an image cache). Layout, real focus and touch
 * are in `__tests__/browser/formPieces.browser.test.ts`.
 */
import { describe, expect, it, vi } from 'vitest'
import { h, nextTick, ref } from 'vue'
import { mount } from '../support/mini-mount'
import TButton from '../../src/components/controls/TButton.vue'
import TField from '../../src/components/controls/TField.vue'
import TTagInput from '../../src/components/controls/TTagInput.vue'
import TInputNumber from '../../src/components/controls/TInputNumber.vue'
import TSwatchPicker from '../../src/components/controls/TSwatchPicker.vue'
import TImage from '../../src/components/controls/TImage.vue'
import TCarousel from '../../src/components/layout/TCarousel.vue'
import { createImageCache } from '../../src/headless/image-cache'
import { IMAGE_CACHE_KEY } from '../../src/headless/image-cache-context'

const settle = () => new Promise((r) => setTimeout(r, 0))

describe('TButton iconEnd', () => {
  it('draws an icon after the label, beside the leading one', () => {
    const wrapper = mount(TButton, { props: { icon: 'lucide:clock', iconEnd: 'lucide:chevron-down' }, slots: { default: () => 'Today 13:45' } })
    const children = wrapper.element!.children
    expect(children[0]!.classList.contains('t-button__icon')).toBe(true)
    expect(children[1]!.classList.contains('t-button__label')).toBe(true)
    expect(children[2]!.hasAttribute('data-button-icon-end')).toBe(true)
  })

  it('draws nothing after the label by default', () => {
    const wrapper = mount(TButton, { slots: { default: () => 'Save' } })
    expect(wrapper.find('[data-button-icon-end]').exists()).toBe(false)
  })
})

describe('TField tip', () => {
  it('puts the info button beside the label, outside the <label>', () => {
    const wrapper = mount(TField, {
      props: { label: 'Sources', tip: 'Only these sites are searched.' },
      slots: { default: ({ id }: { id: string }) => h('input', { id }) },
    })
    const row = wrapper.find('.t-field__label-row')
    expect(row.exists()).toBe(true)
    expect(row.find('label').text()).toBe('Sources')
    expect(row.find('label [data-info-tip-button]').exists()).toBe(false)
    expect(row.find('[data-info-tip-button]').exists()).toBe(true)
    expect(row.find('label').attributes('for')).toBe(wrapper.find('input').attributes('id'))
  })

  it('takes anything in #label-end, and keeps the plain label without either', () => {
    const withSlot = mount(TField, { props: { label: 'Name' }, slots: { 'label-end': () => h('span', { class: 'optional' }, 'Optional') } })
    expect(withSlot.find('.t-field__label-row .optional').exists()).toBe(true)
    const plain = mount(TField, { props: { label: 'Name' } })
    expect(plain.find('.t-field__label-row').exists()).toBe(false)
    expect(plain.find('label.t-field__label').exists()).toBe(true)
  })
})

describe('TTagInput', () => {
  function mountTags(props: Record<string, unknown> = {}) {
    const model = ref<string[]>((props.modelValue as string[]) ?? [])
    const wrapper = mount(TTagInput, {
      props: { ...props, modelValue: model.value, 'onUpdate:modelValue': (v: string[]) => { model.value = v; void wrapper.setProps({ modelValue: v }) } },
    })
    return { wrapper, model, input: wrapper.find('input') }
  }

  it('adds on Enter and on a comma, and removes the last on Backspace in an empty field', async () => {
    const { wrapper, model, input } = mountTags()
    await input.setValue('rust')
    await input.trigger('keydown', { key: 'Enter' })
    await input.setValue('go')
    await input.trigger('keydown', { key: ',' })
    expect(model.value).toEqual(['rust', 'go'])
    expect((input.element as HTMLInputElement).value).toBe('')
    await input.trigger('keydown', { key: 'Backspace' })
    expect(model.value).toEqual(['rust'])
    wrapper.unmount()
  })

  it('adds every piece of a paste that holds separators', async () => {
    const { wrapper, model, input } = mountTags()
    const event = new Event('paste', { bubbles: true, cancelable: true }) as ClipboardEvent
    Object.defineProperty(event, 'clipboardData', { value: { getData: () => 'a.com, b.com\nc.com' } })
    input.element.dispatchEvent(event)
    await nextTick()
    expect(event.defaultPrevented).toBe(true)
    expect(model.value).toEqual(['a.com', 'b.com', 'c.com'])
    wrapper.unmount()
  })

  it('refuses with a reason, keeps the refused text, and fires reject', async () => {
    const { wrapper, model, input } = mountTags({ modelValue: ['rust'], max: 2, validate: (v: string) => (v.length < 2 ? 'Too short' : null) })
    await input.setValue('Rust')
    await input.trigger('keydown', { key: 'Enter' })
    expect(model.value).toEqual(['rust'])
    expect(wrapper.find('[data-tag-message]').text()).toBe('"Rust" is already in the list')
    expect((input.element as HTMLInputElement).value).toBe('Rust')
    expect(input.attributes('aria-describedby')).toBe(wrapper.find('[data-tag-message]').attributes('id'))
    await input.setValue('x')
    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.find('[data-tag-message]').text()).toBe('Too short')
    await input.setValue('go')
    await input.trigger('keydown', { key: 'Enter' })
    await input.setValue('zig')
    await input.trigger('keydown', { key: 'Enter' })
    expect(model.value).toEqual(['rust', 'go'])
    expect(wrapper.find('[data-tag-message]').text()).toBe('Up to 2 items')
    expect(wrapper.emitted('reject')).toHaveLength(3)
    wrapper.unmount()
  })

  it('removes a tag with its button, and marks a tag already in the list that fails the check', async () => {
    const { wrapper, model } = mountTags({ modelValue: ['ok.com', 'bad'], validate: (v: string) => (v.includes('.') ? null : 'Not a domain') })
    const tags = wrapper.findAll('[data-tag]')
    expect(tags[1]!.classes()).toContain('is-invalid')
    expect(tags[1]!.find('.sr-only').text()).toBe('Not a domain')
    expect(tags[0]!.find('[data-tag-remove]').attributes('aria-label')).toBe('Remove ok.com')
    await tags[0]!.find('[data-tag-remove]').trigger('click')
    expect(model.value).toEqual(['bad'])
    wrapper.unmount()
  })

  it('shows each tag by its label (function or map) while the model keeps the values', async () => {
    const names: Record<string, string> = { 'u-1': 'Alice', 'u-2': 'Bob' }
    const { wrapper, model, input } = mountTags({ modelValue: ['u-1', 'u-2', 'u-9'], labels: names })
    const tags = wrapper.findAll('[data-tag]')
    expect(tags.map((t) => t.find('.t-tag-input__text').text())).toEqual(['Alice', 'Bob', 'u-9'])
    expect(tags.map((t) => t.attributes('data-tag'))).toEqual(['u-1', 'u-2', 'u-9'])
    expect(tags[0]!.attributes('title')).toBe('u-1')
    expect(tags[2]!.attributes('title')).toBeUndefined()
    expect(tags[0]!.find('[data-tag-remove]').attributes('aria-label')).toBe('Remove Alice')
    await input.setValue('U-1')
    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.find('[data-tag-message]').text()).toBe('"Alice" is already in the list')
    expect(wrapper.emitted('reject')![0]![0]).toEqual([expect.objectContaining({ value: 'U-1', reason: 'duplicate' })])
    await tags[1]!.find('[data-tag-remove]').trigger('click')
    expect(model.value).toEqual(['u-1', 'u-9'])
    wrapper.unmount()

    const byFunction = mountTags({ modelValue: ['de', 'fr'], labels: (v: string) => (v === 'de' ? 'German' : null) })
    expect(byFunction.wrapper.findAll('.t-tag-input__text').map((t) => t.text())).toEqual(['German', 'fr'])
    byFunction.wrapper.unmount()
  })

  it('leaves Enter in an empty field to the form, and puts attributes on the field', async () => {
    const wrapper = mount(TTagInput, { props: { modelValue: [] }, attrs: { id: 'kw', class: 'outer', 'aria-label': 'Keywords' } })
    const input = wrapper.find('input')
    expect(input.attributes('id')).toBe('kw')
    expect(input.attributes('aria-label')).toBe('Keywords')
    expect(wrapper.classes()).toContain('outer')
    const enter = new KeyboardEvent('keydown', { key: 'Enter', cancelable: true })
    input.element.dispatchEvent(enter)
    expect(enter.defaultPrevented).toBe(false)
  })
})

describe('TInputNumber', () => {
  function mountNumber(props: Record<string, unknown>) {
    const wrapper = mount(TInputNumber, {
      props: { ...props, 'onUpdate:modelValue': (v: number | null) => void wrapper.setProps({ modelValue: v }) },
    })
    return wrapper
  }

  it('steps with the buttons and the keys, and disables a button at its end', async () => {
    const wrapper = mountNumber({ modelValue: 4, min: 1, max: 5 })
    await wrapper.find('[data-step-up]').trigger('click')
    expect(wrapper.props('modelValue')).toBe(5)
    expect(wrapper.find('[data-step-up]').attributes('disabled')).toBeDefined()
    const field = wrapper.find('input')
    expect(field.attributes('role')).toBe('spinbutton')
    expect(field.attributes('aria-valuenow')).toBe('5')
    await field.trigger('keydown', { key: 'ArrowDown' })
    expect(wrapper.props('modelValue')).toBe(4)
    await field.trigger('keydown', { key: 'Home' })
    expect(wrapper.props('modelValue')).toBe(1)
    await field.trigger('keydown', { key: 'PageUp' })
    expect(wrapper.props('modelValue')).toBe(5)
  })

  it('reads typed text on blur, bounded; puts the value back for text that is no number', async () => {
    const wrapper = mountNumber({ modelValue: 3, min: 0, max: 10 })
    const field = wrapper.find('input')
    await field.setValue('42')
    await field.trigger('blur')
    expect(wrapper.props('modelValue')).toBe(10)
    await field.setValue('abc')
    await field.trigger('blur')
    expect(wrapper.props('modelValue')).toBe(10)
    expect((field.element as HTMLInputElement).value).toBe('10')
    await field.setValue('')
    await field.trigger('blur')
    expect(wrapper.props('modelValue')).toBeNull()
  })

  it('keeps the value when emptied if required, and names its buttons and unit', async () => {
    const wrapper = mountNumber({ modelValue: 3, required: true, unit: 'articles' })
    const field = wrapper.find('input')
    await field.setValue('')
    await field.trigger('blur')
    expect(wrapper.props('modelValue')).toBe(3)
    expect(field.attributes('aria-valuetext')).toBe('3 articles')
    expect(wrapper.find('[data-step-up]').attributes('aria-label')).toBe('Increase')
    expect(wrapper.find('[data-step-down]').attributes('tabindex')).toBe('-1')
  })
})

describe('TSwatchPicker', () => {
  const options = [
    { value: 'red', label: 'Red', color: '#e5484d' },
    { value: 'teal', label: 'Teal', color: '#12a594' },
    { value: 'gold', label: 'Gold', color: '#ffc53d', checkColor: '#000' },
  ]

  it('is a named radio group, one tab stop, the arrows moving the choice', async () => {
    const wrapper = mount(TSwatchPicker, {
      props: { options, label: 'Colour', modelValue: 'teal', 'onUpdate:modelValue': (v: string) => void wrapper.setProps({ modelValue: v }) },
    })
    expect(wrapper.attributes('role')).toBe('radiogroup')
    expect(wrapper.attributes('aria-label')).toBe('Colour')
    const radios = wrapper.findAll('[role="radio"]')
    expect(radios.map((r) => r.attributes('aria-label'))).toEqual(['Red', 'Teal', 'Gold'])
    expect(radios.map((r) => r.attributes('tabindex'))).toEqual(['-1', '0', '-1'])
    expect(radios[1]!.attributes('aria-checked')).toBe('true')
    await radios[1]!.trigger('keydown', { key: 'ArrowRight' })
    expect(wrapper.props('modelValue')).toBe('gold')
    await wrapper.findAll('[role="radio"]')[2]!.trigger('keydown', { key: 'ArrowRight' })
    expect(wrapper.props('modelValue')).toBe('red')
    await wrapper.findAll('[role="radio"]')[0]!.trigger('keydown', { key: 'End' })
    expect(wrapper.props('modelValue')).toBe('gold')
    wrapper.unmount()
  })
})

describe('TCarousel', () => {
  function mountCarousel(count = 3) {
    const items = Array.from({ length: count }, (_, i) => ({ id: `s${i}`, title: `Story ${i + 1}` }))
    const wrapper = mount(TCarousel, {
      props: {
        items,
        label: 'Top stories',
        itemKey: (item: { id: string }) => item.id,
        index: 0,
        'onUpdate:index': (v: number) => void wrapper.setProps({ index: v }),
      },
      slots: { slide: ({ item }: { item: { title: string } }) => h('a', { href: '#' }, item.title) },
    })
    return wrapper
  }

  it('is a named carousel region; slides say "n of m" and hidden ones are inert', () => {
    const wrapper = mountCarousel()
    expect(wrapper.attributes('aria-roledescription')).toBe('Carousel')
    expect(wrapper.attributes('aria-label')).toBe('Top stories')
    const slides = wrapper.findAll('[data-carousel-slide]')
    expect(slides.map((s) => s.attributes('aria-label'))).toEqual(['1 of 3', '2 of 3', '3 of 3'])
    expect(slides[0]!.attributes('aria-hidden')).toBeUndefined()
    expect(slides[1]!.attributes('aria-hidden')).toBe('true')
    expect(slides[1]!.attributes('inert')).toBeDefined()
    expect(slides[0]!.attributes('inert')).toBeUndefined()
  })

  it('steps with the arrows, the dots and the keys, and stops at the ends', async () => {
    const wrapper = mountCarousel()
    expect(wrapper.find('[data-carousel-prev]').attributes('aria-disabled')).toBe('true')
    await wrapper.find('[data-carousel-prev]').trigger('click')
    expect(wrapper.props('index')).toBe(0)
    await wrapper.find('[data-carousel-next]').trigger('click')
    expect(wrapper.props('index')).toBe(1)
    await wrapper.findAll('[data-carousel-dot]')[2]!.trigger('click')
    expect(wrapper.props('index')).toBe(2)
    expect(wrapper.findAll('[data-carousel-dot]')[2]!.attributes('aria-current')).toBe('true')
    expect(wrapper.find('[data-carousel-next]').attributes('aria-disabled')).toBe('true')
    await wrapper.trigger('keydown', { key: 'Home' })
    expect(wrapper.props('index')).toBe(0)
    await wrapper.trigger('keydown', { key: 'ArrowRight' })
    expect(wrapper.props('index')).toBe(1)
    await wrapper.trigger('keydown', { key: 'End' })
    expect(wrapper.props('index')).toBe(2)
    expect(wrapper.findAll('[data-carousel-dot]').map((d) => d.attributes('aria-label'))).toEqual(['Slide 1', 'Slide 2', 'Slide 3'])
  })

  it('has no arrows or dots for one slide', () => {
    const wrapper = mountCarousel(1)
    expect(wrapper.find('[data-carousel-next]').exists()).toBe(false)
    expect(wrapper.find('[data-carousel-dot]').exists()).toBe(false)
  })
})

describe('TImage', () => {
  it('is a plain <img> without a cache', () => {
    const wrapper = mount(TImage, { props: { src: '/public/logo.png', alt: 'Logo', fit: 'contain', position: '50% 20%', ratio: '16 / 9' } })
    const img = wrapper.find('img')
    expect(img.attributes('src')).toBe('/public/logo.png')
    expect(img.attributes('loading')).toBe('lazy')
    expect(img.attributes('style')).toContain('object-fit: contain')
    expect(img.attributes('style')).toContain('object-position: 50% 20%')
    expect(wrapper.attributes('style')).toContain('aspect-ratio: 16 / 9')
  })

  it('loads through the cache in scope, holds the URL while mounted and gives it back on unmount', async () => {
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:test/logo')
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {})
    const load = vi.fn(async () => new Blob(['png']))
    const cache = createImageCache({ load, keepUnused: 0 })
    const wrapper = mount(TImage, { props: { src: '/api/projects/1/logo', alt: 'Project', lazy: false }, provide: [[IMAGE_CACHE_KEY, cache]] })
    await settle()
    expect(load).toHaveBeenCalledWith('/api/projects/1/logo', expect.any(AbortSignal))
    expect(wrapper.find('img').attributes('src')).toBe('blob:test/logo')
    expect(revoke).not.toHaveBeenCalled()
    wrapper.unmount()
    expect(revoke).toHaveBeenCalledWith('blob:test/logo')
    vi.restoreAllMocks()
  })

  it('shows the error state for a picture that cannot be had, and after the cache is cleared', async () => {
    const failing = createImageCache({ load: async () => null })
    const failed = mount(TImage, { props: { src: '/x', alt: 'X', lazy: false, cache: failing } })
    await settle()
    expect(failed.attributes('data-state')).toBe('error')
    expect(failed.emitted('error')).toHaveLength(1)

    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:test/y')
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {})
    const cache = createImageCache({ load: async () => new Blob(['y']) })
    const shown = mount(TImage, { props: { src: '/y', alt: 'Y', lazy: false, cache } })
    await settle()
    expect(shown.find('img').exists()).toBe(true)
    cache.clear()
    await nextTick()
    expect(shown.find('img').exists()).toBe(false)
    expect(shown.attributes('data-state')).toBe('error')
    vi.restoreAllMocks()
  })

  it('waits for the viewport when lazy', async () => {
    const observed: Element[] = []
    let notify: ((records: { isIntersecting: boolean }[]) => void) | null = null
    vi.stubGlobal('IntersectionObserver', class {
      constructor(callback: (records: { isIntersecting: boolean }[]) => void) {
        notify = callback
      }
      observe(el: Element) { observed.push(el) }
      disconnect() {}
    })
    const load = vi.fn(async () => 'https://cdn.example/a.png')
    const cache = createImageCache({ load })
    const wrapper = mount(TImage, { props: { src: '/a', alt: 'A', cache } })
    await settle()
    expect(load).not.toHaveBeenCalled()
    expect(observed).toHaveLength(1)
    notify!([{ isIntersecting: true }])
    await settle()
    expect(load).toHaveBeenCalledTimes(1)
    expect(wrapper.find('img').attributes('src')).toBe('https://cdn.example/a.png')
    vi.unstubAllGlobals()
  })
})

describe('TTagInput without keydown', () => {
  it('turns a separator that arrives only as input (an Android keyboard) into a tag', async () => {
    const wrapper = mount(TTagInput, {
      props: { modelValue: ['rust'], 'onUpdate:modelValue': (v: string[]) => void wrapper.setProps({ modelValue: v }) },
    })
    const input = wrapper.find('input')
    await input.setValue('go,zi')
    expect(wrapper.props('modelValue')).toEqual(['rust', 'go'])
    expect((input.element as HTMLInputElement).value).toBe('zi')
    // Refused: the separator is dropped and the text stays to be corrected.
    await input.setValue('rust,')
    expect(wrapper.props('modelValue')).toEqual(['rust', 'go'])
    expect((input.element as HTMLInputElement).value).toBe('rust')
    wrapper.unmount()
  })
})
