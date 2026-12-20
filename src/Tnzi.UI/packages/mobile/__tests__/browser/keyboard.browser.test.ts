/**
 * `TMobileApp`'s keyboard state (`tnzi-mobile-app--keyboard`, from `usePinnedViewport`) in a real
 * browser (`fixtures/keyboard-page.ts`, bundled here with Vite from the built `dist/`).
 *
 * Resizing the page shrinks `innerHeight` and `visualViewport.height` together, which is what an
 * iOS home-screen app does when the keyboard opens: the shell must still see the keyboard, from
 * the drop below the tallest height seen at that width. What must hold: a focused field and a
 * drop beyond the threshold is open; blurring closes it; focus without a drop (a hardware
 * keyboard) or with a small one (browser chrome) stays closed; a rotation measures against the
 * new orientation. The Safari-tab shape (window tall, visual viewport short) is kept working by
 * overriding the visual viewport's height in the page.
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

describe.skipIf(!browser)(`TMobileApp keyboard class${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-keyboard-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/keyboard-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  const PORTRAIT = { width: 390, height: 844 }

  async function open() {
    const context = await browser!.newContext({ viewport: PORTRAIT, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('.page-current textarea.field')
    await page.waitForTimeout(200)
    return { page, errors, close: () => context.close() }
  }

  /** The class, the height written to the shell, and the window and viewport heights behind them. */
  const state = (page: Page) =>
    page.evaluate(() => {
      const app = document.querySelector('.tnzi-mobile-app') as HTMLElement
      return {
        keyboard: app.classList.contains('tnzi-mobile-app--keyboard'),
        height: app.style.getPropertyValue('--tnzi-mobile-viewport-height'),
        inner: window.innerHeight,
        visible: Math.round(window.visualViewport!.height),
      }
    })

  /** Resize the window (both heights follow), then let the resize events land. */
  async function resize(page: Page, width: number, height: number) {
    await page.setViewportSize({ width, height })
    await page.waitForTimeout(150)
  }

  const focus = (page: Page) => page.focus('.page-current textarea.field')
  async function blur(page: Page) {
    await page.evaluate(() => (document.activeElement as HTMLElement | null)?.blur())
    await page.waitForTimeout(800)
  }

  it('the window shrinking with the visual viewport: focused field is open, blur closes it', async () => {
    const { page, errors, close } = await open()
    expect((await state(page)).keyboard).toBe(false)

    await focus(page)
    await resize(page, 390, 508)
    const open1 = await state(page)
    // The home-screen shape: nothing between the window and what is visible.
    expect(open1.inner).toBe(open1.visible)
    expect(open1.keyboard).toBe(true)
    expect(open1.height).toBe('508px')

    await blur(page)
    await resize(page, 390, 844)
    const closed = await state(page)
    expect(closed.keyboard).toBe(false)
    expect(closed.height).toBe('844px')

    // A second time round, as after a reply has been sent.
    await focus(page)
    await resize(page, 390, 508)
    expect((await state(page)).keyboard).toBe(true)
    expect(errors).toEqual([])
    await close()
  }, 30_000)

  it('focus without a drop (a hardware keyboard) or with a small one (browser chrome) stays closed', async () => {
    const { page, close } = await open()
    await focus(page)
    await page.waitForTimeout(150)
    expect((await state(page)).keyboard).toBe(false)
    await resize(page, 390, 790)
    expect((await state(page)).keyboard).toBe(false)
    await close()
  }, 30_000)

  it('a rotation measures against the new orientation, and rotating back keeps portrait\'s height', async () => {
    const { page, close } = await open()
    await resize(page, 844, 390)
    await focus(page)
    await page.waitForTimeout(150)
    // Far below portrait's height, but nothing dropped in landscape.
    expect((await state(page)).keyboard).toBe(false)
    await resize(page, 844, 200)
    expect((await state(page)).keyboard).toBe(true)

    await blur(page)
    await resize(page, 390, 844)
    expect((await state(page)).keyboard).toBe(false)
    await focus(page)
    await resize(page, 390, 508)
    expect((await state(page)).keyboard).toBe(true)
    await close()
  }, 30_000)

  it('the Safari-tab shape (window tall, visual viewport short) is still open, and a stale one with no focus is closed', async () => {
    const { page, close } = await open()
    const setVisible = (height: number | null) =>
      page.evaluate((h) => {
        if (h === null) delete (window.visualViewport as unknown as Record<string, unknown>).height
        else Object.defineProperty(window.visualViewport!, 'height', { configurable: true, get: () => h })
        window.visualViewport!.dispatchEvent(new Event('resize'))
      }, height)

    await focus(page)
    await setVisible(480)
    await page.waitForTimeout(50)
    let s = await state(page)
    expect(s.inner).toBe(844)
    expect(s.keyboard).toBe(true)
    expect(s.height).toBe('480px')

    // The keyboard went down but the viewport still reports its height.
    await blur(page)
    s = await state(page)
    expect(s.keyboard).toBe(false)
    expect(s.height).toBe('')
    await setVisible(null)
    await close()
  }, 30_000)
})
