/**
 * `TMobileSegmented` options with icons, in a real browser on an iPhone-sized page
 * (`fixtures/segmented-page.ts`, bundled here with Vite from the built `dist/`).
 *
 * What must hold: the icon is 16 px, before the label with 5 px between them, the two
 * centred together in the segment and on one line; a segment with an icon is as tall
 * as one without; a long label truncates while its icon keeps its size; tapping an
 * option with an icon chooses it.
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`); where either is
 * missing the suite is skipped and says so. With `SEGMENTED_SHOTS=<folder>` it saves
 * screenshots there.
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

describe.skipIf(!browser)(`TMobileSegmented with icons${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-segmented-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/segmented-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  async function open(dark = false) {
    const context = await browser!.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl + (dark ? '?dark' : ''))
    await page.waitForSelector('.page-current .with-icons svg')
    await page.waitForTimeout(300)
    return { page, errors, close: () => context.close() }
  }

  /** Boxes of each option of a row: the button, its icon and its label. */
  const measure = (page: Page, row: string) =>
    page.evaluate((selector) => {
      const box = (el: Element | null) => {
        if (!el) return null
        const r = el.getBoundingClientRect()
        return { left: r.left, right: r.right, top: r.top, bottom: r.bottom, width: r.width, height: r.height }
      }
      return [...document.querySelectorAll(`.page-current ${selector} .tnzi-mobile-segmented__option`)].map((option) => {
        const label = option.querySelector('.tnzi-mobile-segmented__label')
        return {
          option: box(option),
          icon: box(option.querySelector('.tnzi-mobile-segmented__icon')),
          label: box(label),
          truncated: label ? label.scrollWidth > label.clientWidth : false,
          iconColor: option.querySelector('.tnzi-mobile-segmented__icon') ? getComputedStyle(option.querySelector('.tnzi-mobile-segmented__icon')!).color : null,
          labelColor: label ? getComputedStyle(label).color : null,
        }
      })
    }, row)

  for (const dark of [false, true]) {
    it(`draws a 16 px icon 5 px before the label, centred with it, as tall as a segment without (${dark ? 'dark' : 'light'})`, async () => {
      const { page, errors, close } = await open(dark)
      const withIcons = await measure(page, '.with-icons')
      const without = await measure(page, '.without-icons')
      expect(withIcons).toHaveLength(3)
      for (const [i, o] of withIcons.entries()) {
        expect(o.icon!.width).toBeCloseTo(16, 0)
        expect(o.icon!.height).toBeCloseTo(16, 0)
        expect(o.label!.left - o.icon!.right).toBeCloseTo(5, 0)
        // One line: the icon's middle is the label's middle.
        expect((o.icon!.top + o.icon!.bottom) / 2).toBeCloseTo((o.label!.top + o.label!.bottom) / 2, 0)
        // Centred together in the segment.
        const before = o.icon!.left - o.option!.left
        const after = o.option!.right - o.label!.right
        expect(Math.abs(before - after)).toBeLessThan(1.5)
        expect(o.option!.height).toBeCloseTo(without[i]!.option!.height, 0)
        // The icon takes the label's colour.
        expect(o.iconColor).toBe(o.labelColor)
      }
      if (process.env.SEGMENTED_SHOTS) {
        await page.screenshot({ path: `${process.env.SEGMENTED_SHOTS}/segmented-${dark ? 'dark' : 'light'}.png`, clip: { x: 0, y: 40, width: 390, height: 240 } })
      }
      expect(errors).toEqual([])
      await close()
    }, 30_000)
  }

  it('lets a long label truncate while its icon keeps its size', async () => {
    const { page, close } = await open()
    const long = await measure(page, '.long-labels')
    for (const o of long) {
      expect(o.truncated).toBe(true)
      expect(o.icon!.width).toBeCloseTo(16, 0)
      expect(o.label!.right).toBeLessThanOrEqual(o.option!.right)
    }
    await close()
  }, 30_000)

  it('a tap on an option with an icon chooses it', async () => {
    const { page, close } = await open()
    await page.tap('.page-current .with-icons .tnzi-mobile-segmented__option:nth-child(3)')
    await page.waitForTimeout(100)
    const pressed = await page.$$eval('.page-current .with-icons .tnzi-mobile-segmented__option', (els) => els.map((el) => el.getAttribute('aria-pressed')))
    expect(pressed).toEqual(['false', 'false', 'true'])
    await close()
  }, 30_000)
})
