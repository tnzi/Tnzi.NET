import { afterEach, describe, expect, it, vi } from 'vitest'
import { readSectionCollapsed, writeSectionCollapsed } from '../../src/headless/section-fold'

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('section fold state', () => {
  it('reads back what was written, per key', () => {
    writeSectionCollapsed('a', true)
    writeSectionCollapsed('b', false)
    expect(readSectionCollapsed('a')).toBe(true)
    expect(readSectionCollapsed('b')).toBe(false)
    expect(localStorage.getItem('a')).toBe('1')
    expect(localStorage.getItem('b')).toBe('0')
  })

  it('reads nothing for no key, nothing stored or a value it does not know', () => {
    expect(readSectionCollapsed(null)).toBeNull()
    expect(readSectionCollapsed('missing')).toBeNull()
    localStorage.setItem('odd', 'yes')
    expect(readSectionCollapsed('odd')).toBeNull()
    writeSectionCollapsed(undefined, true)
    expect(localStorage.length).toBe(1)
  })

  it('keeps going when storage refuses', () => {
    const refuse = () => { throw new Error('denied') }
    vi.stubGlobal('localStorage', { getItem: refuse, setItem: refuse })
    expect(() => writeSectionCollapsed('a', true)).not.toThrow()
    expect(readSectionCollapsed('a')).toBeNull()
  })
})
