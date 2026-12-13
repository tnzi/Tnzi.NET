// @vitest-environment node
/**
 * `TMobileSheet` under a finger, in a real browser: the page (`fixtures/sheet-page.ts`, bundled
 * here with Vite from the built `dist/`) opens sheets whose bodies are taller than the sheet, and
 * the test drags them with trusted touch events (CDP `Input.dispatchTouchEvent`, the input path a
 * phone's touches take), not a mouse wheel.
 *
 * The engine decides on every touch whether it moves the sheet or leaves the content to scroll;
 * a wrong decision is invisible to a wheel or to a test DOM, and on a phone it leaves everything
 * below the first rows of a sheet out of reach. What must hold:
 *
 * - dragging the body scrolls it while it has somewhere to scroll, and the sheet stays where it is;
 * - dragging the body down when it is scrolled to the top moves the sheet down (and closes it);
 * - the header and the handle always move the sheet;
 * - with stops, the body scrolls at the highest stop, and below it a drag moves the sheet to the next stop.
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`). Playwright is not a
 * dependency of the package: where it cannot be loaded (or has no browser) the suite is skipped and says so.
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
type SheetName = 'header' | 'plain' | 'stops'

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

describe.skipIf(!browser)(`TMobileSheet dragged by touch${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-sheet-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/sheet-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  /** A phone-sized page with `name` open and settled. */
  async function openSheet(name: SheetName) {
    const context = await browser!.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForFunction(() => 'sheets' in window && document.querySelector('.page-current') !== null)
    await page.evaluate((n) => (window as unknown as { sheets: { open: (n: string) => void } }).sheets.open(n), name)
    await page.waitForSelector(`.sheet-${name}.modal-in`)
    await settle(page)
    const cdp = await context.newCDPSession(page)
    return { page, errors, cdp, close: () => context.close() }
  }

  async function settle(page: Page) {
    await page.waitForTimeout(100)
    await page.waitForFunction(() => document.getAnimations().length === 0)
    await page.waitForTimeout(100)
  }

  /** A finger from (x, y) moved by dy (negative: up) in small steps, the way a phone reports it. */
  async function drag(cdp: Awaited<ReturnType<typeof openSheet>>['cdp'], x: number, y: number, dy: number) {
    const steps = 20
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] })
    for (let i = 1; i <= steps; i++) {
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x, y: y + (dy * i) / steps }] })
      await new Promise((done) => setTimeout(done, 16))
    }
    // Hold still before lifting, so the end reads as a drag rather than a flick.
    await new Promise((done) => setTimeout(done, 350))
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  }

  const isOpen = (page: Page, name: SheetName) =>
    page.evaluate((n) => (window as unknown as { sheets: { opened: () => Record<string, boolean> } }).sheets.opened()[n], name)

  const state = (page: Page, name: SheetName) =>
    page.evaluate((n) => {
      const sheet = document.querySelector<HTMLElement>(`.sheet-${n}`)!
      const body = sheet.querySelector<HTMLElement>('.tnzi-mobile-sheet__body')!
      return { scrollTop: body.scrollTop, scrollable: body.scrollHeight - body.clientHeight, top: Math.round(sheet.getBoundingClientRect().top) }
    }, name)

  /** The centre of `selector` inside the sheet, in page coordinates. */
  const pointOf = (page: Page, name: SheetName, selector: string) =>
    page.evaluate(
      ([n, s]) => {
        const box = document.querySelector(`.sheet-${n} ${s}`)!.getBoundingClientRect()
        return { x: Math.round(box.left + box.width / 2), y: Math.round(box.top + box.height / 2) }
      },
      [name, selector] as const,
    )

  async function expectBodyScrollsThenSwipesClosed(name: SheetName) {
    const { page, errors, cdp, close } = await openSheet(name)
    try {
      const before = await state(page, name)
      expect(before.scrollable).toBeGreaterThan(400)
      expect(before.scrollTop).toBe(0)

      // Up on the body: the content scrolls, the sheet does not move.
      const body = await pointOf(page, name, '.tnzi-mobile-sheet__body')
      await drag(cdp, body.x, body.y + 100, -300)
      await settle(page)
      const scrolled = await state(page, name)
      expect(scrolled.scrollTop).toBeGreaterThan(150)
      expect(scrolled.top).toBe(before.top)
      expect(await isOpen(page, name)).toBe(true)

      // Down on the body while it is scrolled: it scrolls back, the sheet stays.
      await drag(cdp, body.x, body.y - 100, 120)
      await settle(page)
      const back = await state(page, name)
      expect(back.scrollTop).toBeLessThan(scrolled.scrollTop)
      expect(back.top).toBe(before.top)
      expect(await isOpen(page, name)).toBe(true)

      // At the top, down on the body swipes the sheet closed.
      await page.evaluate((n) => (document.querySelector(`.sheet-${n} .tnzi-mobile-sheet__body`)!.scrollTop = 0), name)
      await drag(cdp, body.x, body.y - 150, 500)
      await settle(page)
      expect(await isOpen(page, name)).toBe(false)
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }

  async function expectSwipedClosedFrom(name: SheetName, selector: string) {
    const { page, cdp, close } = await openSheet(name)
    try {
      // Scrolled first, so a header that only worked at the body's top would be caught.
      await page.evaluate((n) => (document.querySelector(`.sheet-${n} .tnzi-mobile-sheet__body`)!.scrollTop = 300), name)
      const at = await pointOf(page, name, selector)
      await drag(cdp, at.x, at.y, 500)
      await settle(page)
      expect(await isOpen(page, name)).toBe(false)
    } finally {
      await close()
    }
  }

  it('scrolls the body of a sheet with a header, and swipes it closed from the top', () => expectBodyScrollsThenSwipesClosed('header'), 30_000)
  it('scrolls the body of a sheet without a header, and swipes it closed from the top', () => expectBodyScrollsThenSwipesClosed('plain'), 30_000)

  it('moves the sheet by its header and its handle', async () => {
    await expectSwipedClosedFrom('header', '.sheet-title')
    await expectSwipedClosedFrom('header', '.tnzi-mobile-sheet__header')
    await expectSwipedClosedFrom('plain', '.tnzi-mobile-sheet__header')
  }, 60_000)

  it('with stops: below the highest a drag on the body moves the sheet up, at the highest it scrolls the body', async () => {
    const { page, errors, cdp, close } = await openSheet('stops')
    try {
      const half = await state(page, 'stops')
      expect(half.scrollTop).toBe(0)

      // At the half stop: up on the body takes the sheet to the next stop, nothing scrolls.
      const body = await pointOf(page, 'stops', '.tnzi-mobile-sheet__body')
      await drag(cdp, body.x, Math.min(body.y, 800), -250)
      await settle(page)
      const high = await state(page, 'stops')
      expect(high.top).toBeLessThan(half.top - 200)
      expect(high.scrollTop).toBe(0)

      // At the highest stop: up on the body scrolls it.
      const bodyHigh = await pointOf(page, 'stops', '.tnzi-mobile-sheet__body')
      await drag(cdp, bodyHigh.x, bodyHigh.y + 100, -300)
      await settle(page)
      const scrolled = await state(page, 'stops')
      expect(scrolled.scrollTop).toBeGreaterThan(150)
      expect(scrolled.top).toBe(high.top)

      // Scrolled back to its top, down on the body moves the sheet down again.
      await page.evaluate(() => (document.querySelector('.sheet-stops .tnzi-mobile-sheet__body')!.scrollTop = 0))
      await drag(cdp, bodyHigh.x, bodyHigh.y - 150, 250)
      await settle(page)
      const lower = await state(page, 'stops')
      expect(lower.top).toBeGreaterThan(high.top + 100)
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it('keeps the layout: header and body fill the sheet, the body has no page padding', async () => {
    const { page, close } = await openSheet('header')
    try {
      const layout = await page.evaluate(() => {
        const sheet = document.querySelector<HTMLElement>('.sheet-header')!
        const inner = sheet.querySelector<HTMLElement>('.sheet-modal-inner')!.getBoundingClientRect()
        const header = sheet.querySelector<HTMLElement>('.tnzi-mobile-sheet__header')!.getBoundingClientRect()
        const bodyEl = sheet.querySelector<HTMLElement>('.tnzi-mobile-sheet__body')!
        const body = bodyEl.getBoundingClientRect()
        const style = getComputedStyle(bodyEl)
        return {
          innerTop: inner.top, innerBottom: inner.bottom, headerTop: header.top, headerBottom: header.bottom,
          bodyTop: body.top, bodyBottom: body.bottom, paddingTop: style.paddingTop, position: style.position,
        }
      })
      expect(layout.headerTop).toBeCloseTo(layout.innerTop, 0)
      expect(layout.bodyTop).toBeCloseTo(layout.headerBottom, 0)
      expect(layout.bodyBottom).toBeCloseTo(layout.innerBottom, 0)
      expect(layout.paddingTop).toBe('0px')
      expect(layout.position).toBe('static')
    } finally {
      await close()
    }
  }, 30_000)
})
