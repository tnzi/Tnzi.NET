// @vitest-environment node
/**
 * Closing `TChatApp`'s side panel keeps the conversation where it was, in a real browser
 * (`fixtures/aside-close-scroll-page.ts`): the conversation scroller is read in every frame from the
 * close on, and its `scrollTop` never moves from where it was put, on a desktop (the column the panel
 * took is given back to the conversation) and on a phone (the panel is a screen of its own, closed
 * by its back button).
 *
 * Needs Chromium through Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright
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
type Browser = Awaited<ReturnType<Playwright['chromium']['launch']>>
type Page = Awaited<ReturnType<Browser['newPage']>>
// A variable, not a literal: Vite resolves a literal specifier when it transforms this file,
// so a machine without Playwright would fail the whole file instead of skipping it.
const PLAYWRIGHT = 'playwright'
let browser: Browser | null = null
let skipReason = ''
if (!existsSync(resolve(pkgRoot, 'dist/chat.js')) || !existsSync(resolve(pkgRoot, 'dist/style.css'))) {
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

const SCROLLER = '.t-chat-app__thread'
const DESKTOP = { width: 1280, height: 800 }
const PHONE = { width: 390, height: 760 }

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`TChatApp closing its side panel${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-aside-close-scroll-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/aside-close-scroll-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  async function open(viewport: { width: number; height: number }, phone = false): Promise<{ page: Page; errors: string[] }> {
    const page = await browser!.newPage({ viewport, hasTouch: phone, isMobile: phone })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('.fixture-aside')
    await page.waitForTimeout(300)
    return { page, errors }
  }

  /** Puts the conversation mid-way (well clear of either end), then returns where it is. */
  async function scrollMidway(page: Page): Promise<number> {
    await page.evaluate((selector) => {
      const el = document.querySelector<HTMLElement>(selector)!
      el.scrollTop = Math.round((el.scrollHeight - el.clientHeight) / 3)
    }, SCROLLER)
    await page.waitForTimeout(300)
    return page.evaluate((selector) => document.querySelector<HTMLElement>(selector)!.scrollTop, SCROLLER)
  }

  /** Clicks `button` and reads the scroller's `scrollTop` in each of the next frames. */
  function closeAndSample(page: Page, button: string): Promise<number[]> {
    return page.evaluate(([selector, target]) => new Promise<number[]>((done) => {
      const el = document.querySelector<HTMLElement>(selector as string)!
      const samples: number[] = []
      const tick = (frames: number) => {
        samples.push(el.scrollTop)
        if (frames <= 0) done(samples)
        else requestAnimationFrame(() => tick(frames - 1))
      }
      document.querySelector<HTMLElement>(target as string)!.click()
      tick(30)
    }), [SCROLLER, button])
  }

  it('desktop: closing by the top bar’s toggle leaves the conversation where it was', async () => {
    const { page, errors } = await open(DESKTOP)
    const before = await scrollMidway(page)
    expect(before).toBeGreaterThan(200)

    const samples = await closeAndSample(page, '.t-chat-app__aside-toggle')
    expect(await page.$('.fixture-aside')).toBeNull()
    expect(new Set(samples)).toEqual(new Set([before]))
    await page.waitForTimeout(300)
    expect(await page.evaluate((s) => document.querySelector<HTMLElement>(s)!.scrollTop, SCROLLER)).toBe(before)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('phone: closing the panel’s screen by its back button leaves the conversation where it was', async () => {
    const { page, errors } = await open(PHONE, true)
    const before = await scrollMidway(page)
    expect(before).toBeGreaterThan(200)

    const samples = await closeAndSample(page, '.t-aside-panel__back')
    expect(await page.$('.fixture-aside')).toBeNull()
    expect(new Set(samples)).toEqual(new Set([before]))
    await page.waitForTimeout(300)
    expect(await page.evaluate((s) => document.querySelector<HTMLElement>(s)!.scrollTop, SCROLLER)).toBe(before)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)
})
