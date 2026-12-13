/** `TCollapsible`: a heading button that opens and closes its content. */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'

const { default: TCollapsible } = await import('../../src/components/layout/TCollapsible.vue')

let app: App | null = null
let host: HTMLElement | null = null

function mount(render: () => unknown): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render })
  app.mount(host)
  return host
}

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
})

const toggle = (root: HTMLElement) => root.querySelector<HTMLButtonElement>('[data-collapsible-toggle]')!
const body = (root: HTMLElement) => root.querySelector<HTMLElement>('[data-collapsible-body]')

describe('TCollapsible', () => {
  it('starts closed with nothing rendered, opens on the heading, and keeps the content when closed again', async () => {
    const root = mount(() => h(TCollapsible, { title: 'Advanced settings' }, { default: () => h('input', { class: 'field' }) }))
    expect(toggle(root).getAttribute('aria-expanded')).toBe('false')
    expect(toggle(root).textContent).toContain('Advanced settings')
    expect(body(root)).toBeNull()

    toggle(root).click()
    await nextTick()
    expect(toggle(root).getAttribute('aria-expanded')).toBe('true')
    const region = body(root)!
    expect(region.getAttribute('role')).toBe('region')
    expect(region.getAttribute('aria-labelledby')).toBe(toggle(root).id)
    expect(toggle(root).getAttribute('aria-controls')).toBe(region.id)
    const field = root.querySelector<HTMLInputElement>('.field')!
    field.value = 'typed'

    toggle(root).click()
    await nextTick()
    expect(toggle(root).getAttribute('aria-expanded')).toBe('false')
    expect(body(root)!.style.display).toBe('none')
    expect(root.querySelector<HTMLInputElement>('.field')).toBe(field)
    expect(field.value).toBe('typed')
  })

  it('follows v-model:open both ways', async () => {
    const open = ref(true)
    const root = mount(() =>
      h(TCollapsible, { title: 'Build output', open: open.value, 'onUpdate:open': (v: boolean) => (open.value = v) }, { default: () => 'log' }),
    )
    expect(body(root)!.style.display).toBe('')
    toggle(root).click()
    await nextTick()
    expect(open.value).toBe(false)
    open.value = true
    await nextTick()
    expect(toggle(root).getAttribute('aria-expanded')).toBe('true')
  })

  it('starts open with defaultOpen, renders closed content with eager, and does nothing disabled', async () => {
    expect(body(mount(() => h(TCollapsible, { title: 'A', defaultOpen: true }, { default: () => 'x' })))).not.toBeNull()
    app?.unmount()
    document.body.innerHTML = ''
    const eager = mount(() => h(TCollapsible, { title: 'B', eager: true }, { default: () => 'x' }))
    expect(body(eager)!.style.display).toBe('none')
    app?.unmount()
    document.body.innerHTML = ''
    const off = mount(() => h(TCollapsible, { title: 'C', disabled: true }, { default: () => 'x' }))
    toggle(off).click()
    await nextTick()
    expect(toggle(off).disabled).toBe(true)
    expect(body(off)).toBeNull()
  })

  it('puts #end outside the button, wraps a heading level, and draws the card variant', () => {
    const root = mount(() =>
      h(TCollapsible, { title: 'Dockerfile', variant: 'card', headingLevel: 3 }, { end: () => h('button', { class: 'copy' }, 'Copy'), default: () => 'FROM node' }),
    )
    expect(root.querySelector('.t-collapsible')!.classList.contains('t-collapsible--card')).toBe(true)
    expect(toggle(root).parentElement!.tagName).toBe('H3')
    expect(toggle(root).contains(root.querySelector('.copy'))).toBe(false)
    expect(root.querySelector('.t-collapsible__end .copy')).not.toBeNull()
  })

  it('takes a size tier like a control, follows the surrounding text with inherit, and keeps its own look unset', () => {
    const tier = mount(() => h(TCollapsible, { title: 'Details', size: 'tiny' }, { default: () => 'x' }))
    const sized = tier.querySelector('.t-collapsible')!
    expect(sized.classList.contains('t-sized')).toBe(true)
    expect(sized.getAttribute('data-size')).toBe('tiny')
    app?.unmount()
    document.body.innerHTML = ''

    const inherit = mount(() => h(TCollapsible, { title: 'Details', size: 'inherit' }, { default: () => 'x' }))
    const own = inherit.querySelector('.t-collapsible')!
    expect(own.classList.contains('t-collapsible--inherit')).toBe(true)
    expect(own.classList.contains('t-sized')).toBe(false)
    expect(own.hasAttribute('data-size')).toBe(false)
    app?.unmount()
    document.body.innerHTML = ''

    const plain = mount(() => h(TCollapsible, { title: 'Details' }, { default: () => 'x' })).querySelector('.t-collapsible')!
    expect(plain.classList.contains('t-sized')).toBe(false)
    expect(plain.classList.contains('t-collapsible--inherit')).toBe(false)
  })
})
