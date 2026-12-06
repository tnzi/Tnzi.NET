// @vitest-environment node
/**
 * Convention gate: the engine stays behind `src/engine/`.
 *
 * Apps use only this package's components, composables and adapters, so the
 * library that draws the shell can be replaced without the apps changing.
 * That holds only while nothing outside `src/engine/` imports it: wrappers
 * reach the engine's components through `src/engine/components.ts`, its
 * objects through the helpers there. The public surface (`index.ts` barrels)
 * re-exports nothing from the engine either.
 *
 * The same holds for styling. The engine's variables (`--f7-*`) are named
 * only under `src/engine/`, and a component's stylesheet selects only this
 * package's own `tnzi-mobile-*` classes: a rule that reaches into the
 * engine's markup (`.navbar-inner`, `.page-content`, `.searchbar`) lives in
 * `src/engine/components.css`.
 */
import { describe, expect, it } from 'vitest'
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const srcDir = resolve(dirname(fileURLToPath(import.meta.url)), '../../src')

function files(dir: string, out: string[] = [], pattern = /\.(ts|vue)$/): string[] {
  if (!existsSync(dir)) return out
  for (const name of readdirSync(dir)) {
    const full = join(dir, name)
    if (statSync(full).isDirectory()) files(full, out, pattern)
    else if (pattern.test(name)) out.push(full)
  }
  return out
}

const outsideEngine = (f: string) => !relative(srcDir, f).replace(/\\/g, '/').startsWith('engine/')

/** The CSS of a file: the `<style>` blocks of an SFC, the whole of a stylesheet. */
function stylesOf(file: string): string {
  const text = readFileSync(file, 'utf8')
  if (file.endsWith('.css')) return text
  return [...text.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map(m => m[1]).join('\n')
}

/** Every class a stylesheet's selectors name (declarations and comments left out). */
function selectedClasses(css: string): string[] {
  const selectors = css.replace(/\/\*[\s\S]*?\*\//g, ' ').replace(/\{[^{}]*\}/g, ' ')
  return [...selectors.matchAll(/\.(-?[_a-zA-Z][\w-]*)/g)].map(m => m[1]!)
}

const ENGINE_IMPORT = /(?:from\s+|import\s*\(\s*|import\s+)['"](framework7(?:-vue)?)(?:\/[^'"]*)?['"]/

describe('engine boundary', () => {
  const sources = files(srcDir)

  it('reads the sources (guards the scan itself)', () => {
    expect(sources.length).toBeGreaterThan(30)
    expect(sources.some(f => ENGINE_IMPORT.test(readFileSync(f, 'utf8')))).toBe(true)
  })

  it('only src/engine/ imports framework7 or framework7-vue', () => {
    const offenders = sources
      .filter(f => !relative(srcDir, f).replace(/\\/g, '/').startsWith('engine/'))
      .filter(f => ENGINE_IMPORT.test(readFileSync(f, 'utf8')))
      .map(f => relative(srcDir, f))
    expect(offenders).toEqual([])
  })

  it('no public barrel re-exports from src/engine/', () => {
    const barrels = sources.filter(f => /index\.ts$/.test(f) && !relative(srcDir, f).startsWith('engine'))
    const offenders = barrels.filter(f => /from\s+['"][^'"]*engine\//.test(readFileSync(f, 'utf8'))).map(f => relative(srcDir, f))
    expect(offenders).toEqual([])
  })

  it('only src/engine/ names the engine\'s CSS variables', () => {
    const offenders = files(srcDir, [], /\.(ts|vue|css)$/)
      .filter(outsideEngine)
      .filter(f => /--f7-/.test(readFileSync(f, 'utf8')))
      .map(f => relative(srcDir, f))
    expect(offenders).toEqual([])
  })

  it('component stylesheets select only this package\'s own classes', () => {
    const styled = files(srcDir, [], /\.(vue|css)$/).filter(outsideEngine).filter(f => stylesOf(f).trim() !== '')
    // Guards the scan itself.
    expect(styled.length).toBeGreaterThan(3)
    expect(selectedClasses('.a > .b-c:not(.d) { color: red } /* .e */')).toEqual(['a', 'b-c', 'd'])
    const offenders = styled.flatMap(f =>
      selectedClasses(stylesOf(f)).filter(c => !c.startsWith('tnzi-mobile')).map(c => `${relative(srcDir, f)}: .${c}`),
    )
    expect(offenders).toEqual([])
  })
})
