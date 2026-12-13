/**
 * Status colours (success / warning / danger, a fill and a text colour each, light and dark)
 * and TMobileProgress, the thin bar for usage against a limit.
 */
import { readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import TMobileProgress from '../src/components/state/TMobileProgress.vue'
import { MOBILE_COMPONENTS } from '../src/components/register'
import * as root from '../src/index'
import { MOBILE_STATUS_COLORS, mobileStatusColor } from '../src/theme/variables'

const css = readFileSync(join(resolve(dirname(fileURLToPath(import.meta.url)), '../src'), 'engine/design-variables.css'), 'utf8')
const light = css.slice(css.indexOf(':where(:root)'), css.indexOf(':where(.dark)'))
const dark = css.slice(css.indexOf(':where(.dark)'))

const luminance = (hex: string) => {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255).map(c => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!
}
const contrast = (a: string, b: string) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi! + 0.05) / (lo! + 0.05)
}

describe('status colours', () => {
  it('declares a fill for each status (the category colour) and a text colour in light and dark', () => {
    expect(light).toContain('--tnzi-mobile-success: var(--tnzi-mobile-color-green);')
    expect(light).toContain('--tnzi-mobile-warning: var(--tnzi-mobile-color-orange);')
    expect(light).toContain('--tnzi-mobile-danger: var(--tnzi-mobile-color-red);')
    for (const status of MOBILE_STATUS_COLORS) {
      expect(light).toMatch(new RegExp(`--tnzi-mobile-${status}-text: #[0-9a-f]{6};`))
      expect(dark).toMatch(new RegExp(`--tnzi-mobile-${status}-text: #[0-9a-f]{6};`))
    }
  })

  it('the text colours read on the page and on lists (4.5:1), light on white and grouped grey, dark on black and the list grey', () => {
    for (const status of MOBILE_STATUS_COLORS) {
      const text = (part: string) => new RegExp(`--tnzi-mobile-${status}-text: (#[0-9a-f]{6});`).exec(part)![1]!
      for (const bg of ['#ffffff', '#f2f2f7']) expect(contrast(text(light), bg), `${status} on ${bg}`).toBeGreaterThanOrEqual(4.5)
      for (const bg of ['#000000', '#1c1c1e']) expect(contrast(text(dark), bg), `${status} on ${bg} (dark)`).toBeGreaterThanOrEqual(4.5)
    }
  })

  it('mobileStatusColor gives the fill or the text variable', () => {
    expect(mobileStatusColor('warning')).toBe('var(--tnzi-mobile-warning)')
    expect(mobileStatusColor('danger', 'text')).toBe('var(--tnzi-mobile-danger-text)')
  })
})

describe('TMobileProgress', () => {
  it('fills the percentage, clamped to 0..100', async () => {
    const w = mount(TMobileProgress, { props: { value: 42 } })
    const fill = () => w.find('.tnzi-mobile-progress__fill').attributes('style')
    expect(fill()).toContain('width: 42%')
    await w.setProps({ value: 130 })
    expect(fill()).toContain('width: 100%')
    await w.setProps({ value: -5 })
    expect(fill()).toContain('width: 0%')
    await w.setProps({ value: Number.NaN })
    expect(fill()).toContain('width: 0%')
  })

  it('takes the tone as a class and the thickness as its height', () => {
    const w = mount(TMobileProgress, { props: { value: 85, tone: 'warning', thickness: 6 } })
    expect(w.classes()).toContain('tnzi-mobile-progress--warning')
    expect(w.attributes('style')).toContain('height: 6px')
    expect(mount(TMobileProgress, { props: { value: 1 } }).classes()).toContain('tnzi-mobile-progress--accent')
  })

  it('is a progressbar with a label and decorative without one', () => {
    const named = mount(TMobileProgress, { props: { value: 66.6, label: 'Weekly limit' } })
    expect(named.attributes()).toMatchObject({ role: 'progressbar', 'aria-label': 'Weekly limit', 'aria-valuenow': '67', 'aria-valuemin': '0', 'aria-valuemax': '100' })
    const plain = mount(TMobileProgress, { props: { value: 10 } })
    expect(plain.attributes('role')).toBeUndefined()
    expect(plain.attributes('aria-hidden')).toBe('true')
  })

  it('the warning and danger fills use the status colours', () => {
    const style = readFileSync(join(resolve(dirname(fileURLToPath(import.meta.url)), '../src'), 'components/state/TMobileProgress.vue'), 'utf8')
    expect(style).toContain('--tnzi-mobile-progress-tone: var(--tnzi-mobile-warning);')
    expect(style).toContain('--tnzi-mobile-progress-tone: var(--tnzi-mobile-danger);')
  })

  it('is registered and exported from the root', () => {
    expect(MOBILE_COMPONENTS.TMobileProgress).toBe(TMobileProgress)
    expect(root.TMobileProgress).toBe(TMobileProgress)
    expect(root.mobileStatusColor).toBe(mobileStatusColor)
    expect(root.createMessageFollow).toBeTypeOf('function')
  })
})
