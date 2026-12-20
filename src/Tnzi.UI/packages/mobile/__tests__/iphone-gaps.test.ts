/**
 * Problems found running a phone app on iPhone: navbar items appearing after
 * mount, a title arriving late, a sheet header pushing the body past the
 * sheet, attributes not reaching inputs and buttons, the page sheet's close
 * button, reordering helpers.
 */
import { describe, expect, it, vi } from 'vitest'
import { createCommentVNode, createTextVNode, defineComponent, Fragment, h, nextTick, provide, ref } from 'vue'
import { mount } from '@vue/test-utils'
import TMobileNavbar from '../src/components/shell/TMobileNavbar.vue'
import TMobileNavbarButton from '../src/components/shell/TMobileNavbarButton.vue'
import TMobilePage from '../src/components/shell/TMobilePage.vue'
import TMobileSheet from '../src/components/overlay/TMobileSheet.vue'
import TMobileInput from '../src/components/form/TMobileInput.vue'
import { slotContentCount } from '../src/components/slot-content'
import { splitFieldAttrs, syncElementAttrs } from '../src/components/field-attrs'
import { moveItem } from '../src/headless/move-item'
import { MOBILE_VIEW_KEY, type MobileViewContext } from '../src/headless/mobile-shell'
import * as shell from '../src/engine/shell'

const slotted = (name: string, slotNames: string[], tag = 'div') => defineComponent({
  name,
  inheritAttrs: true,
  setup: (_, { slots }) => () => h(tag, { 'data-engine': name }, slotNames.flatMap(n => (slots[n] ? [h('div', { 'data-slot': n }, slots[n]!())] : []))),
})

describe('slotContentCount', () => {
  it('counts what renders, not comments left by false v-ifs', () => {
    expect(slotContentCount(undefined)).toBe(0)
    expect(slotContentCount(() => [createCommentVNode('v-if'), h(Fragment, [createCommentVNode('v-if'), createTextVNode('  ')])])).toBe(0)
    expect(slotContentCount(() => [h(Fragment, [h('b'), createTextVNode('x')])])).toBe(2)
    const Empty = defineComponent({ setup: () => () => null })
    expect(slotContentCount(() => [h(Empty), h(Empty)])).toBe(2)
  })
})

describe('TMobileNavbar', () => {
  const stubs = { 'f7-navbar': slotted('f7-navbar', ['left', 'right', 'default']) }

  it('shows right items that appear after mount, and hides the side once they are gone', async () => {
    const show = ref(false)
    const Host = defineComponent({
      setup: () => () => h(TMobileNavbar, { title: 'T' }, { right: () => (show.value ? [h('button', { class: 'late' }, 'x')] : []) }),
    })
    const w = mount(Host, { global: { stubs } })
    expect(w.find('.late').exists()).toBe(false)
    expect(w.find('.tnzi-mobile-navbar').classes()).toContain('tnzi-mobile-navbar--no-right')
    show.value = true
    await nextTick()
    expect(w.find('.late').exists()).toBe(true)
    expect(w.find('.tnzi-mobile-navbar').classes()).not.toContain('tnzi-mobile-navbar--no-right')
    show.value = false
    await nextTick()
    expect(w.find('.tnzi-mobile-navbar').classes()).toContain('tnzi-mobile-navbar--no-right')
  })

  it('lays the bar out again when the title arrives late', async () => {
    const size = vi.spyOn(shell, 'sizeNavbar').mockImplementation(() => {})
    const w = mount(TMobileNavbar, { props: { title: '' }, global: { stubs } })
    expect(size).not.toHaveBeenCalled()
    await w.setProps({ title: 'Loaded title' })
    expect(size).toHaveBeenCalledTimes(1)
    await w.setProps({ subtitle: 'sub' })
    expect(size).toHaveBeenCalledTimes(2)
    size.mockRestore()
  })
})

describe('TMobilePage in a page sheet', () => {
  const stubs = {
    'f7-page': slotted('f7-page', ['fixed', 'default']),
    'f7-navbar': slotted('f7-navbar', ['left', 'right', 'default']),
    'f7-link': defineComponent({ name: 'f7-link', emits: ['click'], setup: (_, { slots, emit }) => () => h('a', { onClick: (e: MouseEvent) => emit('click', e) }, slots.default?.()) }),
  }
  const inSheet = (context: MobileViewContext, pageProps: Record<string, unknown> = {}, slots: Record<string, () => unknown> = {}) => defineComponent({
    setup() {
      provide(MOBILE_VIEW_KEY, context)
      return () => h(TMobilePage, { title: 'Settings', backLink: false, ...pageProps }, slots)
    },
  })

  it('the root page shows a Done button that closes the sheet', async () => {
    const close = vi.fn()
    const w = mount(inSheet({ isRoot: () => true, presentation: 'sheet', close }), { global: { stubs } })
    const button = w.find('.tnzi-mobile-page__close')
    expect(button.exists()).toBe(true)
    expect(button.text()).toBe('Done')
    await button.trigger('click')
    expect(close).toHaveBeenCalled()
  })

  it('no close button in the main view, with false, or when the page has its own right items', () => {
    const close = vi.fn()
    expect(mount(inSheet({ isRoot: () => true, presentation: 'main' }), { global: { stubs } }).find('.tnzi-mobile-page__close').exists()).toBe(false)
    expect(mount(inSheet({ isRoot: () => true, presentation: 'sheet', close }, { closeButton: false }), { global: { stubs } }).find('.tnzi-mobile-page__close').exists()).toBe(false)
    expect(mount(inSheet({ isRoot: () => true, presentation: 'sheet', close }, {}, { 'navbar-right': () => h('i', 'x') }), { global: { stubs } }).find('.tnzi-mobile-page__close').exists()).toBe(false)
  })
})

describe('TMobileSheet header', () => {
  it('sits in the inner box with the body, so both share the sheet height', () => {
    const SheetStub = defineComponent({
      name: 'f7-sheet',
      setup: (_, { slots }) => () => h('div', { class: 'sheet-modal' }, [slots.fixed?.(), h('div', { class: 'sheet-modal-inner' }, slots.default?.())]),
    })
    const w = mount(TMobileSheet, { slots: { header: () => h('h2', 'Title'), default: () => h('p', 'Body') }, global: { stubs: { 'f7-sheet': SheetStub } } })
    const inner = w.find('.sheet-modal-inner')
    expect(inner.find('.tnzi-mobile-sheet__header h2').exists()).toBe(true)
    expect(inner.find('.tnzi-mobile-sheet__body p').exists()).toBe(true)
  })
})

describe('attributes reach the input and the button', () => {
  it('TMobileInput writes maxlength, autocapitalize, enterkeyhint, data-* on the input; class stays on the row', async () => {
    const ListInputStub = defineComponent({ name: 'f7-list-input', setup: () => () => h('li', { class: 'row' }, [h('input')]) })
    const attrs = ref<Record<string, unknown>>({ maxlength: 5, autocapitalize: 'off', spellcheck: 'false', enterkeyhint: 'send', 'data-test': 'i', class: 'mine' })
    const Host = defineComponent({ setup: () => () => h(TMobileInput, { label: 'L', ...attrs.value }) })
    const w = mount(Host, { global: { stubs: { 'f7-list-input': ListInputStub } } })
    const input = w.find('input').element
    expect(input.getAttribute('maxlength')).toBe('5')
    expect(input.getAttribute('autocapitalize')).toBe('off')
    expect(input.getAttribute('spellcheck')).toBe('false')
    expect(input.getAttribute('enterkeyhint')).toBe('send')
    expect(input.getAttribute('data-test')).toBe('i')
    expect(w.find('li').classes()).toContain('mine')
    expect(input.hasAttribute('class')).toBe(false)
    attrs.value = { maxlength: 8 }
    await nextTick()
    expect(input.getAttribute('maxlength')).toBe('8')
    expect(input.hasAttribute('data-test')).toBe(false)
  })

  it('TMobileNavbarButton passes data-* and aria-* to the button element', () => {
    const LinkStub = defineComponent({ name: 'f7-link', inheritAttrs: false, setup: (_, { attrs, slots }) => () => h('a', attrs, slots.default?.()) })
    const w = mount(TMobileNavbarButton, { props: { label: 'More' }, attrs: { 'data-test': 'b', 'aria-haspopup': 'menu', 'aria-label': 'Mine' }, global: { stubs: { 'f7-link': LinkStub } } })
    const a = w.find('a')
    expect(a.attributes('data-test')).toBe('b')
    expect(a.attributes('aria-haspopup')).toBe('menu')
    expect(a.attributes('aria-label')).toBe('Mine')
  })

  it('splitFieldAttrs / syncElementAttrs', () => {
    expect(splitFieldAttrs({ class: 'a', style: 'b', onKeydown: 1, maxlength: 3 })).toEqual({ root: { class: 'a', style: 'b', onKeydown: 1 }, field: { maxlength: 3 } })
    const el = document.createElement('input')
    let written = syncElementAttrs(el, { required: true, 'data-x': 1, gone: null, hidden: false }, [])
    expect(el.getAttribute('required')).toBe('')
    expect(el.hasAttribute('hidden')).toBe(false)
    expect(written).toEqual(['required', 'data-x'])
    written = syncElementAttrs(el, {}, written)
    expect(el.hasAttribute('required')).toBe(false)
    expect(written).toEqual([])
  })
})

describe('moveItem', () => {
  it('returns a reordered copy', () => {
    const rows = ['a', 'b', 'c', 'd']
    expect(moveItem(rows, 0, 2)).toEqual(['b', 'c', 'a', 'd'])
    expect(moveItem(rows, 3, 0)).toEqual(['d', 'a', 'b', 'c'])
    expect(moveItem(rows, 1, 9)).toEqual(rows)
    expect(rows).toEqual(['a', 'b', 'c', 'd'])
  })
})
