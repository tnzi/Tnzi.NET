/**
 * `TMobileModelPicker`: the row and chip triggers reading "model · effort",
 * the sheet's two levels (models with one effort row, then the efforts under a
 * back button), the default entries (null meaning default), the rule that the
 * effort is offered whenever the model has at least one level, and 44px rows.
 * The sheet's real motion is the engine's and is not exercised here.
 */
import { describe, expect, it } from 'vitest'
import { defineComponent, h, nextTick } from 'vue'
import { mount, type VueWrapper } from '@vue/test-utils'
import TMobileModelPicker from '../src/components/form/TMobileModelPicker.vue'
import { MOBILE_COMPONENTS } from '../src/components/register'

const MODELS = [
  { id: 'opus', displayName: 'Opus 5.5', description: 'Most capable', efforts: ['low', 'medium', 'high'], defaultEffort: 'medium' },
  { id: 'single', displayName: 'One level', efforts: ['high'] },
  { id: 'plain', displayName: 'Plain' },
]

/* The engine's sheet shows its content only while open; its list item is a tappable row. */
const SheetStub = defineComponent({
  name: 'f7-sheet',
  props: { opened: Boolean },
  setup: (props, { slots }) => () =>
    h('div', { class: 'sheet-modal', 'data-opened': String(props.opened) }, props.opened ? [slots.fixed?.(), slots.default?.()] : []),
})
const ListItemStub = defineComponent({
  name: 'f7-list-item',
  props: { title: [String, Number], after: [String, Number], link: [Boolean, String], disabled: Boolean },
  emits: ['click'],
  setup: (props, { emit, slots }) => () =>
    h('li', { class: 'stub-row', 'data-link': String(props.link), onClick: (e: Event) => emit('click', e) }, [
      slots.media ? h('span', { class: 'stub-media' }, slots.media()) : null,
      h('span', { class: 'stub-title' }, String(props.title ?? '')),
      h('span', { class: 'stub-after' }, String(props.after ?? '')),
    ]),
})
const stubs = { 'f7-sheet': SheetStub, 'f7-list-item': ListItemStub }

function mountPicker(props: Record<string, unknown> = {}) {
  const wrapper: VueWrapper = mount(TMobileModelPicker, {
    props: {
      models: MODELS,
      ...props,
      'onUpdate:modelValue': (v: unknown) => wrapper.setProps({ modelValue: v as string | null }),
      'onUpdate:effort': (v: unknown) => wrapper.setProps({ effort: v as string | null }),
    },
    global: { stubs },
    attachTo: document.body,
  })
  return wrapper
}

const rowKeys = (w: VueWrapper) => w.findAll('[data-picker-item]').map((r) => r.attributes('data-picker-item'))
const sheetOpen = (w: VueWrapper) => w.find('.sheet-modal').attributes('data-opened') === 'true'

describe('TMobileModelPicker triggers', () => {
  it('row: titled "Model", reading "model · effort" on its right, tappable', async () => {
    const w = mountPicker({ modelValue: 'opus', effort: 'high' })
    expect(w.find('.stub-title').text()).toBe('Model')
    expect(w.find('.stub-after').text()).toBe('Opus 5.5 · High')
    expect(w.find('.stub-row').attributes('data-link')).toBe('true')
    expect(MOBILE_COMPONENTS.TMobileModelPicker).toBe(TMobileModelPicker)
    w.unmount()
  })

  it('chip: a pill naming the picker, the model alone when the model offers no efforts', async () => {
    const w = mountPicker({ variant: 'chip', modelValue: 'plain', effort: 'high', class: 'mine' })
    const chip = w.find('button.tnzi-mobile-model-picker__chip')
    expect(chip.text()).toBe('Plain')
    expect(chip.attributes('aria-label')).toBe('Model: Plain')
    expect(chip.classes()).toContain('mine')
    await chip.trigger('click')
    expect(sheetOpen(w)).toBe(true)
    expect(chip.attributes('aria-expanded')).toBe('true')
    w.unmount()
  })

  it('disabled: the trigger does not open the sheet', async () => {
    const w = mountPicker({ variant: 'chip', modelValue: 'opus', disabled: true })
    await w.find('button.tnzi-mobile-model-picker__chip').trigger('click')
    expect(sheetOpen(w)).toBe(false)
    w.unmount()
  })
})

describe('TMobileModelPicker sheet', () => {
  it('lists the models with the current one checked, and one effort row showing the chosen effort', async () => {
    const w = mountPicker({ modelValue: 'opus', effort: 'low' })
    await w.find('.stub-row').trigger('click')
    expect(rowKeys(w)).toEqual(['model:opus', 'model:single', 'model:plain'])
    expect(w.find('[data-picker-item="model:opus"]').attributes('aria-checked')).toBe('true')
    expect(w.find('[data-picker-item="model:opus"] .tnzi-mobile-model-picker__desc').text()).toBe('Most capable')
    expect(w.find('[data-effort-row]').text()).toContain('Thinking effort')
    expect(w.find('[data-effort-row] .tnzi-mobile-model-picker__value').text()).toBe('Low')
    expect(w.find('.tnzi-mobile-segmented').exists()).toBe(false)
    w.unmount()
  })

  it('the effort row opens the efforts as their own level under a back button; back returns', async () => {
    const w = mountPicker({ modelValue: 'opus', effort: 'low' })
    await w.find('.stub-row').trigger('click')
    await w.find('[data-effort-row]').trigger('click')
    expect(rowKeys(w)).toEqual(['effort:low', 'effort:medium', 'effort:high'])
    expect(w.find('.tnzi-mobile-model-picker__title').text()).toBe('Thinking effort')
    expect(w.find('[data-picker-item="effort:medium"] .tnzi-mobile-model-picker__tag').text()).toBe('Default')
    expect(w.find('[data-picker-item="effort:high"] .tnzi-mobile-model-picker__desc').text()).toBe('Thinks longer before answering harder questions')
    expect(w.find('[data-picker-item="effort:low"]').attributes('aria-checked')).toBe('true')
    await w.find('.tnzi-mobile-model-picker__back').trigger('click')
    expect(rowKeys(w)).toEqual(['model:opus', 'model:single', 'model:plain'])
    w.unmount()
  })

  it('picking an effort emits it, closes the sheet and the trigger follows', async () => {
    const w = mountPicker({ modelValue: 'opus', effort: 'low' })
    await w.find('.stub-row').trigger('click')
    await w.find('[data-effort-row]').trigger('click')
    await w.find('[data-picker-item="effort:high"]').trigger('click')
    await nextTick()
    expect(w.emitted('update:effort')).toEqual([['high']])
    expect(sheetOpen(w)).toBe(false)
    expect(w.find('.stub-after').text()).toBe('Opus 5.5 · High')
    w.unmount()
  })

  it('offers the effort whenever the model has at least one level, even one with no default', async () => {
    const one = mountPicker({ modelValue: 'single' })
    await one.find('.stub-row').trigger('click')
    expect(one.find('[data-effort-row]').exists()).toBe(true)
    one.unmount()
    const none = mountPicker({ modelValue: 'plain' })
    await none.find('.stub-row').trigger('click')
    expect(none.find('[data-effort-row]').exists()).toBe(false)
    none.unmount()
  })

  it('a single model with efforts opens straight on the efforts, with no back button', async () => {
    const w = mountPicker({ models: [MODELS[0]] })
    await w.find('.stub-row').trigger('click')
    expect(rowKeys(w)).toEqual(['effort:low', 'effort:medium', 'effort:high'])
    expect(w.find('.tnzi-mobile-model-picker__back').exists()).toBe(false)
    w.unmount()
  })
})

describe('TMobileModelPicker default entries', () => {
  const defaults = { defaultModelLabel: 'Default model', defaultModelId: 'opus', effortDefault: true }

  it('null is the default model: first, checked, naming the model it stands for, offering its efforts', async () => {
    const w = mountPicker(defaults)
    expect(w.find('.stub-after').text()).toBe('Default model')
    await w.find('.stub-row').trigger('click')
    expect(rowKeys(w)[0]).toBe('model-default')
    expect(w.find('[data-picker-item="model-default"]').attributes('aria-checked')).toBe('true')
    expect(w.find('[data-picker-item="model-default"] .tnzi-mobile-model-picker__desc').text()).toBe('Opus 5.5')
    expect(w.find('[data-effort-row] .tnzi-mobile-model-picker__value').text()).toBe('Model default')
    await w.find('[data-effort-row]').trigger('click')
    expect(rowKeys(w)).toEqual(['effort-default', 'effort:low', 'effort:medium', 'effort:high'])
    expect(w.find('[data-picker-item="effort-default"]').attributes('aria-checked')).toBe('true')
    expect(w.find('[data-picker-item="effort-default"] .tnzi-mobile-model-picker__desc').text()).toBe('Medium')
    w.unmount()
  })

  it('picking the default entries emits null', async () => {
    const w = mountPicker({ ...defaults, modelValue: 'opus', effort: 'high' })
    await w.find('.stub-row').trigger('click')
    await w.find('[data-effort-row]').trigger('click')
    await w.find('[data-picker-item="effort-default"]').trigger('click')
    expect(w.emitted('update:effort')).toEqual([[null]])
    await w.find('.stub-row').trigger('click')
    await w.find('[data-picker-item="model-default"]').trigger('click')
    expect(w.emitted('update:modelValue')).toEqual([[null]])
    w.unmount()
  })
})

describe('TMobileModelPicker in a list', () => {
  /* A list of rows as the engine draws it: a <ul> whose children are the rows. */
  function mountInList(slots: Record<string, () => unknown> = {}) {
    const Host = defineComponent({
      setup: () => () =>
        h('ul', { class: 'stub-list' }, [
          h('li', { class: 'sibling' }, 'Theme'),
          h(TMobileModelPicker, { models: MODELS, modelValue: 'opus' }, slots),
        ]),
    })
    return mount(Host, { global: { stubs }, attachTo: document.body })
  }

  it("the row's sheet is inside its own <li>, so the list's rows are its only children", async () => {
    const w = mountInList()
    await nextTick()
    const list = w.find('ul.stub-list').element
    const elements = Array.from(list.children)
    expect(elements.map((e) => e.tagName)).toEqual(['LI', 'LI'])
    expect(list.lastElementChild?.classList.contains('stub-row')).toBe(true)
    expect(w.find('li.stub-row .sheet-modal').exists()).toBe(true)

    await w.find('li.stub-row').trigger('click')
    expect(w.find('li.stub-row .sheet-modal').attributes('data-opened')).toBe('true')
    w.unmount()
  })

  it("#media is the row's leading icon, so it lines up with sibling rows that have one", async () => {
    const w = mountInList({ media: () => h('i', { class: 'my-icon' }) })
    await nextTick()
    expect(w.find('li.stub-row .stub-media .my-icon').exists()).toBe(true)
    w.unmount()
  })

  it('the chip keeps its sheet beside it and has no media', async () => {
    const w = mountPicker({ variant: 'chip', modelValue: 'opus' })
    expect(w.find('.stub-media').exists()).toBe(false)
    expect(w.find('button.tnzi-mobile-model-picker__chip .sheet-modal').exists()).toBe(false)
    expect(w.find('.sheet-modal').exists()).toBe(true)
    w.unmount()
  })
})
