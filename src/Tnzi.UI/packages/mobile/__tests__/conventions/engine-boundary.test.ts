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
 */
import { describe, expect, it } from 'vitest'
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const srcDir = resolve(dirname(fileURLToPath(import.meta.url)), '../../src')

function files(dir: string, out: string[] = []): string[] {
  if (!existsSync(dir)) return out
  for (const name of readdirSync(dir)) {
    const full = join(dir, name)
    if (statSync(full).isDirectory()) files(full, out)
    else if (/\.(ts|vue)$/.test(name)) out.push(full)
  }
  return out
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
})
