// @vitest-environment node
/**
 * Convention gate: text and icons in a role colour read `--tnzi-<role>-text`.
 *
 * `--tnzi-<role>` is the fill colour; as text it can fall under 4.5:1 on the
 * current mode's surfaces (dim numbers in dark mode). Text and icons on a
 * surface take the readable companion, written
 * `var(--tnzi-<role>-text, var(--tnzi-<role>))`; text on a fill of the role
 * takes `--tnzi-on-<role>`. Fills, borders and chart series keep the role
 * colour itself.
 */
import { describe, expect, it } from 'vitest'
import { readdirSync, readFileSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const srcDir = resolve(dirname(fileURLToPath(import.meta.url)), '../../src')
const ROLE = '(?:primary|info|success|warning|error)'
const FALLBACK = '(?:\\s*,\\s*#[0-9a-fA-F]{3,8})?'
/** `color: var(--tnzi-success)` in CSS, `color="var(--tnzi-primary)"` / `text-color="..."` on a component. */
const AS_TEXT = [
  new RegExp(`(?<![-\\w])color:\\s*var\\(--tnzi-${ROLE}${FALLBACK}\\)`, 'g'),
  new RegExp(`(?<![-\\w])(?:text-)?color="var\\(--tnzi-${ROLE}${FALLBACK}\\)`, 'g'),
]

function sourceFiles(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name)
    if (entry.isDirectory()) return sourceFiles(path)
    return /\.(vue|ts|css|scss)$/.test(entry.name) ? [path] : []
  })
}

describe('role colours as text', () => {
  const files = sourceFiles(srcDir)

  it('reads the sources (guards the scan itself)', () => {
    expect(files.length).toBeGreaterThan(100)
    const kpi = readFileSync(files.find((f) => f.endsWith('TKpiCard.vue'))!, 'utf8')
    expect(kpi).toContain('var(--tnzi-success-text, var(--tnzi-success')
  })

  it('text and icons take --tnzi-<role>-text, not the fill colour', () => {
    const offenders = files.flatMap((file) => {
      const text = readFileSync(file, 'utf8')
      return AS_TEXT.flatMap((pattern) =>
        [...text.matchAll(pattern)].map((m) => `${relative(srcDir, file)}:${text.slice(0, m.index).split('\n').length}: ${m[0]}`),
      )
    })
    expect(offenders).toEqual([])
  })
})
