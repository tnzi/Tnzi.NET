/**
 * `TMobileModelPicker` as a row of an inset `TMobileList`, in a real browser with the real engine:
 * the page (`fixtures/model-picker-page.ts`, bundled here with Vite from the built `dist/`) has a
 * plain row with an icon above the picker's row, whose `#media` slot holds an icon too.
 *
 * What must hold: the list's `<ul>` has only rows for children (the picker's sheet lives in its
 * own row), so the last row draws no bottom divider; the picker's title lines up with the sibling
 * row's title; the sheet opens from the row, picking an effort closes it and the row follows, and
 * the sheet is back inside the row afterwards.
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

describe.skipIf(!browser)(`TMobileModelPicker row in a list${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-model-picker-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/model-picker-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
    await page.waitForSelector('.page-current .settings .tnzi-mobile-model-picker')
    await page.waitForTimeout(300)
    return { page, errors, close: () => context.close() }
  }

  it('the list holds only rows, so the last row (the picker) draws no bottom divider', async () => {
    const { page, errors, close } = await open()
    const shape = await page.evaluate(() => {
      const ul = document.querySelector('.page-current .settings ul')!
      const last = ul.lastElementChild as HTMLElement
      const inner = last.querySelector('.item-inner')!
      const after = getComputedStyle(inner, '::after')
      return {
        children: Array.from(ul.children).map((c) => c.tagName),
        lastIsPicker: last.classList.contains('tnzi-mobile-model-picker'),
        sheetInRow: !!last.querySelector('.sheet-modal'),
        divider: after.display === 'none' || after.content === 'none' || parseFloat(after.height) === 0,
        firstDivider: getComputedStyle(ul.firstElementChild!.querySelector('.item-inner')!, '::after').display,
      }
    })
    expect(shape.children).toEqual(['LI', 'LI'])
    expect(shape.lastIsPicker).toBe(true)
    expect(shape.sheetInRow).toBe(true)
    expect(shape.firstDivider).not.toBe('none')
    expect(shape.divider).toBe(true)
    expect(errors).toEqual([])
    await close()
  })

  it("the picker's icon puts its title where the sibling row's title is", async () => {
    const { page, close } = await open()
    const lefts = await page.evaluate(() => {
      const left = (sel: string) => document.querySelector(sel)!.getBoundingClientRect().left
      return {
        theme: left('.page-current .theme-row .item-title'),
        picker: left('.page-current .tnzi-mobile-model-picker .item-title'),
        icon: !!document.querySelector('.page-current .tnzi-mobile-model-picker .item-media .icon-model'),
      }
    })
    expect(lefts.icon).toBe(true)
    expect(Math.abs(lefts.picker - lefts.theme)).toBeLessThan(1)
    await close()
  })

  it('the row opens the sheet; picking an effort closes it, the row follows and the sheet is back in the row', async () => {
    const { page, errors, close } = await open()
    await page.click('.page-current .tnzi-mobile-model-picker .item-link')
    await page.waitForSelector('.tnzi-mobile-model-picker__sheet.modal-in')
    await page.waitForTimeout(400)
    await page.click('.tnzi-mobile-model-picker__sheet [data-effort-row]')
    await page.click('.tnzi-mobile-model-picker__sheet [data-picker-item="effort:high"]')
    await page.waitForFunction(() => !document.querySelector('.tnzi-mobile-model-picker__sheet.modal-in'))
    await page.waitForTimeout(600)
    const after = await page.evaluate(() => ({
      chosen: (window as unknown as { picker: { value(): unknown } }).picker.value(),
      text: document.querySelector('.page-current .tnzi-mobile-model-picker .item-after')!.textContent,
      sheetInRow: !!document.querySelector('.page-current .tnzi-mobile-model-picker .sheet-modal'),
      ulChildren: Array.from(document.querySelector('.page-current .settings ul')!.children).map((c) => c.tagName),
    }))
    expect(after.chosen).toEqual({ model: 'opus', effort: 'high' })
    expect(after.text).toBe('Opus 5.5 · High')
    expect(after.sheetInRow).toBe(true)
    expect(after.ulChildren).toEqual(['LI', 'LI'])
    expect(errors).toEqual([])
    await close()
  })
})
