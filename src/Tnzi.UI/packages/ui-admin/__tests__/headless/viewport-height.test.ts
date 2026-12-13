import { afterEach, describe, expect, it, vi } from 'vitest'
import { __resetViewportHeightUnitForTests, vh, viewportHeightUnit } from '../../src/headless/viewport-height'

describe('viewportHeightUnit', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    __resetViewportHeightUnitForTests()
  })

  it('is dvh where the browser supports it', () => {
    vi.stubGlobal('CSS', { supports: (property: string, value: string) => property === 'height' && value === '1dvh' })
    __resetViewportHeightUnitForTests()
    expect(viewportHeightUnit()).toBe('dvh')
    expect(vh(100)).toBe('100dvh')
  })

  it('falls back to vh where the browser has no dvh', () => {
    vi.stubGlobal('CSS', { supports: () => false })
    __resetViewportHeightUnitForTests()
    expect(viewportHeightUnit()).toBe('vh')
    expect(vh(55)).toBe('55vh')
  })

  it('is dvh where CSS.supports cannot be asked', () => {
    vi.stubGlobal('CSS', undefined)
    __resetViewportHeightUnitForTests()
    expect(vh(100)).toBe('100dvh')
  })
})
