/**
 * Whether a sidebar section (`TSidebarSection`) is folded away, remembered in
 * localStorage under a key of the list's own: `'1'` folded, `'0'` open, nothing
 * stored means the section's default. Storage that is missing or refuses
 * (private mode, quota) leaves the state in memory for the page.
 *
 * Imports nothing.
 */

/** The stored fold state under `key`: `true` folded, `false` open, `null` when nothing (valid) is stored or there is no key. */
export function readSectionCollapsed(key: string | null | undefined): boolean | null {
  if (!key || typeof localStorage === 'undefined') return null
  try {
    const raw = localStorage.getItem(key)
    return raw === '1' ? true : raw === '0' ? false : null
  } catch {
    return null
  }
}

/** Remembers the fold state under `key`; nothing without a key. */
export function writeSectionCollapsed(key: string | null | undefined, collapsed: boolean): void {
  if (!key || typeof localStorage === 'undefined') return
  try {
    localStorage.setItem(key, collapsed ? '1' : '0')
  } catch {
    /* Storage refused: the fold still applies for this page. */
  }
}
