import { describe, expect, it } from 'vitest'
import { matchesHotkey, parseHotkey } from '../../src/headless/hotkey'

const press = (init: KeyboardEventInit) => new KeyboardEvent('keydown', init)

describe('matchesHotkey', () => {
  it('reads mod as Command on a Mac and Control elsewhere, not either on both', () => {
    expect(matchesHotkey(press({ key: 'k', metaKey: true }), ['mod', 'k'], true)).toBe(true)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true }), ['mod', 'k'], true)).toBe(false)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true }), ['mod', 'k'], false)).toBe(true)
    expect(matchesHotkey(press({ key: 'k', metaKey: true }), ['mod', 'k'], false)).toBe(false)
  })

  it('wants exactly the modifiers listed: Shift or Alt on top is another shortcut', () => {
    expect(matchesHotkey(press({ key: 'K', ctrlKey: true, shiftKey: true }), ['mod', 'k'], false)).toBe(false)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true, altKey: true }), ['mod', 'k'], false)).toBe(false)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true, metaKey: true }), ['mod', 'k'], false)).toBe(false)
    expect(matchesHotkey(press({ key: 'K', ctrlKey: true, shiftKey: true }), ['mod', 'shift', 'k'], false)).toBe(true)
  })

  it('finds a letter by its key code on another keyboard layout', () => {
    expect(matchesHotkey(press({ key: 'л', code: 'KeyK', ctrlKey: true }), ['ctrl', 'k'], false)).toBe(true)
    expect(matchesHotkey(press({ key: '¡', code: 'Digit1', altKey: true }), ['alt', '1'], false)).toBe(true)
  })

  it('matches named keys without modifiers, and nothing for an empty shortcut', () => {
    expect(matchesHotkey(press({ key: '/' }), ['/'], false)).toBe(true)
    expect(matchesHotkey(press({ key: 'Enter', metaKey: true }), ['cmd', 'enter'], false)).toBe(true)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true }), [], false)).toBe(false)
    expect(matchesHotkey(press({ key: 'k', ctrlKey: true }), null, false)).toBe(false)
  })

  it('matches nothing for a keydown with no key (Chrome autofill)', () => {
    expect(matchesHotkey(new Event('keydown') as KeyboardEvent, ['mod', 'k'], false)).toBe(false)
    const keyless = press({ code: 'KeyK', ctrlKey: true })
    Object.defineProperty(keyless, 'key', { value: undefined })
    expect(matchesHotkey(keyless, ['ctrl', 'k'], false)).toBe(false)
  })

  it('parses aliases and ignores a shortcut with no key', () => {
    expect(parseHotkey(['Command', 'Option', 'p'], false)).toEqual({ modifiers: { ctrl: false, meta: true, shift: false, alt: true }, key: 'p' })
    expect(parseHotkey(['mod', 'shift'], true)).toBeNull()
  })
})
