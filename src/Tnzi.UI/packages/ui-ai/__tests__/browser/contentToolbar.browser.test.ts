// @vitest-environment node
/**
 * `TContentPage`'s toolbar row in a real browser, at phone width: nothing in it
 * covers anything else. The back button stays whole and can be pressed, the
 * left side gives way first, and a right side that does not fit beside the
 * back button wraps to a row of its own (and its buttons wrap if that row is
 * too narrow too); with room, everything stays on one row.
 *
 * Overlap is layout, which no test DOM models, so this needs Chromium through
 * Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright
 * cannot be loaded (or has no browser) the suite is skipped and says so.
 */
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import { createServer, type Server } from 'node:http'
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import type { AddressInfo } from 'node:net'

const pkgRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..')

type Playwright = typeof import('playwright')
// A variable, not a literal: Vite resolves a literal specifier when it transforms this file,
// so a machine without Playwright would fail the whole file instead of skipping it.
const PLAYWRIGHT = 'playwright'
let browser: Awaited<ReturnType<Playwright['chromium']['launch']>> | null = null
let skipReason = ''
if (!existsSync(resolve(pkgRoot, 'dist/components.js')) || !existsSync(resolve(pkgRoot, 'dist/style.css'))) {
  skipReason = 'dist/ is not built (run `pnpm build` first)'
} else {
  try {
    const playwright = (await import(/* @vite-ignore */ PLAYWRIGHT)) as Playwright
    browser = await playwright.chromium.launch()
  } catch (error) {
    skipReason = `Playwright with Chromium is not available here (${(error as Error).message.split('\n')[0]})`
  }
}

const PAGE = `<!DOCTYPE html><html lang="en"><head>
<meta name="viewport" content="width=device-width, initial-scale=1">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

type Box = { left: number; right: number; top: number; bottom: number }
interface Layout {
  row: Box
  back: Box
  backHit: boolean
  start: Box
  ends: Box[]
}

describe.skipIf(!browser)(`TContentPage toolbar at phone width${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-toolbar-'))
    const { build } = await import('vite')
    await build({
      configFile: false,
      root: pkgRoot,
      logLevel: 'silent',
      define: { 'process.env.NODE_ENV': '"production"' },
      build: {
        outDir,
        emptyOutDir: true,
        minify: false,
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/toolbar-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const fixed: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const path = (req.url ?? '/').split('?')[0]!
      const built = /^\/[\w.-]+\.js$/.test(path) && existsSync(join(outDir, path)) ? join(outDir, path) : null
      const file = fixed[path] ?? (built ? { body: readFileSync(built, 'utf8'), type: 'text/javascript' } : null)
      if (!file) {
        res.writeHead(404).end()
        return
      }
      res.writeHead(200, { 'content-type': `${file.type}; charset=utf-8` })
      res.end(file.body)
    })
    pageUrl = await new Promise((done) => server!.listen(0, '127.0.0.1', () => done(`http://127.0.0.1:${(server!.address() as AddressInfo).port}/`)))
  }, 60_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  const layout = (page: Awaited<ReturnType<NonNullable<typeof browser>['newPage']>>) =>
    page.evaluate((): Layout => {
      const box = (el: Element): Box => {
        const r = el.getBoundingClientRect()
        return { left: r.left, right: r.right, top: r.top, bottom: r.bottom }
      }
      const back = document.querySelector('[data-content-page-back]')!
      const b = back.getBoundingClientRect()
      const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2)
      return {
        row: box(document.querySelector('.t-content-page__toolbar')!),
        back: box(back),
        backHit: Boolean(hit && back.contains(hit)),
        start: box(document.querySelector('.t-content-page__start')!),
        ends: [...document.querySelectorAll('.fixture-end')].map(box),
      }
    })

  const overlaps = (a: Box, b: Box) => a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5
  const inside = (a: Box, row: Box) => a.left >= row.left - 0.5 && a.right <= row.right + 0.5

  it('a right side too wide for a phone wraps under the back button instead of covering it', async () => {
    const page = await browser!.newPage({ viewport: { width: 390, height: 800 } })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('.fixture-end')

    const wide = await layout(page)
    expect(wide.backHit).toBe(true)
    for (const end of wide.ends) {
      expect(overlaps(end, wide.back)).toBe(false)
      expect(inside(end, wide.row)).toBe(true)
    }
    expect(Math.min(...wide.ends.map((e) => e.top))).toBeGreaterThanOrEqual(wide.back.bottom - 0.5)
    for (let i = 1; i < wide.ends.length; i += 1) expect(overlaps(wide.ends[i]!, wide.ends[i - 1]!)).toBe(false)

    // With room for it, the right side stays on the back button's row.
    await page.evaluate(() => (window as unknown as { toolbar: { set: (n: number) => void } }).toolbar.set(1))
    await page.waitForFunction(() => document.querySelectorAll('.fixture-end').length === 1)
    const roomy = await layout(page)
    expect(roomy.backHit).toBe(true)
    expect(overlaps(roomy.ends[0]!, roomy.back)).toBe(false)
    expect(Math.abs(roomy.ends[0]!.top - roomy.back.top)).toBeLessThan(8)
    expect(overlaps(roomy.start, roomy.ends[0]!)).toBe(false)

    expect(errors).toEqual([])
    await page.close()
  }, 30_000)
})
