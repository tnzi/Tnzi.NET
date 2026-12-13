/**
 * The pure rules behind `TTagInput` (splitting and adding tags), `TInputNumber`
 * (reading, stepping and bounding a number) and `TCarousel` (where a key or a
 * swipe lands).
 */
import { describe, expect, it } from 'vitest'
import { addTags, checkTag, hasTagSeparator, splitTagText, tagLabelOf } from '../../src/components/controls/tag-input'
import { decimalsOf, normalizeNumber, parseNumberText, stepNumber } from '../../src/components/controls/input-number'
import {
  CAROUSEL_EDGE_RESISTANCE,
  carouselKeyTarget,
  clampSlide,
  followFinger,
  ownsKeys,
  swipeTarget,
} from '../../src/components/layout/carousel'

describe('tag rules', () => {
  it('splits at separators and line breaks, trimming and dropping empty pieces', () => {
    expect(splitTagText(' rust, go,,\nzig\r\n')).toEqual(['rust', 'go', 'zig'])
    expect(splitTagText('a;b c', [';'])).toEqual(['a', 'b c'])
    expect(hasTagSeparator('one')).toBe(false)
    expect(hasTagSeparator('one,two')).toBe(true)
    expect(hasTagSeparator('one\ntwo', [';'])).toBe(true)
  })

  it('adds in order, refusing duplicates (case aside), extra items and long or invalid ones', () => {
    const validate = (v: string) => (v.includes('.') ? null : 'Not a domain')
    const result = addTags(['a.com'], ['b.com', 'A.COM', 'nodot', 'b.com', 'waytoolong.example.com', 'c.com', 'd.com'], {
      max: 3,
      maxLength: 12,
      validate,
    })
    expect(result.tags).toEqual(['a.com', 'b.com', 'c.com'])
    expect(result.rejected).toEqual([
      { value: 'A.COM', reason: 'duplicate' },
      { value: 'nodot', reason: 'invalid', message: 'Not a domain' },
      { value: 'b.com', reason: 'duplicate' },
      { value: 'waytoolong.example.com', reason: 'tooLong' },
      { value: 'd.com', reason: 'tooMany' },
    ])
  })

  it('keeps the list given unchanged and honours caseSensitive', () => {
    const current = ['Rust']
    const result = addTags(current, ['rust'], { caseSensitive: true })
    expect(result.tags).toEqual(['Rust', 'rust'])
    expect(current).toEqual(['Rust'])
  })

  it('counts characters, not UTF-16 units, and takes a validator that returns true', () => {
    expect(checkTag('标签名称', { maxLength: 4 })).toBeNull()
    expect(checkTag('👍👍', { maxLength: 2 })).toBeNull()
    expect(checkTag('ok', { validate: () => true })).toBeNull()
  })
})

describe('number rules', () => {
  it('reads typed text, a comma as the decimal point when there is no dot', () => {
    expect(parseNumberText('')).toBeNull()
    expect(parseNumberText(' 12 ')).toBe(12)
    expect(parseNumberText('2,5')).toBe(2.5)
    expect(parseNumberText('2,500')).toBe(2500)
    expect(parseNumberText('1,234.5')).toBe(1234.5)
    expect(parseNumberText('\u22123')).toBe(-3)
    expect(parseNumberText('.5')).toBe(0.5)
    expect(parseNumberText('abc')).toBeNaN()
    expect(parseNumberText('1-2')).toBeNaN()
  })

  it('keeps a value in range and on the step decimals', () => {
    expect(decimalsOf(0.25)).toBe(2)
    expect(decimalsOf(1e-7)).toBe(7)
    expect(decimalsOf(3)).toBe(0)
    expect(normalizeNumber(0.1 + 0.2, { step: 0.1 })).toBe(0.3)
    expect(normalizeNumber(12, { min: 1, max: 10 })).toBe(10)
    expect(normalizeNumber(-4, { min: 1, max: 10 })).toBe(1)
    expect(normalizeNumber(2.6, {})).toBe(3)
  })

  it('steps from the value, or from the min (else 0) when there is none, never past the ends', () => {
    expect(stepNumber(5, 1, { max: 6 })).toBe(6)
    expect(stepNumber(6, 1, { max: 6 })).toBe(6)
    expect(stepNumber(5, -10, { min: 1 })).toBe(1)
    expect(stepNumber(null, 1, { min: 3 })).toBe(3)
    expect(stepNumber(null, 1, {})).toBe(0)
    expect(stepNumber(null, 1, { max: -2 })).toBe(-2)
    expect(stepNumber(0.5, 1, { step: 0.25 })).toBe(0.75)
  })
})

describe('carousel rules', () => {
  it('stops at the ends', () => {
    expect(clampSlide(-1, 3)).toBe(0)
    expect(clampSlide(5, 3)).toBe(2)
    expect(clampSlide(1, 0)).toBe(0)
    expect(clampSlide(Number.NaN, 3)).toBe(0)
  })

  it('moves on a far or fast swipe, else settles back; never past an end', () => {
    expect(swipeTarget(0, 3, { dx: -100, width: 400, ms: 500 })).toBe(1)
    expect(swipeTarget(1, 3, { dx: 100, width: 400, ms: 500 })).toBe(0)
    expect(swipeTarget(1, 3, { dx: -30, width: 400, ms: 500 })).toBe(1)
    expect(swipeTarget(1, 3, { dx: -30, width: 400, ms: 40 })).toBe(2)
    expect(swipeTarget(1, 3, { dx: -10, width: 400, ms: 5 })).toBe(1)
    expect(swipeTarget(2, 3, { dx: -300, width: 400, ms: 100 })).toBe(2)
    expect(swipeTarget(0, 3, { dx: 100, width: 400, ms: 100 }, true)).toBe(1)
  })

  it('gives only a little past an end', () => {
    expect(followFinger(-50, 1, 3)).toBe(-50)
    expect(followFinger(50, 0, 3)).toBe(50 * CAROUSEL_EDGE_RESISTANCE)
    expect(followFinger(-50, 2, 3)).toBe(-50 * CAROUSEL_EDGE_RESISTANCE)
    expect(followFinger(50, 2, 3, true)).toBe(50 * CAROUSEL_EDGE_RESISTANCE)
  })

  it('maps Left / Right / Home / End, mirrored right to left', () => {
    expect(carouselKeyTarget('ArrowRight', 0, 3)).toBe(1)
    expect(carouselKeyTarget('ArrowLeft', 0, 3)).toBe(0)
    expect(carouselKeyTarget('End', 0, 3)).toBe(2)
    expect(carouselKeyTarget('Home', 2, 3)).toBe(0)
    expect(carouselKeyTarget('ArrowLeft', 0, 3, true)).toBe(1)
    expect(carouselKeyTarget('Enter', 0, 3)).toBeNull()
  })

  it('leaves keys pressed in a field to the field', () => {
    const input = document.createElement('input')
    const button = document.createElement('button')
    expect(ownsKeys(input)).toBe(true)
    expect(ownsKeys(button)).toBe(false)
    expect(ownsKeys(null)).toBe(false)
  })
})

describe('tagLabelOf', () => {
  it('reads a map or a function, and falls back to the value for a missing or blank label', () => {
    expect(tagLabelOf('u-1', { 'u-1': 'Alice' })).toBe('Alice')
    expect(tagLabelOf('u-2', { 'u-1': 'Alice' })).toBe('u-2')
    expect(tagLabelOf('toString', {})).toBe('toString')
    expect(tagLabelOf('u-1', { 'u-1': '  ' })).toBe('u-1')
    expect(tagLabelOf('de', (v) => (v === 'de' ? 'German' : undefined))).toBe('German')
    expect(tagLabelOf('fr', (v) => (v === 'de' ? 'German' : null))).toBe('fr')
    expect(tagLabelOf('x', undefined)).toBe('x')
  })
})
