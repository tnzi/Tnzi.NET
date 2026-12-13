/**
 * What a `TAvatar` shows when it has no picture: a name's initials on a colour
 * picked from the name (or a seed), the same colour every time.
 *
 * Imports nothing.
 */

/** Muted colours white initials read on, none of them an accent. */
export const AVATAR_COLORS: readonly string[] = [
  '#5b8c9e',
  '#6b8e7f',
  '#a8829e',
  '#c2906b',
  '#7e8bb0',
  '#8f9a5b',
  '#b07e8a',
  '#5fa3a3',
  '#9a8bb5',
  '#c79a5b',
]

/** The colour for a seed (an id or a name), stable across renders and sessions. */
export function avatarColor(seed?: string | null): string {
  const text = (seed ?? '').trim()
  if (!text) return AVATAR_COLORS[0]!
  let hash = 0
  for (let i = 0; i < text.length; i += 1) hash = (hash * 31 + text.charCodeAt(i)) >>> 0
  return AVATAR_COLORS[hash % AVATAR_COLORS.length]!
}

const firstChar = (text: string) => [...text][0] ?? ''

/**
 * A name's initials, upper-cased, `?` for none: one letter, or with `max` 2 the
 * first letters of its first two words (the first two of a single word).
 */
export function avatarInitials(name?: string | null, max: 1 | 2 = 1): string {
  const text = (name ?? '').trim()
  if (!text) return '?'
  if (max === 1) return firstChar(text).toUpperCase()
  const words = text.split(/\s+/)
  if (words.length >= 2) return (firstChar(words[0]!) + firstChar(words[1]!)).toUpperCase()
  return [...text].slice(0, 2).join('').toUpperCase()
}

export type AvatarSize = 'tiny' | 'sm' | 'md' | 'lg' | 'xl' | '2xl'

/** Diameters (px): the four tiers are the controls' heights, so an avatar lines up with a button beside it. */
export const AVATAR_DIAMETERS: Readonly<Record<AvatarSize, number>> = { tiny: 22, sm: 28, md: 34, lg: 40, xl: 56, '2xl': 80 }

export function avatarDiameter(size: AvatarSize | number): number {
  return typeof size === 'number' ? Math.max(8, Math.round(size)) : AVATAR_DIAMETERS[size]
}
