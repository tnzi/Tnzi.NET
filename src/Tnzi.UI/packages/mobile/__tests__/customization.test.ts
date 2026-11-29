/**
 * The four ways an app customises the built-in components:
 * - parts replaced through the registry (app-wide and per subtree);
 * - global registration switched off;
 * - class / style / attributes reaching the root, stable class hooks;
 * - every visible part has a slot.
 *
 * The engine's own components are stubbed: these tests are about what the
 * wrappers hand them, not about how the engine draws.
 */
import { describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick } from 'vue'
import { mount } from '@vue/test-utils'
import {
  provideMobileComponents,
  provideMobileComponentsToApp,
  useMobileComponent,
} from '../src/registry/mobile-components'
import TMobileList from '../src/components/list/TMobileList.vue'
import TMobileListItem from '../src/components/list/TMobileListItem.vue'
import TMobilePage from '../src/components/shell/TMobilePage.vue'
import TMobileSheet from '../src/components/overlay/TMobileSheet.vue'
import TMobileMessagebar from '../src/components/chat/TMobileMessagebar.vue'
import TMobileActions from '../src/components/overlay/TMobileActions.vue'
import TMobileButton from '../src/components/form/TMobileButton.vue'
import { createTnziMobile } from '../src/plugin'
import { MOBILE_COMPONENTS } from '../src/components/register'

/** Stub for an engine component: renders a tagged div with all its slots. */
function engineStub(name: string, slotNames: string[] = ['default']) {
  return defineComponent({
    name,
    inheritAttrs: true,
    setup(_, { slots }) {
      return () => h('div', { 'data-engine': name }, slotNames.flatMap(s => (slots[s] ? [h('div', { 'data-slot': s }, slots[s]!())] : [])))
    },
  })
}

const stubs = {
  'f7-list': engineStub('f7-list', ['before-list', 'list', 'default', 'after-list']),
  'f7-block-title': engineStub('f7-block-title'),
  'f7-list-item': engineStub('f7-list-item', ['media', 'title', 'after', 'subtitle', 'text', 'header', 'footer', 'inner', 'default']),
  'f7-swipeout-actions': engineStub('f7-swipeout-actions'),
  'f7-page': engineStub('f7-page', ['fixed', 'default']),
  'f7-navbar': engineStub('f7-navbar', ['left', 'right', 'title', 'default']),
  'f7-sheet': engineStub('f7-sheet', ['fixed', 'default']),
  'f7-messagebar': engineStub('f7-messagebar', ['before-inner', 'inner-start', 'inner-end']),
  'f7-actions': engineStub('f7-actions'),
  'f7-actions-group': engineStub('f7-actions-group'),
  'f7-actions-label': engineStub('f7-actions-label'),
  'f7-actions-button': engineStub('f7-actions-button'),
  'f7-preloader': engineStub('f7-preloader'),
  'f7-button': engineStub('f7-button'),
}

const MyRow = defineComponent({
  name: 'MyRow',
  props: { title: String, item: Object },
  setup(props) {
    return () => h('li', { class: 'my-row' }, `${props.title}:${(props.item as { id?: number } | undefined)?.id}`)
  },
})
const MyNavbar = defineComponent({
  name: 'MyNavbar',
  props: { title: String, backLink: [Boolean, String] },
  setup(props) {
    return () => h('header', { class: 'my-navbar' }, props.title)
  },
})
const MyHandle = defineComponent({ name: 'MyHandle', setup: () => () => h('i', { class: 'my-handle' }) })
const MySend = defineComponent({
  name: 'MySend',
  props: { disabled: Boolean },
  emits: ['click'],
  setup(props, { emit }) {
    return () => h('button', { class: 'my-send', disabled: props.disabled, onClick: () => emit('click') })
  },
})
const MyActionButton = defineComponent({
  name: 'MyActionButton',
  props: { text: String },
  emits: ['click'],
  setup(props, { emit }) {
    return () => h('button', { class: 'my-action', onClick: () => emit('click') }, props.text)
  },
})

const items = [{ id: 1, title: 'One', after: 'a' }, { id: 2, title: 'Two' }]

describe('registry: useMobileComponent', () => {
  it('falls back to the built-in part, takes an app override, and an inner override over it', () => {
    const Builtin = defineComponent({ name: 'Builtin', setup: () => () => null })
    const AppLevel = defineComponent({ name: 'AppLevel', setup: () => () => null })
    const Inner = defineComponent({ name: 'Inner', setup: () => () => null })
    const seen: unknown[] = []
    const Probe = defineComponent({ setup() { seen.push(useMobileComponent('ListItem', Builtin)); return () => null } })
    const Scope = defineComponent({
      props: { overrides: Object },
      setup(props, { slots }) {
        provideMobileComponents(props.overrides as never)
        return () => slots.default?.()
      },
    })

    mount(Probe)
    mount(Probe, { global: { provide: {} , plugins: [{ install: app => provideMobileComponentsToApp(app, { ListItem: AppLevel }) }] } })
    mount(() => h(Scope, { overrides: { ListItem: Inner } }, () => h(Probe)), {
      global: { plugins: [{ install: app => provideMobileComponentsToApp(app, { ListItem: AppLevel }) }] },
    })
    // An undefined inner key falls back to the outer override.
    mount(() => h(Scope, { overrides: { ListItem: undefined } }, () => h(Probe)), {
      global: { plugins: [{ install: app => provideMobileComponentsToApp(app, { ListItem: AppLevel }) }] },
    })
    expect(seen).toEqual([Builtin, AppLevel, Inner, AppLevel])
  })
})

describe('replacing parts inside composite components', () => {
  it('TMobileList renders the ListItem part per item with the item and its row fields only', () => {
    const wrapper = mount(TMobileList, {
      props: { items },
      global: { stubs, plugins: [{ install: app => provideMobileComponentsToApp(app, { ListItem: MyRow }) }] },
    })
    expect(wrapper.findAll('.my-row').map(r => r.text())).toEqual(['One:1', 'Two:2'])
    // `id` is not a row prop: it must not land on the row as an attribute.
    expect(wrapper.find('.my-row').attributes('id')).toBeUndefined()
  })

  it('TMobileList #item slot renders rows yourself', () => {
    const wrapper = mount(TMobileList, {
      props: { items },
      slots: { item: ({ item, index }: { item: { title: string }; index: number }) => h('li', { class: 'own' }, `${index}-${item.title}`) },
      global: { stubs },
    })
    expect(wrapper.findAll('.own').map(r => r.text())).toEqual(['0-One', '1-Two'])
  })

  it('TMobilePage renders the Navbar part from `title`, and the #navbar slot replaces it', () => {
    const page = mount(TMobilePage, {
      props: { title: 'Inbox' },
      global: { stubs, plugins: [{ install: app => provideMobileComponentsToApp(app, { Navbar: MyNavbar }) }] },
    })
    expect(page.find('.my-navbar').text()).toBe('Inbox')

    const own = mount(TMobilePage, {
      props: { title: 'Inbox' },
      slots: { navbar: () => h('nav', { class: 'own-bar' }) },
      global: { stubs },
    })
    expect(own.find('.own-bar').exists()).toBe(true)
    expect(own.find('[data-engine="f7-navbar"]').exists()).toBe(false)
  })

  it('TMobileSheet uses the SheetHandle part, or none with handle=false', async () => {
    const plugins = [{ install: (app: never) => provideMobileComponentsToApp(app, { SheetHandle: MyHandle }) }]
    const sheet = mount(TMobileSheet, { global: { stubs, plugins } })
    expect(sheet.find('.my-handle').exists()).toBe(true)
    await sheet.setProps({ handle: false })
    expect(sheet.find('.my-handle').exists()).toBe(false)
  })

  it('TMobileMessagebar uses the SendButton part and sends the trimmed text', async () => {
    const wrapper = mount(TMobileMessagebar, {
      props: { modelValue: '  hi  ', 'onUpdate:modelValue': (v: string) => wrapper.setProps({ modelValue: v }) },
      global: { stubs, plugins: [{ install: app => provideMobileComponentsToApp(app, { SendButton: MySend }) }] },
    })
    await wrapper.find('.my-send').trigger('click')
    expect(wrapper.emitted('send')).toEqual([['hi']])
    await nextTick()
    expect(wrapper.props('modelValue')).toBe('')
    expect(wrapper.find('.my-send').attributes('disabled')).toBeDefined()
  })

  it('TMobileActions uses the ActionsButton part and reports the chosen action', async () => {
    const groups = [[{ text: 'Share', value: 'share' }, { text: 'Delete', color: 'red' }]]
    const wrapper = mount(TMobileActions, {
      props: { groups },
      global: { stubs, plugins: [{ install: app => provideMobileComponentsToApp(app, { ActionsButton: MyActionButton }) }] },
    })
    const buttons = wrapper.findAll('.my-action')
    expect(buttons.map(b => b.text())).toEqual(['Share', 'Delete'])
    await buttons[0]!.trigger('click')
    expect(wrapper.emitted('select')?.[0]?.[0]).toMatchObject({ value: 'share' })
  })
})

describe('class, style and attributes reach the root; stable class hooks', () => {
  it.each([
    ['TMobileList', TMobileList, 'tnzi-mobile-list'],
    ['TMobileListItem', TMobileListItem, 'tnzi-mobile-list-item'],
    ['TMobilePage', TMobilePage, 'tnzi-mobile-page'],
    ['TMobileSheet', TMobileSheet, 'tnzi-mobile-sheet'],
    ['TMobileButton', TMobileButton, 'tnzi-mobile-button'],
    ['TMobileMessagebar', TMobileMessagebar, 'tnzi-mobile-messagebar'],
  ])('%s', (_name, component, hook) => {
    const wrapper = mount(component as never, {
      attrs: { class: 'mine', style: 'color: red', 'data-x': '1' },
      global: { stubs },
    })
    const root = wrapper.element as HTMLElement
    expect(root.classList.contains(hook)).toBe(true)
    expect(root.classList.contains('mine')).toBe(true)
    expect(root.getAttribute('style')).toContain('color: red')
    expect(root.getAttribute('data-x')).toBe('1')
  })
})

describe('slots for the visible parts', () => {
  it('TMobileListItem passes its text slots and turns action slots into swipe actions', () => {
    const wrapper = mount(TMobileListItem, {
      slots: {
        title: () => 'T',
        after: () => 'A',
        media: () => 'M',
        'actions-right': () => h('span', { class: 'act' }),
      },
      global: { stubs },
    })
    const slot = (name: string) => wrapper.find(`[data-slot="${name}"]`)
    expect(slot('title').text()).toBe('T')
    expect(slot('after').text()).toBe('A')
    expect(slot('media').text()).toBe('M')
    expect(wrapper.find('[data-engine="f7-swipeout-actions"] .act').exists()).toBe(true)
  })

  it('TMobilePage puts the navbar and #fixed outside the content', () => {
    const wrapper = mount(TMobilePage, {
      props: { title: 'X' },
      slots: { fixed: () => h('i', { class: 'composer' }), default: () => h('p', { class: 'body' }) },
      global: { stubs },
    })
    expect(wrapper.find('[data-slot="fixed"] [data-engine="f7-navbar"]').exists()).toBe(true)
    expect(wrapper.find('[data-slot="fixed"] .composer').exists()).toBe(true)
    expect(wrapper.find('[data-slot="default"] .body').exists()).toBe(true)
  })
})

describe('plugin options', () => {
  it('registers every built-in globally by default and none with registerComponents: false', () => {
    const on = createApp({ render: () => null }).use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
    for (const name of Object.keys(MOBILE_COMPONENTS)) expect(on.component(name)).toBeTruthy()
    const off = createApp({ render: () => null }).use(createTnziMobile({ registerComponents: false, registerAdapters: false, appUpdate: false }))
    for (const name of Object.keys(MOBILE_COMPONENTS)) expect(off.component(name)).toBeUndefined()
    // The slot is free for the app's own component of that name.
    off.component('TMobileButton', MyActionButton)
    expect(off.component('TMobileButton')).toBe(MyActionButton)
  })

  it('`components` overrides parts for the whole app', () => {
    const wrapper = mount(TMobileList, {
      props: { items },
      global: { stubs, plugins: [createTnziMobile({ registerComponents: false, registerAdapters: false, appUpdate: false, components: { ListItem: MyRow } })] },
    })
    expect(wrapper.findAll('.my-row')).toHaveLength(2)
  })

  it('every built-in is T-prefixed', () => {
    for (const name of Object.keys(MOBILE_COMPONENTS)) expect(name).toMatch(/^TMobile[A-Z]/)
  })
})
