// @vitest-environment node
/**
 * Convention gate: every `dvh` bound has a `vh` fallback that reaches the browser.
 *
 * A browser without `dvh` (Safari before 15.4, older Chromium and Firefox)
 * drops a declaration it cannot parse. Where that declaration is the element's
 * only height bound, a dialog grows past the bottom of the screen with its
 * footer, and a shell loses its height.
 *
 * - In a stylesheet, the fallback is an `@supports not (height: 1dvh)` block.
 *   A `vh` line written just before the `dvh` one does not survive the build:
 *   the CSS minifier drops it as overridden.
 * - In a script (an inline style), the value is built with `vh()` from
 *   `headless/viewport-height`, which picks the unit the browser has.
 */
import { describe, expect, it } from 'vitest'
import { readFileSync, readdirSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const srcRoot = join(resolve(dirname(fileURLToPath(import.meta.url)), '../..'), 'src')

function walk(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) =>
    entry.isDirectory() ? walk(join(dir, entry.name)) : /\.(vue|css|ts)$/.test(entry.name) ? [join(dir, entry.name)] : [],
  )
}

const stripBlockComments = (text: string): string => text.replace(/\/\*[\s\S]*?\*\//g, '')
const stripLineComments = (text: string): string => text.replace(/(^|[^:'"`])\/\/.*$/gm, '$1')

const files = walk(srcRoot).map((path) => {
  const text = readFileSync(path, 'utf8')
  const styles = path.endsWith('.css')
    ? text
    : path.endsWith('.vue')
      ? [...text.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map((m) => m[1]).join('\n')
      : ''
  const script = path.endsWith('.css') ? '' : path.endsWith('.vue') ? text.replace(/<style[^>]*>[\s\S]*?<\/style>/g, '') : text
  return { file: relative(srcRoot, path), styles: stripBlockComments(styles), script: stripLineComments(stripBlockComments(script)) }
})

describe('dvh fallback', () => {
  it('every stylesheet that bounds with dvh carries an @supports not (height: 1dvh) fallback', () => {
    const missing = files
      .filter(({ styles }) => /:\s*[^;{}]*\d+dvh/.test(styles) && !/@supports\s+not\s*\(height:\s*1dvh\)/.test(styles))
      .map(({ file }) => file)
    expect(missing).toEqual([])
  })

  it('no vh line stands before a dvh line of the same property (the minifier drops it)', () => {
    const pairs = files.flatMap(({ file, styles }) => {
      const lines = styles.split('\n').map((line) => line.trim()).filter(Boolean)
      return lines.flatMap((line, i) => {
        const vh = /^([a-z-]+):[^;]*\d+vh\b[^;]*;$/.exec(line)
        const next = lines[i + 1] ?? ''
        return vh && next.startsWith(`${vh[1]}:`) && /\d+dvh/.test(next) ? [`${file}: ${line}`] : []
      })
    })
    expect(pairs).toEqual([])
  })

  it('no inline style is written with a literal dvh', () => {
    // The probe itself asks the browser about `1dvh`.
    const literal = files
      .filter(({ file, script }) => file !== join('headless', 'viewport-height.ts') && /['"`][^'"`\n]*\d+dvh/.test(script))
      .map(({ file }) => file)
    expect(literal).toEqual([])
  })
})
