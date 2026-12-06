/**
 * The `width` of a field control (`TSelect`, `TSearchSelect`, `TMultiSelect`,
 * `TField`): one of the theme's named widths (`--tnzi-ai-width-2xs` to `-xl`,
 * 80 to 480px by default), a number of px, or any CSS length. The field
 * writes it on its own box with `data-width`, so a setting row's control
 * column leaves it at that width.
 */
export const FIELD_WIDTHS = ['2xs', 'xs', 'sm', 'md', 'lg', 'xl'] as const

export type FieldWidthName = (typeof FIELD_WIDTHS)[number]

/** A named width, a number of px, or a CSS length (`'12rem'`, `'50%'`). */
export type FieldWidth = FieldWidthName | number | (string & {})

export function fieldWidthStyle(width: FieldWidth | undefined): { width: string } | undefined {
  if (width === undefined || width === null || width === '') return undefined
  if (typeof width === 'number') return { width: `${width}px` }
  return { width: (FIELD_WIDTHS as readonly string[]).includes(width) ? `var(--tnzi-ai-width-${width})` : width }
}
