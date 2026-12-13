import { describe, it, expect, afterEach } from 'vitest'

// The variables are set on the element read: this DOM does not inherit custom
// properties into computed style.
import { CHART_PALETTE_SIZE, resolveChartPalette, resolveCssColor } from '../../src/headless/chart-colors'

afterEach(() => {
  document.body.removeAttribute('style')
})

describe('chart colours', () => {
  it('passes a plain colour through', () => {
    expect(resolveCssColor('#0ea5e9', document.body)).toBe('#0ea5e9')
  })

  it('reads a variable, in either form, and falls back when it is unset', () => {
    document.body.style.setProperty('--brand', '#123456')
    expect(resolveCssColor('var(--brand)', document.body)).toBe('#123456')
    expect(resolveCssColor('--brand', document.body)).toBe('#123456')
    expect(resolveCssColor('var(--missing, #abcdef)', document.body)).toBe('#abcdef')
    expect(resolveCssColor('var(--missing)', document.body)).toBeUndefined()
  })

  it('reads the theme palette in order, skipping unset entries', () => {
    document.body.style.setProperty('--tnzi-admin-chart-1', '#111111')
    document.body.style.setProperty('--tnzi-admin-chart-3', '#333333')
    expect(CHART_PALETTE_SIZE).toBe(8)
    expect(resolveChartPalette(document.body)).toEqual(['#111111', '#333333'])
  })

  it('uses the given colours instead of the theme palette', () => {
    document.body.style.setProperty('--ok', '#00aa00')
    expect(resolveChartPalette(document.body, ['var(--ok)', '#ff0000'])).toEqual(['#00aa00', '#ff0000'])
  })
})
