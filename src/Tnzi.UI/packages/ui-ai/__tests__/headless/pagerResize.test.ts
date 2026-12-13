/**
 * The arithmetic behind `TPager` (which pages to show, the rows a page holds)
 * and `TResizeHandle` (a pane's size from a drag or a key).
 */
import { describe, expect, it } from 'vitest'
import { clampPage, pageCountOf, pageRange, pagerEntries } from '../../src/components/controls/pager'
import { clampSize, sizeFromDrag, sizeFromKey } from '../../src/components/layout/resize-handle'

const shown = (entries: ReturnType<typeof pagerEntries>) => entries.map((e) => (e.kind === 'page' ? e.page : '…'))

describe('pager', () => {
  it('counts pages from a total, at least one', () => {
    expect(pageCountOf(0, 20)).toBe(1)
    expect(pageCountOf(312, 20)).toBe(16)
    expect(pageCountOf(40, 20)).toBe(2)
  })

  it('keeps a page within 1 and the count', () => {
    expect(clampPage(0, 5)).toBe(1)
    expect(clampPage(9, 5)).toBe(5)
    expect(clampPage(3, 5)).toBe(3)
  })

  it('shows every page when they fit', () => {
    expect(shown(pagerEntries(2, 7))).toEqual([1, 2, 3, 4, 5, 6, 7])
  })

  it('leaves pages out on both sides of the middle', () => {
    expect(shown(pagerEntries(10, 20))).toEqual([1, '…', 9, 10, 11, '…', 20])
  })

  it('keeps the same number of entries near either end', () => {
    expect(shown(pagerEntries(1, 20))).toEqual([1, 2, 3, 4, 5, '…', 20])
    expect(shown(pagerEntries(20, 20))).toEqual([1, '…', 16, 17, 18, 19, 20])
  })

  it('gives the rows of a page, the last one short', () => {
    expect(pageRange(2, 20, 312)).toEqual({ from: 21, to: 40 })
    expect(pageRange(16, 20, 312)).toEqual({ from: 301, to: 312 })
    expect(pageRange(1, 20, 0)).toEqual({ from: 0, to: 0 })
  })
})

describe('resize handle', () => {
  const range = { min: 200, max: 600 }

  it('clamps and rounds a size', () => {
    expect(clampSize(100, range)).toBe(200)
    expect(clampSize(900, range)).toBe(600)
    expect(clampSize(300.4, range)).toBe(300)
  })

  it('grows a pane by its end edge when dragged forward, by its start edge when dragged back', () => {
    expect(sizeFromDrag(300, 50, 1, range)).toBe(350)
    expect(sizeFromDrag(300, 50, -1, range)).toBe(250)
  })

  it('moves by a step on the arrows, a bigger one with Shift, to the ends on Home and End', () => {
    const at = { direction: 1 as const, orientation: 'vertical' as const, ...range }
    expect(sizeFromKey('ArrowRight', 300, at)).toBe(316)
    expect(sizeFromKey('ArrowLeft', 300, { ...at, shift: true })).toBe(236)
    expect(sizeFromKey('Home', 300, at)).toBe(200)
    expect(sizeFromKey('End', 300, at)).toBe(600)
    expect(sizeFromKey('ArrowDown', 300, at)).toBeNull()
    expect(sizeFromKey('ArrowDown', 300, { ...at, orientation: 'horizontal' })).toBe(316)
    expect(sizeFromKey('ArrowRight', 300, { ...at, direction: -1 })).toBe(284)
  })
})
