// @vitest-environment node
/**
 * `TButton loading` in a real browser: a quick operation draws no spinner, a long one draws
 * it after about 200 ms, and the button keeps its width (and so does what follows it) when
 * the spinner appears and when it goes (`fixtures/button-busy-page.ts`, bundled here with
 * Vite, on the built `@tnzi/ui-ai/controls`).
 *
 * Layout and the stylesheet are the browser's, which no test DOM models, so this needs Chromium
 * through Playwright, and `pnpm build` first (it reads `dist/`). Playwright is not a dependency
 * of the package: where it cannot be loaded (or has no browser) the suite is skipped and says so.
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
if (!existsSync(resolve(pkgRoot, 'dist/controls.js')) || !existsSync(resolve(pkgRoot, 'dist/controls.css'))) {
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
<link rel="stylesheet" href="/controls.css">
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`TButton loading in a browser${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-button-busy-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/button-busy-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const files: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/page.js': { body: readFileSync(join(outDir, 'page.js'), 'utf8'), type: 'text/javascript' },
      '/controls.css': { body: readFileSync(resolve(pkgRoot, 'dist/controls.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const file = files[(req.url ?? '/').split('?')[0]!]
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

  type Box = { plain: number; icon: number; marker: number }
  const measure = (page: import('playwright').Page): Promise<Box> =>
    page.evaluate(() => {
      const left = (selector: string) => document.querySelector(selector)!.getBoundingClientRect()
      return { plain: left('.plain').width, icon: left('.with-icon').width, marker: left('.marker').left }
    })
  const spinners = (page: import('playwright').Page) => page.locator('[data-button-spinner]').count()
  const setBusy = (page: import('playwright').Page, value: boolean) =>
    page.evaluate((v) => (window as unknown as { __setBusy: (b: boolean) => void }).__setBusy(v), value)

  it('a 50 ms operation draws no spinner', async () => {
    const page = await browser!.newPage({ viewport: { width: 800, height: 300 } })
    await page.goto(pageUrl)
    await page.waitForSelector('.plain')
    // Watch for a spinner in the page itself, so no frame of one is missed between polls.
    await page.evaluate(() => {
      const seen = window as unknown as { __spinnerSeen: boolean }
      seen.__spinnerSeen = false
      new MutationObserver(() => {
        if (document.querySelector('[data-button-spinner]')) seen.__spinnerSeen = true
      }).observe(document.body, { subtree: true, childList: true })
    })
    await setBusy(page, true)
    await page.waitForTimeout(50)
    await setBusy(page, false)
    await page.waitForTimeout(600)
    expect(await page.evaluate(() => (window as unknown as { __spinnerSeen: boolean }).__spinnerSeen)).toBe(false)
    await page.close()
  })

  it('a 2 s operation draws the spinner after about 200 ms, with the width unchanged throughout', async () => {
    const page = await browser!.newPage({ viewport: { width: 800, height: 300 } })
    await page.goto(pageUrl)
    await page.waitForSelector('.plain')
    const before = await measure(page)
    await setBusy(page, true)
    await page.waitForTimeout(100)
    expect(await spinners(page)).toBe(0)
    expect(await measure(page)).toEqual(before)
    // Busy but not yet drawn: refuses clicks, looks the same.
    expect(await page.locator('.plain').evaluate((el) => (el as HTMLButtonElement).disabled)).toBe(true)
    expect(await page.locator('.plain').evaluate((el) => getComputedStyle(el).opacity)).toBe('1')
    await page.waitForSelector('[data-button-spinner]', { timeout: 400 })
    expect(await spinners(page)).toBe(2)
    expect(await measure(page)).toEqual(before)
    expect(await page.locator('.plain').evaluate((el) => getComputedStyle(el).opacity)).toBe('0.8')
    // The label is hidden under the spinner, not removed.
    expect(await page.locator('.plain .t-button__label').evaluate((el) => getComputedStyle(el).visibility)).toBe('hidden')
    await page.waitForTimeout(1700)
    await setBusy(page, false)
    await page.waitForTimeout(50)
    expect(await spinners(page)).toBe(0)
    expect(await measure(page)).toEqual(before)
    await page.close()
  })

  it('a spinner that appeared stays at least half a second', async () => {
    const page = await browser!.newPage({ viewport: { width: 800, height: 300 } })
    await page.goto(pageUrl)
    await page.waitForSelector('.plain')
    await setBusy(page, true)
    await page.waitForSelector('[data-button-spinner]', { timeout: 400 })
    await setBusy(page, false)
    await page.waitForTimeout(300)
    expect(await spinners(page)).toBe(2)
    await page.waitForSelector('[data-button-spinner]', { state: 'detached', timeout: 600 })
    await page.close()
  })
})
