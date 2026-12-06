// @vitest-environment node
/**
 * The `--tnzi-mobile-*` -> engine variable mapping: the CSS that ships is the
 * list in tokens.ts, each token falls back to the engine's own value, and no
 * rule forces itself with `!important` (an app's more specific rule must win).
 */
import { describe, expect, it } from 'vitest'
import { readFileSync, readdirSync } from 'node:fs'
import { join, resolve, dirname } from 'node:path'
import { fileURLToPath } from 'node:url'
import {
  MOBILE_THEME_TOKENS,
  mobileThemeStyle,
  mobileTokenDefaultVariable,
  mobileTokenVariable,
} from '../src/theme/tokens'
import { ENGINE_TOKEN_VARIABLES } from '../src/engine/theme-tokens'

const srcDir = resolve(dirname(fileURLToPath(import.meta.url)), '../src')
const css = readFileSync(join(srcDir, 'engine/theme-tokens.css'), 'utf8')
const engineOf = (name: string): string => ENGINE_TOKEN_VARIABLES[name]!

function block(selector: string): string {
  const start = css.indexOf(`${selector} {`)
  expect(start, `rule ${selector}`).toBeGreaterThanOrEqual(0)
  return css.slice(start, css.indexOf('}', start))
}

describe('theme token mapping', () => {
  it('has unique names, each with one engine variable of its own', () => {
    expect(new Set(MOBILE_THEME_TOKENS.map(t => t.name)).size).toBe(MOBILE_THEME_TOKENS.length)
    expect(Object.keys(ENGINE_TOKEN_VARIABLES).sort()).toEqual(MOBILE_THEME_TOKENS.map(t => t.name).sort())
    expect(new Set(Object.values(ENGINE_TOKEN_VARIABLES)).size).toBe(MOBILE_THEME_TOKENS.length)
  })

  it('captures every engine value on :root under the default variable', () => {
    const root = block(':root')
    for (const t of MOBILE_THEME_TOKENS) {
      expect(root).toContain(`${mobileTokenDefaultVariable(t.name)}: var(${engineOf(t.name)});`)
    }
  })

  it('maps every token onto the engine variable on the shell root, falling back to the default', () => {
    const shell = block('.tnzi-mobile-theme')
    expect(css).toContain('.tnzi-mobile-app,\n.tnzi-mobile-theme {')
    for (const t of MOBILE_THEME_TOKENS) {
      expect(shell).toContain(`${engineOf(t.name)}: var(${mobileTokenVariable(t.name)}, var(${mobileTokenDefaultVariable(t.name)}));`)
    }
  })

  it('maps nothing that is not in the list', () => {
    const declared = [...block('.tnzi-mobile-theme').matchAll(/(--f7-[a-z0-9-]+):/g)].map(m => m[1])
    expect(declared.sort()).toEqual(Object.values(ENGINE_TOKEN_VARIABLES).sort())
  })

  it('no stylesheet of the package uses !important', () => {
    const files: string[] = []
    const walk = (dir: string) => readdirSync(dir, { withFileTypes: true }).forEach(e => {
      const p = join(dir, e.name)
      if (e.isDirectory()) walk(p)
      else if (/\.(css|vue)$/.test(e.name)) files.push(p)
    })
    walk(srcDir)
    expect(files.length).toBeGreaterThan(5)
    const offenders = files.filter(f => readFileSync(f, 'utf8').includes('!important'))
    expect(offenders).toEqual([])
  })
})

describe('mobileThemeStyle', () => {
  it('turns token names into variables and drops unknown or empty ones', () => {
    expect(mobileThemeStyle({ primary: '#f00', 'page-bg': '#000', nope: 'x', text: undefined })).toEqual({
      '--tnzi-mobile-primary': '#f00',
      '--tnzi-mobile-page-bg': '#000',
    })
  })
})
