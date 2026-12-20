/**
 * `TMobileMessages` on the real engine, in a real browser (`fixtures/messages-page.ts`, bundled
 * here with Vite from the built `dist/`): a page that opens a conversation and scrolls an earlier
 * turn into view stays there. Before, the engine's follow glided toward the newest message for
 * about 300 ms after the turns appeared and carried the view away.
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

describe.skipIf(!browser)(`TMobileMessages on the engine${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-messages-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/messages-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  type Api = { load(n: number): Promise<void>; add(): Promise<void>; stream(n: number): Promise<void>; growNow(): Promise<void>; reveal(n: number): boolean; suspend(): void; resume(): void; mode(): string; atEnd(): boolean; distance(): number }

  async function open() {
    const context = await browser!.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('.page-current .tnzi-mobile-messages')
    await page.waitForTimeout(300)
    return { page, errors, close: () => context.close() }
  }

  /** Where turn `n` sits relative to the top of the scrolling area, in px. */
  const turnTop = (page: Page, n: number) =>
    page.evaluate((turn) => {
      const area = document.querySelector<HTMLElement>('.page-current .page-content')!.getBoundingClientRect()
      return document.querySelector<HTMLElement>(`.page-current [data-turn="${turn}"]`)!.getBoundingClientRect().top - area.top
    }, n)

  const scrollTop = (page: Page) => page.evaluate(() => document.querySelector<HTMLElement>('.page-current .page-content')!.scrollTop)
  const maxScroll = (page: Page) => page.evaluate(() => {
    const el = document.querySelector<HTMLElement>('.page-current .page-content')!
    return el.scrollHeight - el.clientHeight
  })

  it('a turn revealed right after the conversation loads stays in view', async () => {
    const { page, errors, close } = await open()
    await page.evaluate(async () => {
      const api = (window as unknown as { messages: Api }).messages
      await api.load(40)
      api.reveal(12)
    })
    // The scroll position never moves after the reveal, and once the turns have slid in, turn 12 is at the top.
    const at = await scrollTop(page)
    for (let i = 0; i < 12; i++) {
      await page.waitForTimeout(50)
      expect(await scrollTop(page)).toBe(at)
    }
    expect(Math.abs(await turnTop(page, 12))).toBeLessThan(2)
    expect(await scrollTop(page)).toBeLessThan((await maxScroll(page)) - 200)
    expect(errors).toEqual([])
    await close()
  })

  it('after a reveal a new turn does not pull the view; back at the newest edge it follows again', async () => {
    const { page, close } = await open()
    await page.evaluate(async () => {
      const api = (window as unknown as { messages: Api }).messages
      await api.load(40)
      api.reveal(12)
    })
    await page.waitForTimeout(400)
    const before = await scrollTop(page)
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.add())
    await page.waitForTimeout(600)
    expect(await scrollTop(page)).toBe(before)

    // The reader scrolls to the newest turn: following is back, and the next turn is brought into view.
    await page.evaluate(() => {
      const el = document.querySelector<HTMLElement>('.page-current .page-content')!
      el.scrollTop = el.scrollHeight
    })
    await page.waitForTimeout(200)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.mode())).toBe('follow')
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.add())
    await page.waitForTimeout(600)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    await close()
  })

  it('while following, a new turn glides into view', async () => {
    const { page, close } = await open()
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.load(40))
    await page.waitForTimeout(600)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.add())
    await page.waitForTimeout(600)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    await close()
  })

  it('a reply growing inside the newest turn (wrapped in layers) keeps the newest line in view', async () => {
    const { page, close } = await open()
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.load(20))
    await page.waitForTimeout(600)
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.stream(40))
    await page.waitForTimeout(100)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.atEnd())).toBe(true)
    await close()
  })

  it('a reader who scrolled up is not pulled down by a growing reply; the back-to-latest button brings them back', async () => {
    const { page, close } = await open()
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.load(20))
    await page.waitForTimeout(600)
    expect(await page.locator('.tnzi-mobile-messages__latest-button').count()).toBe(0)
    await page.evaluate(() => {
      const el = document.querySelector<HTMLElement>('.page-current .page-content')!
      el.dispatchEvent(new Event('touchstart'))
      el.scrollTop = 300
    })
    await page.waitForTimeout(100)
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.stream(20))
    await page.waitForTimeout(100)
    expect(await scrollTop(page)).toBe(300)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.atEnd())).toBe(false)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.distance())).toBeGreaterThan(500)

    // The button floats over the messages, inside the visible area, above the bottom edge.
    const button = page.locator('.tnzi-mobile-messages__latest-button')
    await button.waitFor({ state: 'visible' })
    const box = await button.boundingBox()
    expect(box).not.toBeNull()
    expect(box!.y + box!.height).toBeLessThanOrEqual(844)
    expect(box!.y).toBeGreaterThan(844 / 2)
    expect(await button.getAttribute('aria-label')).toBe('Back to latest')

    await button.click()
    await page.waitForTimeout(600)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    expect(await page.locator('.tnzi-mobile-messages__latest-button').count()).toBe(0)
    // Following again: the reply keeps growing into view.
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.stream(10))
    await page.waitForTimeout(100)
    expect(Math.abs((await scrollTop(page)) - (await maxScroll(page)))).toBeLessThan(2)
    await close()
  })

  it('a script scrolling up, then a reply growing in the same frame: the reader stays where the script put them', async () => {
    const { page, close } = await open()
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.load(20))
    await page.waitForTimeout(600)
    const target = await page.evaluate(async () => {
      const el = document.querySelector<HTMLElement>('.page-current .page-content')!
      const top = el.scrollHeight - el.clientHeight - 600
      el.scrollTo({ top })
      // The growth lands before the scroll event of the scrollTo.
      await (window as unknown as { messages: Api }).messages.growNow()
      return top
    })
    await page.waitForTimeout(400)
    expect(Math.abs((await scrollTop(page)) - target)).toBeLessThan(2)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.atEnd())).toBe(false)
    expect(await page.locator('.tnzi-mobile-messages__latest-button').count()).toBe(1)
    await close()
  })

  it('a scroll during the glide to a new turn (neither touch nor wheel) cancels the glide', async () => {
    const { page, close } = await open()
    await page.evaluate(() => (window as unknown as { messages: Api }).messages.load(40))
    await page.waitForTimeout(600)
    const target = await page.evaluate(async () => {
      await (window as unknown as { messages: Api }).messages.add()
      // Two frames into the glide, a script scrolls up.
      await new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done)))
      const el = document.querySelector<HTMLElement>('.page-current .page-content')!
      const top = el.scrollHeight - el.clientHeight - 800
      el.scrollTo({ top })
      return top
    })
    await page.waitForTimeout(600)
    expect(Math.abs((await scrollTop(page)) - target)).toBeLessThan(2)
    expect(await page.evaluate(() => (window as unknown as { messages: Api }).messages.atEnd())).toBe(false)
    await close()
  })
})
