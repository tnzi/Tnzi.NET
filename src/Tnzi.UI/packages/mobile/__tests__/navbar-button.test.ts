import { describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import TMobileNavbarButton from '../src/components/shell/TMobileNavbarButton.vue'
import TMobilePage from '../src/components/shell/TMobilePage.vue'
import { MOBILE_SHELL_KEY, type MobileShell } from '../src/headless/mobile-shell'
import { provideMobileComponentsToApp } from '../src/registry/mobile-components'
import { MOBILE_COMPONENTS } from '../src/components/register'

/** The engine's link: an <a> that keeps the classes the wrapper gives and reports icon-only. */
const EngineLinkStub = defineComponent({
  name: 'f7-link',
  props: { iconOnly: Boolean, disabled: Boolean },
  emits: ['click'],
  setup(props, { slots, emit }) {
    return () => h('a', { 'data-icon-only': String(props.iconOnly), 'data-disabled': String(props.disabled), onClick: (e: MouseEvent) => emit('click', e) }, slots.default?.())
  },
})
const slotStub = (name: string, names: string[]) => defineComponent({
  name,
  setup: (_, { slots }) => () => h('div', { 'data-engine': name }, names.flatMap(n => (slots[n] ? [h('div', { 'data-slot': n }, slots[n]!())] : []))),
})
const stubs = {
  'f7-link': EngineLinkStub,
  'f7-page': slotStub('f7-page', ['fixed', 'default']),
  'f7-navbar': slotStub('f7-navbar', ['left', 'right', 'default']),
}

function fakeShell(): MobileShell & { openPanel: ReturnType<typeof vi.fn>; closePanel: ReturnType<typeof vi.fn> } {
  return { ready: { value: true } as never, keyboardOpen: { value: false } as never, navigate: vi.fn(), back: vi.fn(), openPanel: vi.fn(), closePanel: vi.fn() }
}

describe('TMobileNavbarButton', () => {
  it('is an icon-only button with its icon from the slot and an accessible name', () => {
    const w = mount(TMobileNavbarButton, {
      props: { label: 'Details' },
      slots: { default: () => h('svg', { class: 'my-icon' }) },
      global: { stubs },
    })
    const a = w.find('a')
    expect(a.attributes('data-icon-only')).toBe('true')
    expect(a.attributes('aria-label')).toBe('Details')
    expect(a.attributes('role')).toBe('button')
    expect(a.classes()).toEqual(expect.arrayContaining(['tnzi-mobile-navbar-button', 'tnzi-mobile-navbar-button--icon']))
    expect(w.find('.tnzi-mobile-navbar-button__icon .my-icon').exists()).toBe(true)
  })

  it('is a text button with `text`, bold with `strong`, named by its text', () => {
    const w = mount(TMobileNavbarButton, { props: { text: 'Save', strong: true }, global: { stubs } })
    const a = w.find('a')
    expect(a.attributes('data-icon-only')).toBe('false')
    expect(a.text()).toBe('Save')
    expect(a.attributes('aria-label')).toBe('Save')
    expect(a.classes()).toEqual(expect.arrayContaining(['tnzi-mobile-navbar-button--text', 'tnzi-mobile-navbar-button--strong']))
  })

  it('emits click and opens or closes a drawer through the shell', async () => {
    const shell = fakeShell()
    const provide = { [MOBILE_SHELL_KEY as symbol]: shell }
    const open = mount(TMobileNavbarButton, { props: { label: 'Menu', openPanel: true }, global: { stubs, provide } })
    await open.find('a').trigger('click')
    expect(open.emitted('click')).toHaveLength(1)
    expect(shell.openPanel).toHaveBeenCalledWith('left')

    const close = mount(TMobileNavbarButton, { props: { text: 'Done', closePanel: 'right' }, global: { stubs, provide } })
    await close.find('a').trigger('click')
    expect(shell.closePanel).toHaveBeenCalledWith('right')
  })

  it('does nothing when disabled', async () => {
    const shell = fakeShell()
    const w = mount(TMobileNavbarButton, {
      props: { text: 'Save', disabled: true, openPanel: true },
      global: { stubs, provide: { [MOBILE_SHELL_KEY as symbol]: shell } },
    })
    const a = w.find('a')
    expect(a.attributes('aria-disabled')).toBe('true')
    expect(a.attributes('data-disabled')).toBe('true')
    await a.trigger('click')
    expect(w.emitted('click')).toBeUndefined()
    expect(shell.openPanel).not.toHaveBeenCalled()
  })

  it('passes class, style and attributes to its root', () => {
    const w = mount(TMobileNavbarButton, { props: { text: 'X' }, attrs: { class: 'mine', style: 'color: red', 'data-x': '1' }, global: { stubs } })
    const root = w.element as HTMLElement
    expect(root.classList.contains('mine')).toBe(true)
    expect(root.getAttribute('style')).toContain('color: red')
    expect(root.getAttribute('data-x')).toBe('1')
  })

  it('is registered globally with the other built-ins', () => {
    expect(MOBILE_COMPONENTS.TMobileNavbarButton).toBe(TMobileNavbarButton)
  })
})

describe('TMobilePage menuButton', () => {
  const MyNavbarButton = defineComponent({
    name: 'MyNavbarButton',
    props: { label: String, openPanel: [Boolean, String] },
    setup: p => () => h('button', { class: 'my-nav-button', 'data-side': String(p.openPanel) }, p.label),
  })

  it('renders the NavbarButton part on the left, opening the chosen drawer', () => {
    const w = mount(TMobilePage, {
      props: { title: 'Chats', menuButton: 'right' },
      global: { stubs, plugins: [{ install: app => provideMobileComponentsToApp(app, { NavbarButton: MyNavbarButton }) }] },
    })
    const button = w.find('[data-slot="left"] .my-nav-button')
    expect(button.exists()).toBe(true)
    expect(button.attributes('data-side')).toBe('right')
    expect(button.text()).toBe('Menu')
  })

  it('gives way to a back link and to #navbar-left', () => {
    const withBack = mount(TMobilePage, { props: { title: 'X', menuButton: true, backLink: true }, global: { stubs } })
    expect(withBack.find('.tnzi-mobile-page__menu').exists()).toBe(false)
    const withSlot = mount(TMobilePage, {
      props: { title: 'X', menuButton: true },
      slots: { 'navbar-left': () => h('i', { class: 'own' }) },
      global: { stubs },
    })
    expect(withSlot.find('.tnzi-mobile-page__menu').exists()).toBe(false)
    expect(withSlot.find('.own').exists()).toBe(true)
  })

  it('without a title, menuButton alone still brings the navbar', () => {
    const w = mount(TMobilePage, { props: { menuButton: true }, global: { stubs } })
    expect(w.find('.tnzi-mobile-page__menu').exists()).toBe(true)
  })
})
