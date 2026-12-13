/**
 * The command palettes open on the page (several may be mounted: one on
 * Mod+K for commands, one on Mod+P for files). One is open at a time: opening
 * a palette closes the others, so their keys never act on two lists at once.
 *
 * Imports nothing.
 */

const openPalettes = new Set<() => void>()

/** Called as a palette opens with its own close; closes every other one. Returns its release. */
export function claimPalette(close: () => void): () => void {
  for (const other of [...openPalettes]) {
    if (other !== close) other()
  }
  openPalettes.add(close)
  return () => {
    openPalettes.delete(close)
  }
}
