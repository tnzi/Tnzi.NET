/**
 * A shortcut as key caps and as words: `Mod+Shift+K` is `⌘ ⇧ K` and
 * "Command Shift K" on a Mac, `Ctrl Shift K` and "Control Shift K" elsewhere.
 */

interface KeyName {
  mac: string
  other: string
  spokenMac: string
  spokenOther: string
}

const KEYS: Record<string, KeyName> = {
  mod: { mac: '⌘', other: 'Ctrl', spokenMac: 'Command', spokenOther: 'Control' },
  cmd: { mac: '⌘', other: 'Ctrl', spokenMac: 'Command', spokenOther: 'Control' },
  ctrl: { mac: '⌃', other: 'Ctrl', spokenMac: 'Control', spokenOther: 'Control' },
  shift: { mac: '⇧', other: 'Shift', spokenMac: 'Shift', spokenOther: 'Shift' },
  alt: { mac: '⌥', other: 'Alt', spokenMac: 'Option', spokenOther: 'Alt' },
  option: { mac: '⌥', other: 'Alt', spokenMac: 'Option', spokenOther: 'Alt' },
  enter: { mac: '↵', other: 'Enter', spokenMac: 'Return', spokenOther: 'Enter' },
  esc: { mac: 'Esc', other: 'Esc', spokenMac: 'Escape', spokenOther: 'Escape' },
  escape: { mac: 'Esc', other: 'Esc', spokenMac: 'Escape', spokenOther: 'Escape' },
  backspace: { mac: '⌫', other: 'Backspace', spokenMac: 'Delete', spokenOther: 'Backspace' },
  delete: { mac: '⌦', other: 'Del', spokenMac: 'Forward delete', spokenOther: 'Delete' },
  tab: { mac: '⇥', other: 'Tab', spokenMac: 'Tab', spokenOther: 'Tab' },
  space: { mac: 'Space', other: 'Space', spokenMac: 'Space', spokenOther: 'Space' },
  up: { mac: '↑', other: '↑', spokenMac: 'Up', spokenOther: 'Up' },
  down: { mac: '↓', other: '↓', spokenMac: 'Down', spokenOther: 'Down' },
  left: { mac: '←', other: '←', spokenMac: 'Left', spokenOther: 'Left' },
  right: { mac: '→', other: '→', spokenMac: 'Right', spokenOther: 'Right' },
}

export interface FormattedShortcut {
  caps: string[]
  spoken: string
}

export function formatShortcut(keys: string | readonly string[], mac: boolean): FormattedShortcut {
  const list = (typeof keys === 'string' ? keys.split('+') : [...keys]).map((k) => k.trim()).filter(Boolean)
  const caps: string[] = []
  const spoken: string[] = []
  for (const key of list) {
    const known = KEYS[key.toLowerCase()]
    if (known) {
      caps.push(mac ? known.mac : known.other)
      spoken.push(mac ? known.spokenMac : known.spokenOther)
    } else {
      const shown = key.length === 1 ? key.toUpperCase() : key
      caps.push(shown)
      spoken.push(shown)
    }
  }
  return { caps, spoken: spoken.join(' ') }
}
