/**
 * Pieces a phone app otherwise draws on every page: the bar on top of a
 * sheet, empty and page states, button roles and sizes, the ⓘ note, back
 * links that name the page underneath, design variables, and the prompt's
 * starting text.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, provide, ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import TMobileSheet from '../src/components/overlay/TMobileSheet.vue'
import TMobileSheetBar from '../src/components/overlay/TMobileSheetBar.vue'
import TMobileInfoTip from '../src/components/overlay/TMobileInfoTip.vue'
import TMobileEmptyState from '../src/components/state/TMobileEmptyState.vue'
import TMobilePageState from '../src/components/state/TMobilePageState.vue'
import TMobileButton from '../src/components/form/TMobileButton.vue'
import TMobileList from '../src/components/list/TMobileList.vue'
import TMobileListItem from '../src/components/list/TMobileListItem.vue'
import TMobilePage from '../src/components/shell/TMobilePage.vue'
import { MOBILE_SHEET_KEY } from '../src/components/overlay/sheet-context'
import { MOBILE_BACK_TEXT_KEY, MOBILE_VIEW_KEY, type MobileViewContext } from '../src/headless/mobile-shell'
import { MOBILE_ROUTE_KEY } from '../src/headless/mobile-routes'
import { routeTitleOf } from '../src/headless/mobile-routes'
import { createViewTitles } from '../src/headless/view-titles'
import { MOBILE_CATEGORY_COLORS, MOBILE_TEXT_STYLES, mobileCategoryColor, mobileTextSize } from '../src/theme/variables'
import { createMobileDialogAdapter } from '../src/adapters/dialog'

const LinkStub = defineComponent({
  name: 'f7-link',
  inheritAttrs: false,
  props: { disabled: Boolean },
  emits: ['click'],
  setup: (props, { attrs, slots, emit }) => () => h('a', { ...attrs, 'data-disabled': props.disabled ? 'true' : undefined, onClick: (e: MouseEvent) => emit('click', e) }, slots.default?.()),
})
const ButtonStub = defineComponent({
  name: 'f7-button',
  props: { fill: Boolean, tonal: Boolean, disabled: Boolean, type: String },
  emits: ['click'],
  setup: (props, { slots, emit }) => () =>
    h('button', {
      type: props.type,
      'data-fill': props.fill ? 'true' : undefined,
      'data-tonal': props.tonal ? 'true' : undefined,
      disabled: props.disabled,
      onClick: (e: MouseEvent) => emit('click', e),
    }, slots.default?.()),
})
const SheetStub = defineComponent({
  name: 'f7-sheet',
  props: { opened: Boolean },
  setup: (props, { slots }) => () => h('div', { class: 'sheet-modal', 'data-opened': String(props.opened) }, h('div', { class: 'sheet-modal-inner' }, slots.default?.())),
})
const PopoverStub = defineComponent({
  name: 'f7-popover',
  props: { opened: Boolean, targetEl: { type: Object, default: undefined } },
  setup: (props, { slots }) => () => h('div', { class: 'popover', 'data-opened': String(props.opened), 'data-has-target': String(!!props.targetEl) }, slots.default?.()),
})
const slotted = (name: string, slotNames: string[]) => defineComponent({
  name,
  inheritAttrs: true,
  setup: (_, { slots }) => () => h('div', { 'data-engine': name }, slotNames.flatMap(n => (slots[n] ? [h('div', { 'data-slot': n }, slots[n]!())] : []))),
})
const stubs = {
  'f7-link': LinkStub,
  'f7-button': ButtonStub,
  'f7-sheet': SheetStub,
  'f7-popover': PopoverStub,
  'f7-preloader': defineComponent({ name: 'f7-preloader', setup: () => () => h('i', { class: 'spinner' }) }),
  'f7-block-title': slotted('f7-block-title', ['default']),
  'f7-list': slotted('f7-list', ['list']),
  'f7-list-item': defineComponent({
    name: 'f7-list-item',
    props: { after: [String, Number], title: [String, Number] },
    setup: (props, { slots }) => () => h('li', [h('span', { class: 'title' }, slots.title ? slots.title() : props.title), slots.after ? h('span', { class: 'after' }, slots.after()) : props.after !== undefined ? h('span', { class: 'after' }, String(props.after)) : null]),
  }),
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('TMobileSheetBar', () => {
  const inSheet = (barProps: Record<string, unknown>, slots: Record<string, () => unknown> = {}, close = vi.fn()) => {
    const events: string[] = []
    const Host = defineComponent({
      setup() {
        provide(MOBILE_SHEET_KEY, { close })
        return () => h(TMobileSheetBar, {
          ...barProps,
          onCancel: () => events.push('cancel'),
          onConfirm: () => events.push('confirm'),
          onClose: () => events.push('close'),
        }, slots)
      },
    })
    return { wrapper: mount(Host, { global: { stubs } }), close, events }
  }

  it('editor: Cancel on the left closes the sheet, the bold confirm only emits', async () => {
    const { wrapper, close, events } = inSheet({ title: 'New list', cancelText: true, confirmText: 'Add' })
    expect(wrapper.find('.tnzi-mobile-sheet-bar__title').text()).toBe('New list')
    const cancel = wrapper.find('.tnzi-mobile-sheet-bar__side--left .tnzi-mobile-sheet-bar__cancel')
    expect(cancel.text()).toBe('Cancel')
    const confirm = wrapper.find('.tnzi-mobile-sheet-bar__side--right .tnzi-mobile-sheet-bar__confirm')
    expect(confirm.text()).toBe('Add')
    expect(confirm.classes()).toContain('tnzi-mobile-navbar-button--strong')
    await confirm.trigger('click')
    expect(events).toEqual(['confirm'])
    expect(close).not.toHaveBeenCalled()
    await cancel.trigger('click')
    expect(events).toEqual(['confirm', 'cancel'])
    expect(close).toHaveBeenCalledTimes(1)
  })

  it('editor: a disabled or loading confirm cannot be tapped; loading shows a spinner', async () => {
    const disabled = inSheet({ cancelText: true, confirmText: 'Save', confirmDisabled: true })
    await disabled.wrapper.find('.tnzi-mobile-sheet-bar__confirm').trigger('click')
    expect(disabled.events).toEqual([])
    const loading = inSheet({ cancelText: true, confirmText: 'Save', confirmLoading: true })
    expect(loading.wrapper.find('.tnzi-mobile-sheet-bar__confirm').exists()).toBe(false)
    expect(loading.wrapper.find('.tnzi-mobile-sheet-bar__loading .spinner').exists()).toBe(true)
    expect(loading.wrapper.find('.tnzi-mobile-sheet-bar__loading').attributes('aria-label')).toBe('Save')
  })

  it('editor: a disabled cancel cannot be tapped and does not close the sheet', async () => {
    const { wrapper, close, events } = inSheet({ cancelText: true, confirmText: 'Save', confirmLoading: true, cancelDisabled: true })
    const cancel = wrapper.find('.tnzi-mobile-sheet-bar__cancel')
    expect(cancel.attributes('data-disabled')).toBe('true')
    await cancel.trigger('click')
    expect(events).toEqual([])
    expect(close).not.toHaveBeenCalled()
  })

  it('picker: Done alone on the right closes the sheet', async () => {
    const { wrapper, close, events } = inSheet({ title: 'Labels', closeText: true })
    expect(wrapper.find('.tnzi-mobile-sheet-bar__side--left').text()).toBe('')
    const done = wrapper.find('.tnzi-mobile-sheet-bar__side--right .tnzi-mobile-sheet-bar__close')
    expect(done.text()).toBe('Done')
    await done.trigger('click')
    expect(events).toEqual(['close'])
    expect(close).toHaveBeenCalledTimes(1)
  })

  it('viewer: Done on the left, the actions slot on the right', async () => {
    const { wrapper, close } = inSheet({ closeText: true, closeSide: 'left' }, { right: () => h('button', { class: 'share' }, 'Share') })
    expect(wrapper.find('.tnzi-mobile-sheet-bar__side--left .tnzi-mobile-sheet-bar__close').text()).toBe('Done')
    expect(wrapper.find('.tnzi-mobile-sheet-bar__side--right .share').exists()).toBe(true)
    expect(wrapper.find('.tnzi-mobile-sheet-bar__side--right .tnzi-mobile-sheet-bar__close').exists()).toBe(false)
    await wrapper.find('.tnzi-mobile-sheet-bar__close').trigger('click')
    expect(close).toHaveBeenCalled()
  })
})

describe('TMobileSheet with a bar', () => {
  it('renders the bar under the handle, re-emits its events, and closes on cancel', async () => {
    const opened = ref(true)
    const events: string[] = []
    const Host = defineComponent({
      setup: () => () => h(TMobileSheet, {
        opened: opened.value,
        'onUpdate:opened': (v: boolean) => (opened.value = v),
        title: 'Edit',
        cancelText: true,
        confirmText: 'Save',
        onCancel: () => events.push('cancel'),
        onConfirm: () => events.push('confirm'),
      }, { default: () => h('p', 'Body') }),
    })
    const w = mount(Host, { global: { stubs } })
    const header = w.find('.tnzi-mobile-sheet__header')
    expect(header.find('.tnzi-mobile-sheet-handle, .tnzi-mobile-sheet-bar').exists()).toBe(true)
    expect(header.find('.tnzi-mobile-sheet-bar__title').text()).toBe('Edit')
    await w.find('.tnzi-mobile-sheet-bar__confirm').trigger('click')
    expect(opened.value).toBe(true)
    await w.find('.tnzi-mobile-sheet-bar__cancel').trigger('click')
    expect(events).toEqual(['confirm', 'cancel'])
    expect(opened.value).toBe(false)
  })

  it('draws no bar when none of its props or slots is given', () => {
    const w = mount(TMobileSheet, { props: { opened: true }, global: { stubs } })
    expect(w.find('.tnzi-mobile-sheet-bar').exists()).toBe(false)
  })
})

describe('TMobileEmptyState', () => {
  it('shows the icon, title, description and an action button', async () => {
    const w = mount(TMobileEmptyState, {
      props: { title: 'No files', description: 'Files you upload show here.', actionText: 'Upload' },
      slots: { icon: () => h('svg', { class: 'icon' }) },
      global: { stubs },
    })
    expect(w.find('.tnzi-mobile-empty-state__icon .icon').exists()).toBe(true)
    expect(w.find('.tnzi-mobile-empty-state__title').text()).toBe('No files')
    expect(w.find('.tnzi-mobile-empty-state__description').text()).toBe('Files you upload show here.')
    await w.find('.tnzi-mobile-empty-state__actions button').trigger('click')
    expect(w.emitted('action')).toHaveLength(1)
  })

  it('an image replaces the icon; no action without actionText or #actions', () => {
    const w = mount(TMobileEmptyState, {
      props: { title: 'Empty', compact: true },
      slots: { icon: () => h('i', 'i'), image: () => h('img', { src: 'cat.svg' }) },
      global: { stubs },
    })
    expect(w.find('.tnzi-mobile-empty-state__image img').exists()).toBe(true)
    expect(w.find('.tnzi-mobile-empty-state__icon').exists()).toBe(false)
    expect(w.find('.tnzi-mobile-empty-state__actions').exists()).toBe(false)
    expect(w.classes()).toContain('tnzi-mobile-empty-state--compact')
  })
})

describe('TMobilePageState', () => {
  const content = { default: () => h('p', { class: 'content' }, 'Entry') }

  it('shows loading first, then the error, then not found, then the content', async () => {
    const w = mount(TMobilePageState, { props: { loading: true, error: new Error('Offline'), notFound: true }, slots: content, global: { stubs } })
    expect(w.find('.tnzi-mobile-page-state--loading .spinner').exists()).toBe(true)
    expect(w.find('[aria-busy="true"]').exists()).toBe(true)
    await w.setProps({ loading: false })
    expect(w.find('.tnzi-mobile-page-state--error').exists()).toBe(true)
    await w.setProps({ error: null })
    expect(w.find('.tnzi-mobile-page-state--not-found .tnzi-mobile-empty-state__title').text()).toBe('Not found')
    await w.setProps({ notFound: false })
    expect(w.find('.content').exists()).toBe(true)
    expect(w.find('.tnzi-mobile-page-state').exists()).toBe(false)
  })

  it('an error shows its message and a retry button that emits retry', async () => {
    const retry = vi.fn()
    const w = mount(TMobilePageState, { props: { error: new Error('Network is offline'), onRetry: retry }, slots: content, global: { stubs } })
    expect(w.find('.tnzi-mobile-empty-state__title').text()).toBe("Couldn't load")
    expect(w.find('.tnzi-mobile-empty-state__description').text()).toBe('Network is offline')
    expect(w.find('[role="alert"]').exists()).toBe(true)
    const button = w.find('.tnzi-mobile-empty-state__actions button')
    expect(button.text()).toBe('Try again')
    await button.trigger('click')
    expect(retry).toHaveBeenCalledTimes(1)
  })

  it('a retry that returns a promise shows loading until it settles, whatever the props say meanwhile', async () => {
    let finish!: () => void
    const load = vi.fn(() => new Promise<void>((resolve) => { finish = resolve }))
    const w = mount(TMobilePageState, { props: { error: new Error('Offline'), onRetry: load }, slots: content, global: { stubs } })
    await w.find('.tnzi-mobile-empty-state__actions button').trigger('click')
    // The app has not touched its error, yet the page shows it is loading again.
    expect(w.find('.tnzi-mobile-page-state--loading').exists()).toBe(true)
    expect(w.find('.tnzi-mobile-page-state--error').exists()).toBe(false)
    // The retry button is gone while it loads, so no second load starts.
    expect(load).toHaveBeenCalledTimes(1)
    // The load failed again and settled: the error is back.
    finish()
    await flushPromises()
    expect(w.find('.tnzi-mobile-page-state--error').exists()).toBe(true)
    // Retried and worked: the app clears its error, the spinner stays until the load settles.
    await w.find('.tnzi-mobile-empty-state__actions button').trigger('click')
    await w.setProps({ error: null })
    expect(w.find('.tnzi-mobile-page-state--loading').exists()).toBe(true)
    finish()
    await flushPromises()
    expect(w.find('.content').exists()).toBe(true)
    expect(load).toHaveBeenCalledTimes(2)
  })

  it('a rejected retry ends the spinner and is thrown on', async () => {
    const failure = new Error('Still offline')
    let reject!: (e: Error) => void
    const seen: unknown[] = []
    const onUnhandled = (reason: unknown) => { seen.push(reason) }
    process.on('unhandledRejection', onUnhandled)
    try {
      const w = mount(TMobilePageState, { props: { error: new Error('Offline'), onRetry: () => new Promise<void>((_, r) => { reject = r }) }, slots: content, global: { stubs } })
      await w.find('.tnzi-mobile-empty-state__actions button').trigger('click')
      reject(failure)
      await flushPromises()
      await new Promise(resolve => setTimeout(resolve, 0))
      expect(w.find('.tnzi-mobile-page-state--error').exists()).toBe(true)
      expect(seen).toContain(failure)
    } finally {
      process.off('unhandledRejection', onUnhandled)
    }
  })

  it('a retry that returns nothing leaves the state to the props', async () => {
    const w = mount(TMobilePageState, { props: { error: new Error('Offline'), onRetry: () => undefined }, slots: content, global: { stubs } })
    await w.find('.tnzi-mobile-empty-state__actions button').trigger('click')
    expect(w.find('.tnzi-mobile-page-state--error').exists()).toBe(true)
  })

  it('no retry button without a listener; a string error and replaced texts', () => {
    const w = mount(TMobilePageState, { props: { error: 'Server said no', errorTitle: 'Could not open the book' }, global: { stubs } })
    expect(w.find('.tnzi-mobile-empty-state__actions').exists()).toBe(false)
    expect(w.find('.tnzi-mobile-empty-state__title').text()).toBe('Could not open the book')
    expect(w.find('.tnzi-mobile-empty-state__description').text()).toBe('Server said no')
    const yes = mount(TMobilePageState, { props: { error: true }, global: { stubs } })
    expect(yes.find('.tnzi-mobile-empty-state__description').exists()).toBe(false)
  })

  it('the error slot gets the error, its message and retry', () => {
    const w = mount(TMobilePageState, {
      props: { error: new Error('x') },
      slots: { error: (s: { message?: string }) => h('b', { class: 'mine' }, s.message) },
      global: { stubs },
    })
    expect(w.find('.mine').text()).toBe('x')
  })
})

describe('TMobileButton variants and sizes', () => {
  it('primary and danger fill, secondary is tinted; a variant defaults to medium', () => {
    const primary = mount(TMobileButton, { props: { variant: 'primary', text: 'Go' }, global: { stubs } })
    expect(primary.find('button').attributes('data-fill')).toBe('true')
    expect(primary.find('button').classes()).toEqual(expect.arrayContaining(['tnzi-mobile-button', 'tnzi-mobile-button--primary', 'tnzi-mobile-button--medium']))
    const secondary = mount(TMobileButton, { props: { variant: 'secondary' }, global: { stubs } })
    expect(secondary.find('button').attributes('data-tonal')).toBe('true')
    expect(secondary.find('button').attributes('data-fill')).toBeUndefined()
    const danger = mount(TMobileButton, { props: { variant: 'danger', size: 'large', block: true }, global: { stubs } })
    expect(danger.find('button').attributes('data-fill')).toBe('true')
    expect(danger.find('button').classes()).toEqual(expect.arrayContaining(['tnzi-mobile-button--danger', 'tnzi-mobile-button--large', 'tnzi-mobile-button--block']))
  })

  it('without variant and size the plain button is unchanged', () => {
    const w = mount(TMobileButton, { props: { text: 'x' }, global: { stubs } })
    expect(w.element.tagName).toBe('BUTTON')
    expect(w.classes()).toEqual(['tnzi-mobile-button'])
  })

  it('small: wrapped in a 44 px target that passes a tap on its margin to the button', async () => {
    const onClick = vi.fn()
    const w = mount(TMobileButton, { props: { size: 'small', text: 'Add', onClick }, attachTo: document.body, global: { stubs } })
    expect(w.classes()).toContain('tnzi-mobile-button-target')
    expect(w.find('button').classes()).toContain('tnzi-mobile-button--small')
    await w.find('.tnzi-mobile-button-target').trigger('click')
    expect(onClick).toHaveBeenCalledTimes(1)
    await w.find('button').trigger('click')
    expect(onClick).toHaveBeenCalledTimes(2)
    await w.setProps({ disabled: true })
    await w.find('.tnzi-mobile-button-target').trigger('click')
    expect(onClick).toHaveBeenCalledTimes(2)
    w.unmount()
  })
})

describe('TMobileInfoTip', () => {
  it('opens a popover pointed at the ⓘ, and the tap does not reach the row around it', async () => {
    const rowClick = vi.fn()
    const Host = defineComponent({
      setup: () => () => h('div', { class: 'row', onClick: rowClick }, [h(TMobileInfoTip, { text: 'Kept for 30 days.' })]),
    })
    const w = mount(Host, { attachTo: document.body, global: { stubs } })
    const button = w.find('.tnzi-mobile-info-tip__button')
    expect(button.attributes('aria-label')).toBe('More information')
    expect(button.attributes('aria-expanded')).toBe('false')
    expect(w.find('.popover').exists()).toBe(false)
    await button.trigger('click')
    expect(rowClick).not.toHaveBeenCalled()
    const popover = w.find('.popover')
    expect(popover.attributes('data-opened')).toBe('true')
    expect(popover.attributes('data-has-target')).toBe('true')
    expect(popover.text()).toBe('Kept for 30 days.')
    expect(button.attributes('aria-expanded')).toBe('true')
    w.unmount()
  })

  it('TMobileList :tip and TMobileListItem :tip both put the ⓘ beside the title, leaving the row end alone', () => {
    const list = mount(TMobileList, { props: { title: 'Backups', tip: 'Daily at 3:00.' }, global: { stubs } })
    expect(list.find('.tnzi-mobile-list__title .tnzi-mobile-info-tip').exists()).toBe(true)
    const row = mount(TMobileListItem, { props: { title: 'Retention', after: '30 days', tip: 'Older ones are removed.' }, global: { stubs } })
    expect(row.find('.title').text()).toContain('Retention')
    expect(row.find('.title .tnzi-mobile-list-item__title-text').text()).toBe('Retention')
    expect(row.find('.title .tnzi-mobile-info-tip').exists()).toBe(true)
    expect(row.find('.after').text()).toBe('30 days')
    expect(row.find('.after .tnzi-mobile-info-tip').exists()).toBe(false)
    expect(row.classes()).toContain('tnzi-mobile-list-item--tip')
    // A title slot keeps its content, still followed by the ⓘ.
    const slotted = mount(TMobileListItem, { props: { tip: 'Note.' }, slots: { title: () => h('b', 'Custom') }, global: { stubs } })
    expect(slotted.find('.title .tnzi-mobile-list-item__title-text b').text()).toBe('Custom')
    expect(slotted.find('.title .tnzi-mobile-info-tip').exists()).toBe(true)
    const plain = mount(TMobileListItem, { props: { title: 'Retention', after: '30 days' }, global: { stubs } })
    expect(plain.find('.tnzi-mobile-info-tip').exists()).toBe(false)
  })
})

describe('back link text: the title of the page underneath', () => {
  it('createViewTitles reads the page under a url from the history, a reported title before the route title', () => {
    const routeTitle = vi.fn((url: string) => (url === '/settings' ? 'Settings' : undefined))
    const titles = createViewTitles(routeTitle)
    titles.setHistory(['/settings', '/settings/privacy'])
    expect(titles.backTitleFor('/settings/privacy')).toBe('Settings')
    titles.set('/settings', 'All settings')
    expect(titles.backTitleFor('/settings/privacy')).toBe('All settings')
    expect(titles.backTitleFor('/settings')).toBeUndefined()
    // Reached another way, the same page names the other page.
    titles.setHistory(['/account', '/settings/privacy'])
    titles.set('/account', 'Account')
    expect(titles.backTitleFor('/settings/privacy')).toBe('Account')
    titles.set('/account', undefined)
    expect(titles.backTitleFor('/settings/privacy')).toBeUndefined()
  })

  it('routeTitleOf: a string or a function of the route', () => {
    const routes = [
      { path: '/books', component: {}, title: 'Books' },
      { path: '/books/:id', component: {}, title: (r: { params: Record<string, string> }) => `Book ${r.params.id}` },
      { path: '/x', component: {} },
    ]
    expect(routeTitleOf(routes, '/books')).toBe('Books')
    expect(routeTitleOf(routes, '/books/7')).toBe('Book 7')
    expect(routeTitleOf(routes, '/x')).toBeUndefined()
  })

  const pageStubs = {
    ...stubs,
    'f7-page': slotted('f7-page', ['fixed', 'default']),
    'f7-navbar': defineComponent({
      name: 'f7-navbar',
      props: { backLink: [Boolean, String], backLinkShowText: Boolean },
      setup: (props, { slots }) => () => h('nav', { 'data-back': String(props.backLink), 'data-show-text': String(props.backLinkShowText) }, [slots.left?.(), slots.right?.()]),
    }),
  }
  function pushedPage(view: Partial<MobileViewContext>, pageProps: Record<string, unknown> = {}, backText?: 'previous' | 'none') {
    const Host = defineComponent({
      setup() {
        provide(MOBILE_VIEW_KEY, { isRoot: () => false, ...view })
        provide(MOBILE_ROUTE_KEY, { url: '/settings/privacy', path: '/settings/privacy', params: {}, query: {} })
        if (backText) provide(MOBILE_BACK_TEXT_KEY, backText)
        return () => h(TMobilePage, { title: 'Privacy', ...pageProps })
      },
    })
    return mount(Host, { global: { stubs: pageStubs } })
  }

  it('TMobilePage shows the previous title beside the arrow and reports its own', () => {
    const titles = createViewTitles()
    titles.setHistory(['/settings', '/settings/privacy'])
    titles.set('/settings', 'Settings')
    const w = pushedPage({ setTitle: titles.set, backTitleFor: titles.backTitleFor })
    const nav = w.find('nav')
    expect(nav.attributes('data-back')).toBe('Settings')
    expect(nav.attributes('data-show-text')).toBe('true')
    titles.setHistory(['/settings/privacy', '/x'])
    expect(titles.backTitleFor('/x')).toBe('Privacy')
  })

  it('an arrow alone while the title is unknown, with backText none, and from the plugin default', () => {
    const titles = createViewTitles()
    titles.setHistory(['/settings', '/settings/privacy'])
    // An arrow alone: the engine gets the accessible "Back" with its text hidden.
    const arrowOnly = (w: ReturnType<typeof pushedPage>) => [w.find('nav').attributes('data-back'), w.find('nav').attributes('data-show-text')]
    expect(arrowOnly(pushedPage({ setTitle: titles.set, backTitleFor: titles.backTitleFor }))).toEqual(['Back', 'false'])
    titles.set('/settings', 'Settings')
    expect(arrowOnly(pushedPage({ backTitleFor: titles.backTitleFor }, { backText: 'none' }))).toEqual(['Back', 'false'])
    expect(arrowOnly(pushedPage({ backTitleFor: titles.backTitleFor }, {}, 'none'))).toEqual(['Back', 'false'])
    // An explicit text wins over both.
    expect(arrowOnly(pushedPage({ backTitleFor: titles.backTitleFor }, { backLink: 'Account' }, 'none'))).toEqual(['Account', 'true'])
  })

  it('keeps the text while the page leaves (the history no longer has it)', async () => {
    const titles = createViewTitles()
    titles.setHistory(['/settings', '/settings/privacy'])
    titles.set('/settings', 'Settings')
    const w = pushedPage({ setTitle: titles.set, backTitleFor: titles.backTitleFor })
    titles.setHistory(['/settings'])
    await nextTick()
    expect(w.find('nav').attributes('data-back')).toBe('Settings')
  })
})

describe('design variables', () => {
  const css = readFileSync(join(resolve(dirname(fileURLToPath(import.meta.url)), '../src'), 'engine/design-variables.css'), 'utf8')

  it('the stylesheet declares every text style and category colour, the colours in light and dark', () => {
    for (const [name, px] of Object.entries(MOBILE_TEXT_STYLES)) expect(css).toContain(`--tnzi-mobile-font-${name}: ${px}px;`)
    const light = css.slice(css.indexOf(':where(:root)'), css.indexOf(':where(.dark)'))
    const dark = css.slice(css.indexOf(':where(.dark)'))
    for (const color of MOBILE_CATEGORY_COLORS) {
      expect(light).toContain(`--tnzi-mobile-color-${color}:`)
      expect(dark).toContain(`--tnzi-mobile-color-${color}:`)
    }
  })

  it('helpers give CSS values; a category index wraps around', () => {
    expect(mobileTextSize('footnote')).toBe('var(--tnzi-mobile-font-footnote)')
    expect(mobileCategoryColor('green')).toBe('var(--tnzi-mobile-color-green)')
    expect(mobileCategoryColor(0)).toBe('var(--tnzi-mobile-color-blue)')
    expect(mobileCategoryColor(MOBILE_CATEGORY_COLORS.length)).toBe('var(--tnzi-mobile-color-blue)')
    expect(mobileCategoryColor(-1)).toBe(`var(--tnzi-mobile-color-${MOBILE_CATEGORY_COLORS.at(-1)})`)
  })
})

describe('prompt', () => {
  it('before the shell exists, the browser prompt starts with defaultValue', async () => {
    const prompt = vi.fn(() => 'New name')
    vi.stubGlobal('prompt', prompt)
    await expect(createMobileDialogAdapter().prompt('Rename', { defaultValue: 'Old name' })).resolves.toBe('New name')
    expect(prompt).toHaveBeenCalledWith('Rename', 'Old name')
  })
})
