/**
 * The `width` of the field controls: a named width (the theme's
 * `--tnzi-ai-width-*`) or any length, on the field's own box, so a setting
 * row's control column leaves a field that has one at its own width.
 */
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, h, type App, type Component } from 'vue'
import { fieldWidthStyle } from '../../src/components/controls/field-width'

const { default: TSelect } = await import('../../src/components/controls/TSelect.vue')
const { default: TSearchSelect } = await import('../../src/components/controls/TSearchSelect.vue')
const { default: TMultiSelect } = await import('../../src/components/controls/TMultiSelect.vue')
const { default: TField } = await import('../../src/components/controls/TField.vue')

let app: App | null = null
let host: HTMLElement | null = null

function mount(root: Component): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(root)
  app.mount(host)
  return host
}

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
})

const options = [{ value: 'a', label: 'A' }]

describe('fieldWidthStyle', () => {
  it('names a width by its token, takes a number as px and any other length as it is', () => {
    expect(fieldWidthStyle('sm')).toEqual({ width: 'var(--tnzi-ai-width-sm)' })
    expect(fieldWidthStyle('2xs')).toEqual({ width: 'var(--tnzi-ai-width-2xs)' })
    expect(fieldWidthStyle(200)).toEqual({ width: '200px' })
    expect(fieldWidthStyle('12rem')).toEqual({ width: '12rem' })
    expect(fieldWidthStyle(undefined)).toBeUndefined()
  })
})

describe('the width of a field', () => {
  it.each([
    ['TSelect', () => h(TSelect, { modelValue: 'a', options, width: 'sm' }), '.t-select-field'],
    ['TSearchSelect', () => h(TSearchSelect, { modelValue: 'a', options, width: 'sm' }), '.t-search-select'],
    ['TMultiSelect', () => h(TMultiSelect, { modelValue: [], options, width: 'sm' }), '.t-multi-select'],
    ['TField', () => h(TField, { label: 'Name', width: 'sm' }), '.t-field'],
  ] as const)('%s puts it on its own box and marks it', (_, render, selector) => {
    const root = mount(render)
    const box = root.querySelector<HTMLElement>(selector)!
    expect(box.style.width).toBe('var(--tnzi-ai-width-sm)')
    expect(box.hasAttribute('data-width')).toBe(true)
  })

  it('lets a style written on the field win', () => {
    const root = mount(() => h(TSelect, { modelValue: 'a', options, width: 'sm', style: 'width: 99px' }))
    expect(root.querySelector<HTMLElement>('.t-select-field')!.style.width).toBe('99px')
  })
})

describe("a setting row's control column", () => {
  const sfc = readFileSync(resolve(__dirname, '../../src/components/layout/TSettingRow.vue'), 'utf8')

  it('leaves a field with a width prop, a width style or a w-* class at its own width', () => {
    const rules = [...sfc.matchAll(/:slotted\(:is\([^)]*\):not\(([^{]*)\)\)\s*\{/g)].map((m) => m[1]!)
    expect(rules.length).toBe(2)
    for (const not of rules) {
      expect(not).toContain('[data-width]')
      expect(not).toContain("[style*='width']")
      expect(not).toContain("[class^='w-']")
      expect(not).toContain("[class*=' w-']")
    }
  })
})
