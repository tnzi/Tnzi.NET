/**
 * Whether a key press is a given shortcut, the way an app's global shortcut
 * should read it: `['mod', 'k']` is ⌘K on a Mac and Ctrl+K elsewhere (not
 * either on both), and the modifiers must be exactly the ones listed, so
 * Ctrl+Shift+K is not Ctrl+K. Tokens: `mod`, `ctrl`, `meta` / `cmd`, `shift`,
 * `alt` / `option`, and one key (`k`, `/`, `Enter`, `ArrowUp`, `space`...),
 * compared without case.
 *
 * Imports nothing.
 */

export type Hotkey = readonly string[]

/** Whether this browser runs on a Mac (or an iPhone or iPad), where `mod` is ⌘. */
export function isMacPlatform(): boolean {
  if (typeof navigator === 'undefined') return false
  const nav = navigator as Navigator & { userAgentData?: { platform?: string } }
  const platform = nav.userAgentData?.platform || navigator.platform || navigator.userAgent
  return /Mac|iPhone|iPad|iPod/i.test(platform)
}

interface Modifiers {
  ctrl: boolean
  meta: boolean
  shift: boolean
  alt: boolean
}

const MODIFIER_TOKENS = new Set(['mod', 'ctrl', 'control', 'meta', 'cmd', 'command', 'shift', 'alt', 'option'])

/** The modifiers a shortcut asks for, and its key; null when it names no key. */
export function parseHotkey(keys: Hotkey, mac: boolean): { modifiers: Modifiers; key: string } | null {
  const modifiers: Modifiers = { ctrl: false, meta: false, shift: false, alt: false }
  let key: string | null = null
  for (const raw of keys) {
    const token = raw.trim().toLowerCase()
    if (token === 'mod') {
      if (mac) modifiers.meta = true
      else modifiers.ctrl = true
    } else if (token === 'ctrl' || token === 'control') modifiers.ctrl = true
    else if (token === 'meta' || token === 'cmd' || token === 'command') modifiers.meta = true
    else if (token === 'shift') modifiers.shift = true
    else if (token === 'alt' || token === 'option') modifiers.alt = true
    else if (!MODIFIER_TOKENS.has(token) && token) key = token
  }
  return key ? { modifiers, key } : null
}

export function matchesHotkey(event: KeyboardEvent, keys: Hotkey | null | undefined, mac = isMacPlatform()): boolean {
  if (!keys || keys.length === 0) return false
  /* Chrome sends keydown events without a `key` for autofill and password-manager picks. */
  if (typeof event.key !== 'string') return false
  const parsed = parseHotkey(keys, mac)
  if (!parsed) return false
  const { modifiers, key } = parsed
  if (event.ctrlKey !== modifiers.ctrl || event.metaKey !== modifiers.meta || event.altKey !== modifiers.alt) return false
  if (event.shiftKey !== modifiers.shift) return false
  /* `event.key` changes with Shift and Alt (and the keyboard layout); `code`
     names the key itself, so Ctrl+K is found on a layout that types "л". */
  const pressed = event.key.toLowerCase()
  if (pressed === key) return true
  if (key === 'space') return event.code === 'Space' || pressed === ' '
  return key.length === 1 && /^[a-z0-9]$/.test(key) && (event.code ?? '').toLowerCase() === (/[0-9]/.test(key) ? `digit${key}` : `key${key}`)
}
