// @vitest-environment node
/**
 * Convention gate: the package's stylesheets go through the hover PostCSS
 * plugins apps add themselves.
 *
 * Apps commonly put `postcss-hover-media-feature` in their Vite config to wrap
 * `:hover` in `@media (hover: hover)`. Given a `:hover` inside `:has()`,
 * `:is()` or `:where()`, that plugin takes the inner selector for the hover
 * one, puts the rule back unchanged and visits it again, for ever (it stops
 * only under a query it recognises, written `(hover: hover)` with the space a
 * minified stylesheet does not have). The app's dev server then hangs on the
 * stylesheet and no page opens.
 *
 * So no `:hover` sits inside those pseudo-classes in the sources (a hover state
 * of the element itself, or of a descendant through a descendant combinator,
 * says the same), and the built stylesheets are run through the plugin with a
 * time limit. The second check needs `pnpm build` first, as the other
 * built-output gates.
 */
import { describe, expect, it } from 'vitest'
import { spawnSync } from 'node:child_process'
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const pkgRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..')
const RUNNER = resolve(pkgRoot, '__tests__/support/hover-media-consumer.mjs')
const TIME_LIMIT_MS = 10_000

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
  return css.replace(/\/\*[\s\S]*?\*\//g, (comment) => comment.replace(/[^\n]/g, ' '))
}

/** Each `:has(` / `:is(` / `:where(` whose parentheses hold a `:hover`, with its line in the style text. */
export function hoverInsideFunctionalPseudo(css: string): Array<{ line: number; text: string }> {
  const found: Array<{ line: number; text: string }> = []
  for (const match of css.matchAll(/:(?:has|is|where)\(/g)) {
    let depth = 1
    let end = match.index + match[0].length
    while (end < css.length && depth > 0) {
      if (css[end] === '(') depth += 1
      else if (css[end] === ')') depth -= 1
      end += 1
    }
    const inner = css.slice(match.index, end)
    if (inner.includes(':hover')) found.push({ line: css.slice(0, match.index).split('\n').length, text: inner })
  }
  return found
}

describe('hover inside :has() / :is() / :where()', () => {
  it('finds one, nested or not, and leaves :not() and a plain hover alone', () => {
    expect(hoverInsideFunctionalPseudo('.a:has(.b:hover) {}')).toHaveLength(1)
    expect(hoverInsideFunctionalPseudo('.a:is(.b, :where(.c:hover)) {}')).toHaveLength(2)
    expect(hoverInsideFunctionalPseudo('.a:hover:not(.b), .c:focus-visible:not(:hover), .d:has(.e) .f:hover {}')).toEqual([])
  })

  it('is written nowhere in the sources', () => {
    const offenders = filesUnder(resolve(pkgRoot, 'src'), /\.(vue|css)$/).flatMap((file) =>
      hoverInsideFunctionalPseudo(styleText(file)).map(({ line, text }) => `${relative(pkgRoot, file)} (style line ${line}): ${text}`),
    )
    expect(offenders).toEqual([])
  })
})

describe('built stylesheets through postcss-hover-media-feature (needs `pnpm build` first)', () => {
  const sheets = ['dist/style.css', 'dist/controls.css'].map((f) => resolve(pkgRoot, f))

  it.each(sheets.map((s) => [relative(pkgRoot, s), s]))('%s finishes within the time limit', (_name, sheet) => {
    expect(existsSync(sheet), `${sheet} is missing: run pnpm build`).toBe(true)
    const run = spawnSync(process.execPath, [RUNNER, sheet], { cwd: pkgRoot, timeout: TIME_LIMIT_MS, encoding: 'utf8' })
    expect(run.error?.message ?? '', 'the plugin did not finish: look for a :hover inside :has() / :is() / :where()').not.toMatch(/ETIMEDOUT/)
    expect(run.status, run.stderr).toBe(0)
    expect(run.stdout).toContain(sheet)
  }, TIME_LIMIT_MS + 5_000)
})
