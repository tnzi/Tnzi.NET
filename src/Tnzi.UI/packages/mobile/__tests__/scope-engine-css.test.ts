// @vitest-environment node
/**
 * The engine's element resets stay inside the shell root: what the build
 * does to Framework7's stylesheets (tools/scope-engine-css.mjs).
 */
import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import postcss from 'postcss'
import scopeEngineCss, { scopeSelector, ROOT_SCOPE } from '../tools/scope-engine-css.mjs'
import { NATIVE_ISLAND_CLASS } from '../src/theme/native'

const ISLAND = `:where(:not(.${NATIVE_ISLAND_CLASS}, .${NATIVE_ISLAND_CLASS} *))`

describe('scopeSelector', () => {
  it.each([
    ['a', `${ROOT_SCOPE} a${ISLAND}`],
    ['button', `${ROOT_SCOPE} button${ISLAND}`],
    ['*', `${ROOT_SCOPE} *${ISLAND}`],
    ["input[type='text']", `${ROOT_SCOPE} input[type='text']${ISLAND}`],
    [".ios input[type='text']::placeholder", `.ios ${ROOT_SCOPE} input[type='text']${ISLAND}::placeholder`],
    ['button .ripple-wave', `${ROOT_SCOPE} button .ripple-wave${ISLAND}`],
  ])('scopes the bare element selector %s', (input, expected) => {
    expect(scopeSelector(input)).toBe(expected)
  })

  it.each(['html', 'body', '.dark body', 'body.dark', 'html.device-full-viewport body', 'body::-webkit-scrollbar'])(
    'drops %s (the document is not the shell\'s)',
    (input) => expect(scopeSelector(input)).toBeNull(),
  )

  it.each([
    ':root', '.ios', '.ios .dark', '.framework7-root', '.list input', '.button',
    'html.with-panel .framework7-root > .view',
    // The document's state in :has() (sheet / popup push, dialog scroll lock).
    'html:has(.sheet-modal-push-in) .framework7-root > .view',
    'html:has(.dialog.modal-in) .page-content',
  ])(
    'keeps %s as it is',
    (input) => expect(scopeSelector(input)).toBe(input),
  )
})

describe('the real engine stylesheets', () => {
  const require = createRequire(import.meta.url)
  const files = ['framework7/css', 'framework7/components/input/css', 'framework7/components/dialog/css', 'framework7/components/messagebar/css']

  it.each(files)('%s keeps no unscoped element rule and no html/body rule', (spec) => {
    const file = require.resolve(spec)
    const out = postcss([scopeEngineCss()]).process(readFileSync(file, 'utf8'), { from: file }).root
    const leaks: string[] = []
    out.walkRules((rule) => {
      if (rule.parent?.type === 'atrule' && /keyframes$/i.test((rule.parent as { name: string }).name)) return
      for (const sel of rule.selectors) {
        const bare = sel.replace(/^(?:\.(?:ios|md|dark|light)\s+)+/, '')
        // html / body as the subject; `html:has(...) .page-content` styles the shell's own markup.
        if (/^(html|body)\b/.test(bare) && !/[\s>+~]/.test(bare.replace(/\([^)]*\)/g, ''))) leaks.push(sel)
        if (/^body\b/.test(bare)) leaks.push(sel)
        // A first compound that is an element without a class (`a`, `input[type]`)
        // matches anywhere in the document; `li.media-item` is the engine's own markup.
        const first = bare.split(/[\s>+~]/)[0]!.replace(/\[[^\]]*\]|\([^)]*\)/g, '')
        if (/^[a-z*]/i.test(first) && !/[.#]/.test(first) && !/^html(?![a-z-])/.test(first)) leaks.push(sel)
      }
    })
    expect(leaks).toEqual([])
  })

  it('leaves files that are not the engine\'s alone', () => {
    const css = 'a { color: red } body { margin: 0 }'
    const out = postcss([scopeEngineCss()]).process(css, { from: '/app/src/own.css' }).css
    expect(out).toBe(css)
  })
})
