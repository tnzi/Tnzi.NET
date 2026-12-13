/**
 * TSegmented's `overflow`: which options fold into "More" (`foldedOptions`),
 * and the group mounted with `menu` and `scroll`.
 *
 * happy-dom lays nothing out, so each option is given its width and the
 * container its room here.
 */
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'
import { foldedOptions } from '../../src/components/layout/segmented-overflow'

const { default: TSegmented } = await import('../../src/components/layout/TSegmented.vue')

describe('foldedOptions', () => {
  const base = { widths: [60, 60, 60, 60, 60], moreWidth: 32, gap: 2, padding: 2 }

  it('folds nothing when the row holds them all', () => {
    expect(foldedOptions({ ...base, available: 312, chosen: 0 })).toEqual([])
  })

  it('folds the options from the end, leaving room for "More"', () => {
    /* 2 + 60 + 2 + 60 + 2 + 32 + 2 = 160: two options and the button. */
    expect(foldedOptions({ ...base, available: 170, chosen: 0 })).toEqual([2, 3, 4])
  })

  it('keeps the chosen option in the row even when it is late', () => {
    expect(foldedOptions({ ...base, available: 170, chosen: 4 })).toEqual([1, 2, 3])
  })

  it('folds every other option when only the chosen one fits', () => {
    expect(foldedOptions({ ...base, available: 80, chosen: 2 })).toEqual([0, 1, 3, 4])
  })
})

let app: App | null = null
let host: HTMLElement | null = null
const realRect = HTMLElement.prototype.getBoundingClientRect
let room = 500

function mount(render: () => unknown): HTMLElement {
  host = document.createElement('div')
  Object.defineProperty(host, 'clientWidth', { get: () => room, configurable: true })
  document.body.appendChild(host)
  app = createApp({ render })
  app.mount(host)
  return host
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

const options = ['one', 'two', 'three', 'four', 'five'].map((value) => ({ value, label: value.toUpperCase(), badge: value === 'five' ? 2 : undefined }))

beforeEach(() => {
  HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) {
    const width = this.getAttribute('role') === 'radio' ? 60 : 0
    return { left: 0, top: 0, right: width, bottom: 24, width, height: 24, x: 0, y: 0, toJSON() {} } as DOMRect
  }
})

afterEach(() => {
  HTMLElement.prototype.getBoundingClientRect = realRect
  app?.unmount()
  host?.remove()
  app = null
  host = null
  room = 500
  document.body.innerHTML = ''
})

describe('TSegmented overflow="menu"', () => {
  it('shows every option when they fit', async () => {
    const root = mount(() => h(TSegmented, { modelValue: 'one', options, label: 'Views', overflow: 'menu' }))
    await settle()
    expect(root.querySelectorAll('.is-folded')).toHaveLength(0)
    expect(root.querySelector('[data-segment-more]')).toBeNull()
  })

  it('folds what does not fit into "More", keeps the chosen one, and picks from the menu', async () => {
    room = 170
    const value = ref('four')
    const root = mount(() =>
      h(TSegmented, { modelValue: value.value, 'onUpdate:modelValue': (v: string) => (value.value = v), options, label: 'Views', overflow: 'menu' }),
    )
    await settle()
    const folded = () => Array.from(root.querySelectorAll<HTMLElement>('.is-folded')).map((el) => el.dataset.value)
    expect(folded()).toEqual(['two', 'three', 'five'])
    const more = root.querySelector<HTMLButtonElement>('.t-segmented__more')!
    expect(more.getAttribute('aria-label')).toBe('More')
    /* "five" carries a badge: the button says something folded wants a look. */
    expect(more.querySelector('.t-segmented__more-dot')).not.toBeNull()
    more.click()
    await settle()
    const items = Array.from(document.querySelectorAll<HTMLElement>('[data-folded-value]'))
    expect(items.map((el) => el.dataset.foldedValue)).toEqual(['two', 'three', 'five'])
    items[1]!.click()
    await settle()
    expect(value.value).toBe('three')
    expect(folded()).toEqual(['two', 'four', 'five'])
  })

  it('still moves through every option with the arrow keys', async () => {
    room = 170
    const value = ref('one')
    const root = mount(() =>
      h(TSegmented, { modelValue: value.value, 'onUpdate:modelValue': (v: string) => (value.value = v), options, label: 'Views', overflow: 'menu' }),
    )
    await settle()
    root.querySelector<HTMLElement>('[data-value="one"]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true }))
    await settle()
    expect(value.value).toBe('five')
    expect(root.querySelector('[data-value="five"]')!.classList.contains('is-folded')).toBe(false)
  })
})

describe('TSegmented overflow="scroll"', () => {
  it('scrolls inside itself and shows an arrow on each side that has more', async () => {
    const root = mount(() => h(TSegmented, { modelValue: 'one', options, label: 'Views', overflow: 'scroll' }))
    const group = root.querySelector<HTMLElement>('.t-segmented')!
    expect(group.classList.contains('t-segmented--scroll')).toBe(true)
    Object.defineProperty(group, 'clientWidth', { get: () => 150, configurable: true })
    Object.defineProperty(group, 'scrollWidth', { get: () => 320, configurable: true })
    group.scrollLeft = 0
    group.dispatchEvent(new Event('scroll'))
    await settle()
    expect(root.querySelector('[data-segment-scroll="start"]')).toBeNull()
    expect(root.querySelector('[data-segment-scroll="end"]')).not.toBeNull()
    group.scrollLeft = 170
    group.dispatchEvent(new Event('scroll'))
    await settle()
    expect(root.querySelector('[data-segment-scroll="start"]')).not.toBeNull()
    expect(root.querySelector('[data-segment-scroll="end"]')).toBeNull()
  })

  it('leaves the default group as it was', async () => {
    const root = mount(() => h(TSegmented, { modelValue: 'one', options, label: 'Views' }))
    await settle()
    const group = root.querySelector('.t-segmented')!
    expect(group.classList.contains('t-segmented--scroll')).toBe(false)
    expect(group.classList.contains('t-segmented--menu')).toBe(false)
    expect(root.querySelector('[data-segment-scroll], [data-segment-more]')).toBeNull()
  })
})
