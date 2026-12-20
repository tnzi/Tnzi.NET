// @vitest-environment node
/**
 * Convention gate: what a row shows on hover (its "..." menu button, a close
 * or remove button, an actions column) is also shown on keyboard focus, never
 * on any focus.
 *
 * `:focus-within` matches the focus a mouse click leaves behind: click a row
 * and move the pointer away, and its actions stay shown until the user clicks
 * somewhere else. `:has(:focus-visible)` matches only the focus the browser
 * would draw a ring for, which is keyboard focus (and a text field's).
 *
 * So no rule in the sources reveals a descendant through `:focus-within`
 * (`.row:focus-within .act`). A field's own focus style (`.box:focus-within {
 * border-color }`) is not a reveal and stays allowed.
 */
import { describe, expect, it } from 'vitest'
import { readdirSync, readFileSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const pkgRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..')

function filesUnder(dir: string, pattern: RegExp): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name)
    if (statSync(path).isDirectory()) return filesUnder(path, pattern)
    return pattern.test(name) ? [path] : []
  })
}

/** The style text of a source file: a `.vue` file's `<style>` blocks, a `.css` file whole; comments out. */
function styleText(file: string): string {
  const source = readFileSync(file, 'utf8')
  const css = file.endsWith('.vue') ? [...source.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map((m) => m[1]).join('\n') : source
  return css.replace(/\/\*[\s\S]*?\*\//g, '')
}

/** Selectors that reveal a descendant through `:focus-within`: `:focus-within` then a combinator and another selector. */
export function focusWithinReveals(css: string): string[] {
  return [...css.matchAll(/[^{},]*:focus-within\s*[\s>+~]\s*[.#\w[:][^{},]*/g)].map((m) => m[0].trim())
}

describe('reveal on keyboard focus', () => {
  it('finds a descendant revealed through :focus-within, and not a field\'s own focus style', () => {
    expect(focusWithinReveals('.row:focus-within .act { opacity: 1 }')).toEqual(['.row:focus-within .act'])
    expect(focusWithinReveals('.a:hover .x,\n.a:focus-within > .x { opacity: 1 }')).toEqual(['.a:focus-within > .x'])
    expect(focusWithinReveals('.box:focus-within { border-color: red }')).toEqual([])
    expect(focusWithinReveals('.row:has(:focus-visible) .act { opacity: 1 }')).toEqual([])
  })

  it('no stylesheet in src reveals a descendant on any focus', () => {
    const found = filesUnder(resolve(pkgRoot, 'src'), /\.(vue|css)$/).flatMap((file) =>
      focusWithinReveals(styleText(file)).map((selector) => `${relative(pkgRoot, file)}: ${selector}`),
    )
    expect(found, 'use :has(:focus-visible) instead of :focus-within').toEqual([])
  })
})
