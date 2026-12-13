/**
 * The categorical palette (`--tnzi-ai-palette-*`): colours that tell things
 * apart (a label, a calendar, a topic, a chart's series) and mean nothing else.
 * `TSwatchPicker` offers them when it is given no options of its own.
 *
 * Imports nothing.
 */

export const PALETTE_COLORS = ['red', 'orange', 'yellow', 'green', 'teal', 'blue', 'indigo', 'purple', 'pink', 'brown', 'grey'] as const
export type PaletteColor = (typeof PALETTE_COLORS)[number]

/** The CSS value of a palette colour: `var(--tnzi-ai-palette-teal)`. */
export function paletteColor(name: PaletteColor): string {
  return `var(--tnzi-ai-palette-${name})`
}

/** The palette colours a check mark reads dark on (the rest take white). */
const LIGHT_SWATCHES: ReadonlySet<PaletteColor> = new Set(['yellow'])

export interface PaletteSwatch {
  readonly value: PaletteColor
  readonly label: string
  readonly color: string
  readonly checkColor?: string
}

/** The palette as swatches, named by `names` (the controls' words: `colorRed` ...). */
export function paletteSwatches(names: (color: PaletteColor) => string): readonly PaletteSwatch[] {
  return PALETTE_COLORS.map((value) => ({
    value,
    label: names(value),
    color: paletteColor(value),
    checkColor: LIGHT_SWATCHES.has(value) ? '#1f1f1f' : undefined,
  }))
}

/**
 * A colour typed as hex, made `#rrggbb` in lower case: `#ABC`, `abc`,
 * `#aabbcc` and `AABBCC` all become `#aabbcc`. Anything else is null.
 */
export function normalizeHex(input: string): string | null {
  const text = input.trim().replace(/^#/, '')
  if (/^[0-9a-f]{3}$/i.test(text)) return `#${[...text].map((c) => c + c).join('')}`.toLowerCase()
  if (/^[0-9a-f]{6}$/i.test(text)) return `#${text}`.toLowerCase()
  return null
}

/** Whether white or dark text reads better on a `#rrggbb` colour (WCAG relative luminance). */
export function readsDarkOn(hex: string): boolean {
  const n = normalizeHex(hex)
  if (!n) return false
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = Number.parseInt(n.slice(i, i + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  })
  const luminance = 0.2126 * r! + 0.7152 * g! + 0.0722 * b!
  return luminance > 0.4
}
