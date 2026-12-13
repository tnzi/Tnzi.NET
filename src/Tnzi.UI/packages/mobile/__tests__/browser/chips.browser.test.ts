/**
 * `TMobileChips` under a finger, in a real browser: the page (`fixtures/chips-page.ts`, bundled
 * here with Vite from the built `dist/`) has a row of topics wider than the phone above a long
 * list, and the test moves trusted touch events over it (CDP `Input.dispatchTouchEvent`).
 *
 * What must hold: a sideways swipe scrolls the row and not the page; a vertical move that starts
 * on the row scrolls the page and not the row; a tap chooses a pill, and a chosen pill past the
 * row's edge is scrolled into view inside the row.
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`); where either is
 * missing the suite is skipped and says so.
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
type Browser = Awaited<ReturnType<Playwright['chromium']['launch']>>
type Page = Awaited<ReturnType<Browser['newPage']>>

// A variable, not a literal: Vite resolves a literal specifier when it transforms this file,
// so a machine without Playwright would fail the whole file instead of skipping it.
const PLAYWRIGHT = 'playwright'
let browser: Browser | null = null
let skipReason = ''
if (!existsSync(resolve(pkgRoot, 'dist/index.js')) || !existsSync(resolve(pkgRoot, 'dist/style.css'))) {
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
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`TMobileChips under a finger${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-chips-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/chips-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const files: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/page.js': { body: readFileSync(join(outDir, 'page.js'), 'utf8'), type: 'text/javascript' },
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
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
  }, 120_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  async function open() {
    const context = await browser!.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('.page-current .topics')
    await page.waitForTimeout(300)
    const cdp = await context.newCDPSession(page)
    return { page, errors, cdp, close: () => context.close() }
  }

  /** A finger from (x, y) moved by (dx, dy) in small steps, then lifted. */
  async function drag(cdp: Awaited<ReturnType<typeof open>>['cdp'], x: number, y: number, dx: number, dy: number) {
    const steps = 20
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] })
    for (let i = 1; i <= steps; i++) {
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: x + (dx * i) / steps, y: y + (dy * i) / steps }] })
      await new Promise((done) => setTimeout(done, 16))
    }
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
    await new Promise((done) => setTimeout(done, 400))
  }

  const scrolls = (page: Page) =>
    page.evaluate(() => ({
      row: document.querySelector<HTMLElement>('.page-current .topics')!.scrollLeft,
      page: document.querySelector<HTMLElement>('.page-current .page-content')!.scrollTop,
    }))

  it('a sideways swipe scrolls the row and not the page; the row is one line', async () => {
    const { page, errors, cdp, close } = await open()
    const box = (await page.locator('.page-current .topics').boundingBox())!
    expect(box.height).toBeLessThan(48)
    expect(await page.evaluate(() => {
      const row = document.querySelector<HTMLElement>('.page-current .topics')!
      return row.scrollWidth > row.clientWidth
    })).toBe(true)
    await drag(cdp, box.x + 320, box.y + box.height / 2, -220, 0)
    const after = await scrolls(page)
    expect(after.row).toBeGreaterThan(100)
    expect(after.page).toBe(0)
    expect(errors).toEqual([])
    await close()
  })

  it('a vertical move on the row scrolls the page and leaves the row', async () => {
    const { page, cdp, close } = await open()
    const box = (await page.locator('.page-current .topics').boundingBox())!
    await drag(cdp, box.x + 200, box.y + box.height / 2, 0, -200)
    const after = await scrolls(page)
    expect(after.page).toBeGreaterThan(100)
    expect(after.row).toBe(0)
    await close()
  })

  it('a tap chooses a pill, and a chosen pill past the edge is brought into view', async () => {
    const { page, close } = await open()
    await page.locator('.page-current .topics button', { hasText: 'Chips' }).tap()
    expect(await page.evaluate(() => (window as unknown as { chips: { value: () => unknown } }).chips.value())).toBe('chips')
    expect(await page.locator('.page-current .topics [aria-pressed="true"]').textContent()).toContain('Chips')
    // The last pill, chosen by script, scrolls into view inside the row.
    await page.evaluate(() => document.querySelector<HTMLElement>('.page-current .topics button:last-child')!.click())
    await page.waitForTimeout(600)
    const shown = await page.evaluate(() => {
      const row = document.querySelector<HTMLElement>('.page-current .topics')!.getBoundingClientRect()
      const pill = document.querySelector<HTMLElement>('.page-current .topics button:last-child')!.getBoundingClientRect()
      return pill.left >= row.left && pill.right <= row.right
    })
    expect(shown).toBe(true)
    expect((await scrolls(page)).page).toBe(0)
    await close()
  })
})
