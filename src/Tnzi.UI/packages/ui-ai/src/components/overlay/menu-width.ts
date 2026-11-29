/**
 * A menu's width: a named width (`sm` 160, `md` 200, `lg` 240 by default,
 * the `--tnzi-ai-menu-width-*` tokens) or px for a menu that must match
 * something it is measured against (a field's own width).
 */
export type MenuWidth = 'sm' | 'md' | 'lg' | number

export function menuWidthCss(width: MenuWidth): string {
  return typeof width === 'number' ? `${width}px` : `var(--tnzi-ai-menu-width-${width})`
}
