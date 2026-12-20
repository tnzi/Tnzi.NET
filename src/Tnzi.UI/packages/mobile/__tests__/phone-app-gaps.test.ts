/**
 * Gaps a phone app built only on this package ran into: multi-segment route params, the iOS
 * keyboard leaving a stale visual viewport, attributes on the input and the switch, a colour of
 * the person's own, a collapsible group, a quiet count, toasts with an action that change while
 * shown, the composer's `above` content over the scroll-edge fade, and the "back to latest"
 * button of a conversation.
 */
import { readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { matchMobileRoute, mobileParentChain, rootMatcherFromRoutes, type MobileRoute } from '../src/headless/mobile-routes'
import { isTextEntryElement, usePinnedViewport, MOBILE_VIEWPORT_HEIGHT_VAR, MOBILE_VIEWPORT_TOP_VAR } from '../src/headless/usePinnedViewport'
import { syncElementAttrs } from '../src/components/field-attrs'
import TMobileToggle from '../src/components/form/TMobileToggle.vue'
import TMobileSwatchPicker from '../src/components/form/TMobileSwatchPicker.vue'
import TMobileList from '../src/components/list/TMobileList.vue'
import TMobileListItem from '../src/components/list/TMobileListItem.vue'
import TMobileMessagebar from '../src/components/chat/TMobileMessagebar.vue'
import { createMobileMessageAdapter } from '../src/adapters/message'

const srcDir = join(resolve(dirname(fileURLToPath(import.meta.url)), '../src'))
const readSrc = (path: string) => readFileSync(join(srcDir, path), 'utf8')

const Page = defineComponent({ render: () => null })

describe('route patterns', () => {
  const routes: MobileRoute[] = [
    { path: '/library', component: Page, root: true },
    { path: '/library/drive/:path(.*)', component: Page, parent: (info) => {
      const parts = (info.params.path ?? '').split('/')
      return parts.length > 1 ? `/library/drive/${parts.slice(0, -1).join('/')}` : '/library'
    } },
    { path: '/tags/:tags+', component: Page },
    { path: '/opt/:id?', component: Page },
    { path: '/num/:id(\\d+)', component: Page },
    { path: '/chat/:id', component: Page },
  ]

  it(':path(.*) takes the rest of the address, slashes and all', () => {
    expect(matchMobileRoute(routes, '/library/drive/a/b')?.info.params).toEqual({ path: 'a/b' })
    expect(matchMobileRoute(routes, '/library/drive/a')?.info.params).toEqual({ path: 'a' })
    expect(matchMobileRoute(routes, '/library/drive/%E6%96%87/b?x=1')?.info.params).toEqual({ path: '文/b' })
  })

  it('a deep link in it builds every folder under it', () => {
    const isRoot = rootMatcherFromRoutes(routes)
    expect(mobileParentChain(routes, '/library/drive/a/b/c', { isRoot })).toEqual(['/library', '/library/drive/a', '/library/drive/a/b'])
  })

  it('repeated, optional and regex params', () => {
    expect(matchMobileRoute(routes, '/tags/x/y/z')?.info.params).toEqual({ tags: 'x/y/z' })
    expect(matchMobileRoute(routes, '/tags')).toBeNull()
    expect(matchMobileRoute(routes, '/opt')?.info.params).toEqual({ id: '' })
    expect(matchMobileRoute(routes, '/opt/7')?.info.params).toEqual({ id: '7' })
    expect(matchMobileRoute(routes, '/num/12')?.route.path).toBe('/num/:id(\\d+)')
    expect(matchMobileRoute(routes, '/num/ab')).toBeNull()
    expect(matchMobileRoute(routes, '/chat/1/more')).toBeNull()
    expect(matchMobileRoute(routes, '/chat/1/')?.info.params).toEqual({ id: '1' })
  })
})

describe('pinned viewport: a stale visual viewport after the keyboard closes (iOS)', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    document.body.innerHTML = ''
    document.documentElement.style.removeProperty('overscroll-behavior')
  })

  function viewport(height: number) {
    const listeners: Record<string, () => void> = {}
    const vv = {
      height,
      offsetTop: 0,
      addEventListener: (type: string, fn: () => void) => { listeners[type] = fn },
      removeEventListener: (type: string) => { delete listeners[type] },
    }
    vi.stubGlobal('visualViewport', vv)
    vi.stubGlobal('innerHeight', 844)
    return { vv, listeners }
  }

  it('with no text field focused, a short viewport is stale: full height and the safe area again', async () => {
    vi.useFakeTimers()
    const { vv, listeners } = viewport(844)
    const input = document.createElement('input')
    document.body.appendChild(input)
    const el = document.createElement('div')
    let keyboard!: { value: boolean }
    const w = mount(defineComponent({ setup() { keyboard = usePinnedViewport(ref(el)).keyboardOpen; return () => null } }))
    await nextTick()

    input.focus()
    vv.height = 480
    listeners.resize!()
    expect(keyboard.value).toBe(true)
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('480px')

    // The keyboard closes; iOS keeps reporting the keyboard-open height and sends no resize.
    input.blur()
    vi.advanceTimersByTime(800)
    expect(keyboard.value).toBe(false)
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('')
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_TOP_VAR)).toBe('')

    // A later resize with the same stale height changes nothing.
    listeners.resize!()
    expect(keyboard.value).toBe(false)
    w.unmount()
    vi.useRealTimers()
  })

  it('knows which elements bring up the keyboard', () => {
    const make = (html: string) => {
      const box = document.createElement('div')
      box.innerHTML = html
      return box.firstElementChild
    }
    expect(isTextEntryElement(make('<input>'))).toBe(true)
    expect(isTextEntryElement(make('<input type="email">'))).toBe(true)
    expect(isTextEntryElement(make('<textarea></textarea>'))).toBe(true)
    expect(isTextEntryElement(make('<input type="checkbox">'))).toBe(false)
    expect(isTextEntryElement(make('<button></button>'))).toBe(false)
    expect(isTextEntryElement(null)).toBe(false)
    expect(isTextEntryElement(document.body)).toBe(false)
  })
})

describe('attributes on the field', () => {
  it('false is written as "false" except on boolean attributes, as Vue does', () => {
    const el = document.createElement('input')
    let written = syncElementAttrs(el, { spellcheck: false, autocorrect: 'off', 'aria-invalid': false, required: false, readonly: true, 'data-x': true }, [])
    expect(el.getAttribute('spellcheck')).toBe('false')
    expect(el.getAttribute('aria-invalid')).toBe('false')
    expect(el.hasAttribute('required')).toBe(false)
    expect(el.getAttribute('readonly')).toBe('')
    expect(el.getAttribute('data-x')).toBe('true')
    written = syncElementAttrs(el, { spellcheck: null }, written)
    expect(el.hasAttribute('spellcheck')).toBe(false)
    expect(el.hasAttribute('readonly')).toBe(false)
    expect(written).toEqual([])
  })
})

describe('TMobileToggle', () => {
  const ToggleStub = defineComponent({ name: 'f7-toggle', setup: () => () => h('label', { class: 'toggle' }, [h('input', { type: 'checkbox' }), h('span')]) })

  it('names the checkbox with `label`, and passes aria-* / data-* to it; class stays on the switch', async () => {
    const attrs = ref<Record<string, unknown>>({ 'aria-describedby': 'hint', 'data-test': 't', class: 'mine' })
    const w = mount(defineComponent({ setup: () => () => h(TMobileToggle, { label: 'Notifications', ...attrs.value }) }), { global: { stubs: { 'f7-toggle': ToggleStub } } })
    const input = w.find('input').element
    expect(input.getAttribute('aria-label')).toBe('Notifications')
    expect(input.getAttribute('aria-describedby')).toBe('hint')
    expect(input.getAttribute('data-test')).toBe('t')
    expect(w.find('label').classes()).toContain('mine')
    expect(w.find('label').attributes('aria-label')).toBeUndefined()
    attrs.value = { 'aria-label': 'Own name' }
    await nextTick()
    expect(input.getAttribute('aria-label')).toBe('Own name')
    expect(input.hasAttribute('data-test')).toBe(false)
  })
})

describe('TMobileSwatchPicker custom colour', () => {
  const options = [{ value: 'a', label: 'A', color: '#f00' }, { value: 'b', label: 'B', color: '#0f0' }]

  it('adds a last radio that opens the colour input; picking sets the model to the colour', async () => {
    const w = mount(TMobileSwatchPicker, { props: { modelValue: 'a', options, custom: true, label: 'Colour' }, attachTo: document.body })
    const radios = w.findAll('[role="radio"]')
    expect(radios).toHaveLength(3)
    const custom = radios[2]!
    expect(custom.attributes('aria-label')).toBe('Custom colour')
    expect(custom.attributes('aria-checked')).toBe('false')
    const input = w.find('input[type="color"]')
    const click = vi.spyOn(input.element as HTMLInputElement, 'click')
    await custom.trigger('click')
    expect(click).toHaveBeenCalled()
    ;(input.element as HTMLInputElement).value = '#123456'
    await input.trigger('input')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual(['#123456'])
    w.unmount()
  })

  it('a model matching no option shows in the custom cell, chosen and the tab stop', () => {
    const w = mount(TMobileSwatchPicker, { props: { modelValue: '#ffeeaa', options, custom: true, label: 'Colour', customLabel: 'Other' } })
    const custom = w.findAll('[role="radio"]')[2]!
    expect(custom.attributes('aria-label')).toBe('Other')
    expect(custom.attributes('aria-checked')).toBe('true')
    expect(custom.attributes('tabindex')).toBe('0')
    expect(custom.attributes('style')).toContain('#ffeeaa')
    // A light colour of their own gets a dark check.
    expect(custom.find('path').attributes('stroke')).toContain('rgba(0, 0, 0')
  })

  it('without `custom` nothing changes', () => {
    const w = mount(TMobileSwatchPicker, { props: { modelValue: '#ffeeaa', options, label: 'Colour' } })
    expect(w.findAll('[role="radio"]')).toHaveLength(2)
    expect(w.find('input[type="color"]').exists()).toBe(false)
  })
})

describe('TMobileList collapsible', () => {
  const stubs = {
    'f7-list': defineComponent({ name: 'f7-list', setup: (_p, { slots }) => () => h('div', { class: 'list' }, h('ul', slots.list?.())) }),
    'f7-block-title': defineComponent({ name: 'f7-block-title', setup: (_p, { slots }) => () => h('div', { class: 'block-title' }, slots.default?.()) }),
    'f7-list-item': defineComponent({ name: 'f7-list-item', setup: () => () => h('li') }),
  }

  it('the title is a button that folds the rows and the footer', async () => {
    const w = mount(TMobileList, { props: { title: 'Archived', footer: 'Note', collapsible: true }, slots: { default: () => h('li', 'row') }, global: { stubs } })
    const toggle = w.find('button.tnzi-mobile-list__toggle')
    expect(toggle.text()).toContain('Archived')
    expect(toggle.attributes('aria-expanded')).toBe('true')
    expect(toggle.attributes('aria-controls')).toBe(w.find('.list').attributes('id'))
    await toggle.trigger('click')
    expect(w.emitted('update:collapsed')?.at(-1)).toEqual([true])
    expect(toggle.attributes('aria-expanded')).toBe('false')
    expect((w.find('.list').element as HTMLElement).style.display).toBe('none')
    expect(w.find('.tnzi-mobile-list__footer').exists()).toBe(false)
  })

  it('v-model:collapsed starts it folded; without collapsible the title is plain', () => {
    const folded = mount(TMobileList, { props: { title: 'Archived', collapsible: true, collapsed: true }, global: { stubs } })
    expect((folded.find('.list').element as HTMLElement).style.display).toBe('none')
    const plain = mount(TMobileList, { props: { title: 'Archived', collapsed: true }, global: { stubs } })
    expect(plain.find('button').exists()).toBe(false)
    expect((plain.find('.list').element as HTMLElement).style.display).toBe('')
  })
})

describe('TMobileListItem quiet count', () => {
  it('a quiet badge is the number alone, muted', () => {
    const stubs = { 'f7-list-item': defineComponent({ name: 'f7-list-item', setup: (_p, { attrs }) => () => h('li', { class: attrs.class }) }) }
    const w = mount(TMobileListItem, { props: { title: 'Files', badge: 12, badgeTone: 'quiet' }, global: { stubs } })
    expect(w.find('li').classes()).toContain('tnzi-mobile-list-item--badge-quiet')
    const css = readSrc('engine/components.css')
    expect(css).toContain('.tnzi-mobile-list-item--badge-quiet')
    expect(css).toContain('--tnzi-mobile-badge-quiet-text')
  })
})

describe('TMobileMessagebar above', () => {
  it('wraps the above content in a layer over the scroll-edge fade', () => {
    const Bar = defineComponent({ name: 'f7-messagebar', setup: (_p, { slots }) => () => h('div', { class: 'messagebar' }, [slots['before-inner']?.(), slots['inner-end']?.()]) })
    const w = mount(TMobileMessagebar, { slots: { above: () => h('div', { class: 'reply' }, 'Reply') }, global: { stubs: { 'f7-messagebar': Bar } } })
    expect(w.find('.tnzi-mobile-messagebar__above .reply').exists()).toBe(true)
    expect(readSrc('components/chat/TMobileMessagebar.vue')).toMatch(/\.tnzi-mobile-messagebar__above \{[^}]*z-index: 1/)
  })
})

describe('toasts with an action, changed while shown', () => {
  afterEach(() => {
    vi.useRealTimers()
    document.body.innerHTML = ''
  })

  it('before the shell: the action button runs and closes; update changes the text and the kind', () => {
    vi.useFakeTimers()
    const message = createMobileMessageAdapter()
    const onClick = vi.fn()
    const handle = message.open!('Deleted', { type: 'success', action: { label: 'Undo', onClick } })
    const toast = document.querySelector('.tnzi-mobile-toast--success')!
    expect(toast.textContent).toContain('Deleted')
    handle.update('Deleted 2 items')
    expect(toast.textContent).toContain('Deleted 2 items')
    toast.querySelector<HTMLButtonElement>('.tnzi-mobile-toast__action')!.click()
    expect(onClick).toHaveBeenCalledTimes(1)
    expect(document.querySelector('.tnzi-mobile-toast')).toBeNull()
  })

  it('a loading toast that becomes a success closes after its new duration; text is never HTML', () => {
    vi.useFakeTimers()
    const message = createMobileMessageAdapter()
    const handle = message.open!('<b>Uploading</b>', { type: 'loading' })
    const toast = document.querySelector('.tnzi-mobile-toast--loading')!
    expect(toast.querySelector('b')).toBeNull()
    expect(toast.textContent).toBe('<b>Uploading</b>')
    vi.advanceTimersByTime(60_000)
    handle.update('Uploaded', { type: 'success', duration: 1000 })
    expect(toast.classList.contains('tnzi-mobile-toast--success')).toBe(true)
    expect(toast.getAttribute('role')).toBe('status')
    vi.advanceTimersByTime(999)
    expect(document.querySelector('.tnzi-mobile-toast')).not.toBeNull()
    vi.advanceTimersByTime(1)
    expect(document.querySelector('.tnzi-mobile-toast')).toBeNull()
    // Updating a closed toast does nothing.
    handle.update('Late')
    expect(document.querySelector('.tnzi-mobile-toast')).toBeNull()
  })

  it('a toast with an action stays longer by default', () => {
    vi.useFakeTimers()
    createMobileMessageAdapter().open!('Archived', { action: { label: 'Undo', onClick: () => undefined } })
    vi.advanceTimersByTime(4000)
    expect(document.querySelector('.tnzi-mobile-toast')).not.toBeNull()
    vi.advanceTimersByTime(1000)
    expect(document.querySelector('.tnzi-mobile-toast')).toBeNull()
  })
})
