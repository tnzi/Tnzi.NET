/**
 * The categorical palette and TSwatchPicker on it:
 *
 * - `normalizeHex`, `readsDarkOn`, `paletteSwatches`;
 * - without `options` the picker offers the palette, named in the
 *   interface's words, valued by colour name;
 * - `custom`: the last swatch opens a panel whose hex field and system picker
 *   set the value as `#rrggbb`; a value outside the options shows on it, checked.
 */
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'
import { PALETTE_COLORS, normalizeHex, paletteSwatches, readsDarkOn } from '../../src/components/controls/palette'

const { default: TSwatchPicker } = await import('../../src/components/controls/TSwatchPicker.vue')

let app: App | null = null
let host: HTMLElement | null = null

function mount(render: () => unknown): HTMLElement {
  host = document.createElement('div')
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

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
})

describe('palette', () => {
  it('normalizes hex colours and refuses the rest', () => {
    expect(normalizeHex('#ABC')).toBe('#aabbcc')
    expect(normalizeHex(' 3E63DD ')).toBe('#3e63dd')
    expect(normalizeHex('#12345')).toBeNull()
    expect(normalizeHex('teal')).toBeNull()
  })

  it('says which colours take dark text', () => {
    expect(readsDarkOn('#ffc53d')).toBe(true)
    expect(readsDarkOn('#3e63dd')).toBe(false)
  })

  it('lists every palette colour as a token, yellow with a dark check', () => {
    const swatches = paletteSwatches((c) => c.toUpperCase())
    expect(swatches.map((s) => s.value)).toEqual([...PALETTE_COLORS])
    expect(swatches.find((s) => s.value === 'teal')!.color).toBe('var(--tnzi-ai-palette-teal)')
    expect(swatches.find((s) => s.value === 'yellow')!.checkColor).toBeTruthy()
  })

  it('declares every palette colour in both modes of the stylesheet', () => {
    const css = readFileSync(resolve(__dirname, '../../src/styles/tokens.css'), 'utf8')
    for (const color of PALETTE_COLORS) expect(css).toContain(`--tnzi-ai-palette-${color}:`)
    for (const token of ['keyword', 'string', 'number', 'comment', 'function', 'added', 'removed']) {
      expect(css.match(new RegExp(`--tnzi-ai-code-${token}:`, 'g'))).toHaveLength(2)
    }
  })
})

describe('TSwatchPicker', () => {
  it('offers the palette when given no options', async () => {
    const value = ref<string | null>('teal')
    const root = mount(() => h(TSwatchPicker, { label: 'Colour', modelValue: value.value, 'onUpdate:modelValue': (v: string | null) => (value.value = v) }))
    await settle()
    const swatches = Array.from(root.querySelectorAll<HTMLElement>('[role=radio]'))
    expect(swatches.map((s) => s.dataset.value)).toEqual([...PALETTE_COLORS])
    expect(swatches.find((s) => s.dataset.value === 'grey')!.getAttribute('aria-label')).toBe('Gray')
    expect(root.querySelector('[aria-checked=true]')!.getAttribute('data-value')).toBe('teal')
    swatches[0]!.click()
    expect(value.value).toBe('red')
  })

  it('sets any colour through the custom swatch and shows it there', async () => {
    const value = ref<string | null>('teal')
    const root = mount(() => h(TSwatchPicker, { label: 'Colour', custom: true, modelValue: value.value, 'onUpdate:modelValue': (v: string | null) => (value.value = v) }))
    await settle()
    const custom = root.querySelector<HTMLButtonElement>('[data-swatch-custom]')!
    expect(custom.classList.contains('is-selected')).toBe(false)
    custom.click()
    await settle()
    const hex = root.querySelector<HTMLInputElement>('[data-swatch-hex]')!
    hex.value = '#ABC'
    hex.dispatchEvent(new Event('input'))
    hex.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }))
    await settle()
    expect(value.value).toBe('#aabbcc')
    expect(custom.classList.contains('is-selected')).toBe(true)
    expect(custom.getAttribute('aria-label')).toBe('Custom color: #aabbcc')
    expect(root.querySelector('[role=radio][aria-checked=true]')).toBeNull()

    const native = root.querySelector<HTMLInputElement>('[data-swatch-native]')!
    native.value = '#112233'
    native.dispatchEvent(new Event('input'))
    await settle()
    expect(value.value).toBe('#112233')
  })

  it('leaves the value alone for a hex that is not one', async () => {
    const value = ref<string | null>('teal')
    const root = mount(() => h(TSwatchPicker, { label: 'Colour', custom: true, modelValue: value.value, 'onUpdate:modelValue': (v: string | null) => (value.value = v) }))
    root.querySelector<HTMLButtonElement>('[data-swatch-custom]')!.click()
    await settle()
    const hex = root.querySelector<HTMLInputElement>('[data-swatch-hex]')!
    hex.value = 'nope'
    hex.dispatchEvent(new Event('input'))
    await settle()
    expect(hex.getAttribute('aria-invalid')).toBe('true')
    hex.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }))
    expect(value.value).toBe('teal')
  })
})
