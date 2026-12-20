/**
 * TTabStrip: editor tabs. The tabs pattern (tablist, one tab in the Tab order,
 * Left / Right / Home / End choose), closing by the button, a middle click and
 * Delete, the dirty dot with its words, and the current tab scrolled into view.
 * Visibility of the close button on hover is CSS, read from the stylesheet.
 */
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'
import type { TabStripTab } from '../../src/components/layout/TTabStrip.vue'

const { default: TTabStrip } = await import('../../src/components/layout/TTabStrip.vue')

let app: App | null = null
let host: HTMLElement | null = null
afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
})

const TABS: TabStripTab[] = [
  { id: 'a', label: 'App.vue', icon: 'lucide:file-code', title: 'src/App.vue' },
  { id: 'b', label: 'main.ts', dirty: true },
  { id: 'c', label: 'README.md', closable: false },
]

function mountStrip(initial = 'a') {
  const current = ref(initial)
  const tabs = ref<TabStripTab[]>(TABS)
  const closed: string[] = []
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({
    render: () =>
      h(TTabStrip, {
        modelValue: current.value,
        tabs: tabs.value,
        label: 'Open files',
        panelId: 'editor',
        'onUpdate:modelValue': (id: string) => (current.value = id),
        onClose: (id: string) => {
          closed.push(id)
          tabs.value = tabs.value.filter((t) => t.id !== id)
        },
      }),
  })
  app.mount(host)
  const tab = (id: string) => host!.querySelector<HTMLButtonElement>(`[data-tab-id="${id}"]`)!
  return { el: host, current, closed, tab }
}

describe('TTabStrip', () => {
  it('is a tablist with the current tab selected and alone in the Tab order', () => {
    const { el, tab } = mountStrip('b')
    const list = el.querySelector('[role="tablist"]')!
    expect(list.getAttribute('aria-label')).toBe('Open files')
    const tabs = Array.from(el.querySelectorAll('[role="tab"]'))
    expect(tabs.map((t) => t.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false'])
    expect(tabs.map((t) => t.getAttribute('tabindex'))).toEqual(['-1', '0', '-1'])
    expect(tab('a').getAttribute('aria-controls')).toBe('editor')
  })

  it('chooses with a click and with Left / Right / Home / End, moving focus', async () => {
    const { current, tab } = mountStrip('a')
    tab('b').click()
    await nextTick()
    expect(current.value).toBe('b')
    tab('b').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await nextTick()
    await nextTick()
    expect(current.value).toBe('c')
    expect(document.activeElement).toBe(tab('c'))
    tab('c').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await nextTick()
    expect(current.value).toBe('a')
    tab('a').dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true }))
    await nextTick()
    expect(current.value).toBe('c')
    tab('c').dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', bubbles: true }))
    await nextTick()
    expect(current.value).toBe('a')
    tab('a').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true }))
    await nextTick()
    expect(current.value).toBe('c')
  })

  it('closes by its button, a middle click and Delete; a tab marked not closable has none', async () => {
    const { el, closed, tab } = mountStrip('a')
    const close = (id: string) => tab(id).parentElement!.querySelector<HTMLButtonElement>('[data-tab-close]')
    expect(close('a')!.getAttribute('aria-label')).toBe('Close App.vue')
    expect(close('a')!.getAttribute('tabindex')).toBe('-1')
    expect(close('c')).toBeNull()
    close('a')!.click()
    await nextTick()
    expect(closed).toEqual(['a'])

    tab('b').dispatchEvent(new MouseEvent('auxclick', { button: 1, bubbles: true, cancelable: true }))
    await nextTick()
    expect(closed).toEqual(['a', 'b'])

    tab('c').dispatchEvent(new KeyboardEvent('keydown', { key: 'Delete', bubbles: true }))
    tab('c').dispatchEvent(new MouseEvent('auxclick', { button: 1, bubbles: true }))
    await nextTick()
    expect(closed).toEqual(['a', 'b'])
    expect(el.querySelectorAll('[role="tab"]')).toHaveLength(1)
  })

  it('marks a dirty tab with a dot and says so', () => {
    const { tab } = mountStrip('a')
    expect(tab('b').textContent).toContain('Unsaved changes')
    expect(tab('b').parentElement!.querySelector('[data-tab-dirty]')).not.toBeNull()
    expect(tab('a').parentElement!.querySelector('[data-tab-dirty]')).toBeNull()
  })

  it('scrolls the current tab into view when it changes', async () => {
    const { el, current, tab } = mountStrip('a')
    const strip = el.querySelector<HTMLElement>('[data-tab-strip]')!
    Object.defineProperty(strip, 'clientWidth', { configurable: true, value: 100 })
    Object.defineProperty(tab('c').parentElement!, 'offsetLeft', { configurable: true, value: 300 })
    Object.defineProperty(tab('c').parentElement!, 'offsetWidth', { configurable: true, value: 80 })
    current.value = 'c'
    await nextTick()
    await nextTick()
    expect(strip.scrollLeft).toBe(280)
  })

  it('shows the close button on the current tab, on hover, on keyboard focus and on a touch screen', () => {
    const sfc = readFileSync(resolve(__dirname, '../../src/components/layout/TTabStrip.vue'), 'utf8')
    for (const state of ['.is-current', ':hover', ':has(:focus-visible)']) expect(sfc).toContain(`.t-tab-strip__tab${state} .t-tab-strip__x`)
    expect(sfc).toMatch(/@media \(hover: none\) \{\s*\.t-tab-strip__x \{\s*opacity: 1;/)
  })
})
