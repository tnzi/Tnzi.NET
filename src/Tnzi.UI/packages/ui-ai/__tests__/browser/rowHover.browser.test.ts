// @vitest-environment node
/**
 * Rows whose actions show on hover and whose cut-off title slides to its end
 * under the pointer (`TThreadList`, `TSidebarNav`, `TListItem`), in a real
 * browser with a real mouse and keyboard:
 *
 * - the row's tooltip ("last active ...") opens and stays open while its title
 *   slides: the slide scrolls an element inside the tooltip's control, which
 *   cannot move it; a scroll of the page still closes it;
 * - the row's actions go away when the pointer leaves a row it clicked: the
 *   click leaves focus in the row, and only keyboard focus keeps them shown;
 * - a sliding title is drawn without an ellipsis even where the host's own
 *   scoped style sets one, so the row never goes blank.
 *
 * Both depend on events and selectors only a browser has (scroll events from
 * `scrollLeft`, `:focus-visible` after a click), so this needs Chromium through
 * Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright
 * cannot be loaded the suite is skipped and says so.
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

describe.skipIf(!browser)(`Row hover${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-row-hover-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/row-hover-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  type Page = Awaited<ReturnType<NonNullable<typeof browser>['newPage']>>
  const open = async (): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: 900, height: 600 } })
    await page.goto(pageUrl)
    await page.waitForSelector('.t-thread-list__row .t-thread-list__select')
    await page.waitForSelector('.t-sidebar-nav__row')
    return page
  }
  const center = async (page: Page, selector: string): Promise<{ x: number; y: number }> => {
    const box = (await page.locator(selector).first().boundingBox())!
    return { x: box.x + box.width / 2, y: box.y + box.height / 2 }
  }
  const hover = async (page: Page, selector: string): Promise<void> => {
    const at = await center(page, selector)
    await page.mouse.move(at.x, at.y)
  }
  /* Shown: the bubble is marked open and its fade-in has ended. Its text alone says nothing: it stays set while hidden. */
  const bubbleOpacity = (page: Page) =>
    page.evaluate(() => {
      const bubble = document.querySelector<HTMLElement>('.t-tooltip')
      return bubble ? { open: bubble.hasAttribute('data-open'), opacity: getComputedStyle(bubble).opacity, text: bubble.textContent } : null
    })
  const opacityOf = (page: Page, selector: string) =>
    page.evaluate((s) => getComputedStyle(document.querySelector(s)!).opacity, selector)
  const settles = (page: Page, selector: string, opacity: string) =>
    page.waitForFunction(([s, o]) => getComputedStyle(document.querySelector(s!)!).opacity === o, [selector, opacity], { timeout: 3000 })

  const LONG_SELECT = '.t-thread-list__row .t-thread-list__select'
  const LONG_TITLE = '.t-thread-list__row .t-thread-list__title'
  const LONG_ACT = '.t-thread-list__row .t-thread-list__row-act'

  it('keeps a row tooltip open while the row title slides to its end', async () => {
    const page = await open()
    await hover(page, LONG_SELECT)
    // The tooltip opens after 350 ms and the slide starts after 300 ms; well after both:
    await page.waitForFunction((s) => document.querySelector(s)!.scrollLeft > 20, LONG_TITLE, { timeout: 5000 })
    await page.waitForFunction(() => getComputedStyle(document.querySelector('.t-tooltip')!).opacity === '1', null, { timeout: 3000 })
    const shown = await bubbleOpacity(page)
    expect(shown?.open).toBe(true)
    expect(shown?.text).toMatch(/\S/)
    // Still open as the slide goes on.
    await page.waitForTimeout(400)
    expect((await bubbleOpacity(page))?.open).toBe(true)
    await page.close()
  }, 30_000)

  it('still closes a row tooltip when the page scrolls', async () => {
    const page = await open()
    await page.evaluate(() => { document.body.style.height = '3000px' })
    await hover(page, LONG_SELECT)
    await page.waitForFunction(() => document.querySelector('.t-tooltip')?.hasAttribute('data-open') === true, null, { timeout: 3000 })
    await page.evaluate(() => window.scrollBy(0, 2))
    await page.waitForFunction(() => document.querySelector('.t-tooltip')?.hasAttribute('data-open') === false, null, { timeout: 3000 })
    await page.close()
  }, 30_000)

  const rows = [
    { name: 'TThreadList', target: LONG_SELECT, action: LONG_ACT },
    { name: 'TSidebarNav', target: '.t-sidebar-nav__row .t-sidebar-nav__item', action: '.t-sidebar-nav__item-action' },
    { name: 'TListItem', target: '.t-list-item .t-list-item__main', action: '.t-list-item__actions' },
  ]
  for (const row of rows) {
    it(`${row.name}: hides the row actions once the pointer leaves a row it clicked`, async () => {
      const page = await open()
      await hover(page, row.target)
      await settles(page, row.action, '1')
      await page.locator(row.target).first().click()
      const elsewhere = await center(page, '.elsewhere')
      await page.mouse.move(elsewhere.x, elsewhere.y)
      // The click left focus in the row; that alone does not keep the actions.
      const focusInRow = await page.evaluate(
        ([target]) => {
          const row = document.querySelector(target!)!.closest('.t-thread-list__row, .t-sidebar-nav__row, .t-list-item')!
          return row.contains(document.activeElement)
        },
        [row.target],
      )
      expect(focusInRow).toBe(true)
      await settles(page, row.action, '0')
      if (row.name === 'TThreadList') {
        // No "..." takes the state icon's place either.
        expect(await page.evaluate(() => {
          const icon = document.querySelector('.t-thread-list__row .has-menu .t-thread-list__icon')
          return icon ? getComputedStyle(icon).opacity : '1'
        })).toBe('1')
      }
      await page.close()
    }, 30_000)

    it(`${row.name}: shows the row actions while the row holds keyboard focus`, async () => {
      const page = await open()
      const elsewhere = await center(page, '.elsewhere')
      await page.mouse.move(elsewhere.x, elsewhere.y)
      await page.locator(row.target).first().focus()
      // Focus from script after no input counts as keyboard focus only once a key was pressed.
      await page.keyboard.press('Shift')
      await page.locator(row.target).first().evaluate((el: HTMLElement) => { el.blur(); el.focus() })
      expect(await page.evaluate((s) => document.querySelector(s)!.matches(':focus-visible'), row.target)).toBe(true)
      await settles(page, row.action, '1')
      expect(await opacityOf(page, row.action)).toBe('1')
      await page.close()
    }, 30_000)
  }

  /* How many of the title's pixels are ink: a title the browser draws as an ellipsis on scrolled text is nearly blank. */
  const inkOf = async (page: Page, selector: string): Promise<number> => {
    const shot = (await page.locator(selector).first().screenshot()).toString('base64')
    return page.evaluate(async (data) => {
      const image = new Image()
      image.src = `data:image/png;base64,${data}`
      await image.decode()
      const canvas = document.createElement('canvas')
      canvas.width = image.width
      canvas.height = image.height
      const context = canvas.getContext('2d')!
      context.drawImage(image, 0, 0)
      const { data: pixels } = context.getImageData(0, 0, image.width, image.height)
      let ink = 0
      for (let i = 0; i < pixels.length; i += 4) if (pixels[i]! + pixels[i + 1]! + pixels[i + 2]! < 384) ink += 1
      return ink
    }, shot)
  }
  const HOST_TITLE = '.host-row__title'
  const revealState = (page: Page, selector: string) =>
    page.evaluate((s) => {
      const title = document.querySelector<HTMLElement>(s)!
      return { textOverflow: getComputedStyle(title).textOverflow, left: title.scrollLeft, range: title.scrollWidth - title.clientWidth }
    }, selector)

  it('draws a sliding title without the ellipsis the host\'s scoped style sets, mid-way and at the end', async () => {
    const page = await open()
    const atRest = await revealState(page, HOST_TITLE)
    expect(atRest.textOverflow).toBe('ellipsis')
    expect(atRest.range).toBeGreaterThan(60)
    const inkAtRest = await inkOf(page, HOST_TITLE)

    await hover(page, HOST_TITLE)
    await page.waitForFunction((s) => document.querySelector(s)!.scrollLeft > 20, HOST_TITLE, { timeout: 5000 })
    const midway = await revealState(page, HOST_TITLE)
    expect(midway.textOverflow).toBe('clip')
    expect(midway.left).toBeLessThan(midway.range)
    expect(await inkOf(page, HOST_TITLE)).toBeGreaterThan(inkAtRest * 0.6)

    // Leaving gives the host its ellipsis back.
    const elsewhere = await center(page, '.elsewhere')
    await page.mouse.move(elsewhere.x, elsewhere.y)
    const left = await revealState(page, HOST_TITLE)
    expect(left).toEqual({ ...atRest, left: 0 })
    await page.close()
  }, 30_000)

  it('keeps the slid-to-the-end title readable (reduced motion jumps straight there)', async () => {
    const context = await browser!.newContext({ viewport: { width: 900, height: 600 }, reducedMotion: 'reduce' })
    const page = await context.newPage()
    await page.goto(pageUrl)
    await page.waitForSelector(HOST_TITLE)
    const inkAtRest = await inkOf(page, HOST_TITLE)
    for (const selector of [HOST_TITLE, LONG_TITLE]) {
      await hover(page, selector)
      await page.waitForFunction((s) => {
        const title = document.querySelector(s)!
        return title.scrollLeft > 0 && title.scrollLeft >= title.scrollWidth - title.clientWidth - 1
      }, selector, { timeout: 5000 })
      expect((await revealState(page, selector)).textOverflow).toBe('clip')
    }
    await hover(page, HOST_TITLE)
    await page.waitForFunction((s) => document.querySelector(s)!.scrollLeft > 0, HOST_TITLE, { timeout: 5000 })
    expect(await inkOf(page, HOST_TITLE)).toBeGreaterThan(inkAtRest * 0.6)
    await context.close()
  }, 30_000)
})
