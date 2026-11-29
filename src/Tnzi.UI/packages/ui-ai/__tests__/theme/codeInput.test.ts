// @vitest-environment node
/**
 * `.t-input--code` (`controls.css`): a one-time code is 16px (the `lg` type
 * step) monospace with tabular digits, whatever tier the field is
 * (`data-size="md"` makes it 34px tall).
 */
import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const css = readFileSync(resolve(dirname(fileURLToPath(import.meta.url)), '../../src/components/controls/controls.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')

describe('.t-input--code', () => {
  it('is 16px monospace with tabular digits', () => {
    const body = /input\.t-input--code\s*\{([^}]*)\}/.exec(css)?.[1] ?? ''
    expect(body).toMatch(/font-family:\s*var\(--tnzi-ai-font-mono\)/)
    expect(body).toMatch(/font-size:\s*var\(--tnzi-ai-font-size-lg\)/)
    expect(body).toMatch(/font-variant-numeric:\s*tabular-nums/)
  })

  it('outranks the tier rules that set the field text size (an element-qualified class)', () => {
    expect(css).toMatch(/input\.t-input--code\s*\{/)
    expect(css.indexOf('input.t-input--code')).toBeGreaterThan(css.indexOf("[data-size='lg']"))
  })
})

describe('.t-select--bare', () => {
  it('has no box of its own and sits as wide as its value', () => {
    const body = /\.t-select\.t-select--bare\s*\{([^}]*)\}/.exec(css)?.[1] ?? ''
    expect(body).toMatch(/border:\s*none/)
    expect(body).toMatch(/background-color:\s*transparent/)
    expect(body).toMatch(/width:\s*auto/)
  })

  it('leaves focus to the inline field row it sits in', () => {
    expect(css).toMatch(/\.t-inline-field \.t-select\.t-select--bare:focus-visible\s*\{\s*outline:\s*none;/)
  })
})
