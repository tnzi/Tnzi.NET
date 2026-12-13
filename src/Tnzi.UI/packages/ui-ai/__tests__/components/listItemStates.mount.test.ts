/**
 * TListItem's states and ways in: `unread` (heavier title, dot, words for a
 * screen reader), `ended` (faded), `to` (a RouterLink when the router is
 * installed, a plain link otherwise), `chevron`, and `metaAlign`.
 */
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, describe, expect, it, onTestFinished } from 'vitest'
import { createApp, defineComponent, h, nextTick, type App } from 'vue'

const { default: TListItem } = await import('../../src/components/layout/TListItem.vue')
const { default: TList } = await import('../../src/components/layout/TList.vue')

let app: App | null = null
let host: HTMLElement | null = null

function mount(render: () => unknown, setup?: (app: App) => void): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render })
  setup?.(app)
  app.mount(host)
  return host
}

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
})

describe('TListItem', () => {
  it('marks an unread row with a dot and words before the title', () => {
    const root = mount(() => h(TListItem, { title: 'Invoice from Acme', unread: true }))
    const row = root.querySelector('[data-list-item]')!
    expect(row.classList.contains('is-unread')).toBe(true)
    expect(root.querySelector('[data-list-unread] .sr-only')!.textContent).toBe('Unread')
    expect(root.querySelector('.t-list-item__title')!.textContent!.trim()).toBe('UnreadInvoice from Acme')
  })

  it('fades an ended row', () => {
    const root = mount(() => h(TListItem, { title: 'Standup', ended: true }))
    expect(root.querySelector('[data-list-item]')!.classList.contains('is-ended')).toBe(true)
  })

  it('links to a string `to` without a router, with a chevron', () => {
    const root = mount(() => h(TListItem, { title: 'Billing', to: '/settings/billing', chevron: true }))
    const link = root.querySelector<HTMLAnchorElement>('a.t-list-item__main')!
    expect(link.getAttribute('href')).toBe('/settings/billing')
    expect(root.querySelector('[data-list-item]')!.classList.contains('is-interactive')).toBe(true)
    expect(link.querySelector('[data-list-chevron]')).not.toBeNull()
  })

  it('uses the installed RouterLink for `to`', async () => {
    const seen: unknown[] = []
    const RouterLink = defineComponent({
      props: { to: { type: [String, Object], required: true } },
      setup(props, { slots }) {
        seen.push(props.to)
        return () => h('a', { href: '#routed', 'data-router-link': '' }, slots.default?.())
      },
    })
    const root = mount(() => h(TListItem, { title: 'Run 12', to: { name: 'run', params: { id: 12 } } }), (a) => a.component('RouterLink', RouterLink))
    await nextTick()
    expect(root.querySelector('[data-router-link]')).not.toBeNull()
    expect(seen).toEqual([{ name: 'run', params: { id: 12 } }])
  })

  it('puts meta on the title line when asked', () => {
    const root = mount(() => h(TListItem, { title: 'Mail', description: 'Hello', metaAlign: 'top' }, { meta: () => '9:30' }))
    expect(root.querySelector('.t-list-item__main')!.classList.contains('is-meta-top')).toBe(true)
  })
})

describe('TList actions column', () => {
  /* No layout in the test DOM: an actions box is 28px per button. */
  function fakeWidths(): void {
    const original = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth')!
    Object.defineProperty(HTMLElement.prototype, 'offsetWidth', {
      configurable: true,
      get(this: HTMLElement) {
        return this.classList.contains('t-list-item__actions-inner') ? this.querySelectorAll('button').length * 28 : 0
      },
    })
    onTestFinished(() => Object.defineProperty(HTMLElement.prototype, 'offsetWidth', original))
  }
  const settle = async () => {
    for (let i = 0; i < 4; i += 1) {
      await Promise.resolve()
      await nextTick()
    }
  }
  const actions = (n: number) => () => Array.from({ length: n }, (_, i) => h('button', { type: 'button' }, String(i)))

  it('reserves the widest row\'s actions on every row, an empty column on a row without any', async () => {
    fakeWidths()
    const root = mount(() =>
      h(TList, null, () => [
        h(TListItem, { title: 'Two' }, { actions: actions(2) }),
        h(TListItem, { title: 'One' }, { actions: actions(1) }),
        h(TListItem, { title: 'None' }),
      ]),
    )
    await settle()
    const columns = Array.from(root.querySelectorAll<HTMLElement>('.t-list-item__actions'))
    expect(columns).toHaveLength(3)
    expect(columns.map((c) => c.style.minWidth)).toEqual(Array(3).fill('calc(56px + var(--tnzi-ai-pad-xs))'))
    expect(columns[2]!.hasAttribute('data-list-actions-spacer')).toBe(true)
    expect(columns[2]!.getAttribute('aria-hidden')).toBe('true')
  })

  it('adds no column to a list whose rows have no actions, nor outside a list', async () => {
    const root = mount(() => [
      h(TList, null, () => [h(TListItem, { title: 'A' }), h(TListItem, { title: 'B' })]),
      h(TListItem, { title: 'Alone' }, { actions: actions(1) }),
    ])
    await settle()
    expect(root.querySelectorAll('[data-list-actions-spacer]')).toHaveLength(0)
    expect(root.querySelector<HTMLElement>('.t-list-item__actions')!.style.minWidth).toBe('')
  })

  it('narrows the column again when the widest row goes', async () => {
    fakeWidths()
    const { ref } = await import('vue')
    const wide = ref(true)
    const root = mount(() =>
      h(TList, null, () => [
        wide.value ? h(TListItem, { key: 'w', title: 'Three' }, { actions: actions(3) }) : null,
        h(TListItem, { key: 'o', title: 'One' }, { actions: actions(1) }),
      ]),
    )
    await settle()
    expect(root.querySelector<HTMLElement>('.t-list-item__actions')!.style.minWidth).toBe('calc(84px + var(--tnzi-ai-pad-xs))')
    wide.value = false
    await settle()
    expect(root.querySelector<HTMLElement>('.t-list-item__actions')!.style.minWidth).toBe('calc(28px + var(--tnzi-ai-pad-xs))')
  })
})

describe('TListItem prefix', () => {
  it('styles a prefix slot that rendered nothing out of the row', () => {
    const css = readFileSync(resolve(__dirname, '../../src/components/layout/TListItem.vue'), 'utf8')
    expect(css).toMatch(/\.t-list-item__prefix:empty\s*\{\s*display:\s*none;/)
  })
})
