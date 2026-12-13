// @vitest-environment node
/**
 * The content-page pieces in a real browser (`fixtures/form-pieces-page.ts`, bundled here with
 * Vite, on the built `@tnzi/ui-ai/controls`):
 * - `TCarousel`: hidden slides cannot take focus, Left / Right / Home / End move it and stop at
 *   the ends, a sideways swipe moves it while a vertical one scrolls the page and leaves it,
 *   and no slide animation under reduced motion;
 * - `TTagInput`: Enter, a comma, Backspace, a paste of several, and a refusal at `max`;
 * - `TInputNumber`: the keys, typed text bounded on leaving, the plus button off at the max;
 * - `TSwatchPicker`: one tab stop, the arrows moving the choice and the focus;
 * - `TSlider`: the arrows, Page and Home / End step on its stops, a drag lands on a stop, `change` once let go, and
 *   the field's label names it;
 * - `TImage` through an image cache: the loader's Authorization header is what the server
 *   needs, pictures far down load only when scrolled near, a refused one shows its error
 *   state, and `clear()` takes them all down.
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
type Page = Awaited<ReturnType<NonNullable<typeof browser>['newPage']>>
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
</head><body style="margin:0"><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

const SVG = '<svg xmlns="http://www.w3.org/2000/svg" width="160" height="90"><rect width="160" height="90" fill="#12a594"/></svg>'

let server: Server | null = null
let pageUrl = ''
let outDir = ''
/** Picture requests the server saw, with whether they carried the header. */
const imageRequests: { url: string; authorized: boolean }[] = []

const state = (page: Page) => page.evaluate(() => JSON.parse(JSON.stringify((window as unknown as { __state: unknown }).__state)))

describe.skipIf(!browser)(`content-page pieces in a browser${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-form-pieces-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/form-pieces-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const files: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/page.js': { body: readFileSync(join(outDir, 'page.js'), 'utf8'), type: 'text/javascript' },
      '/controls.css': { body: readFileSync(resolve(pkgRoot, 'dist/controls.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const path = (req.url ?? '/').split('?')[0]!
      if (path.startsWith('/img/')) {
        const authorized = req.headers.authorization === 'Bearer test-token'
        imageRequests.push({ url: path, authorized })
        if (!authorized || path.includes('denied')) {
          res.writeHead(authorized ? 403 : 401).end()
          return
        }
        res.writeHead(200, { 'content-type': 'image/svg+xml' })
        res.end(SVG)
        return
      }
      const file = files[path]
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

  async function open(options: Parameters<NonNullable<typeof browser>['newContext']>[0] = {}) {
    const context = await browser!.newContext({ viewport: { width: 900, height: 700 }, ...options })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('[data-carousel]')
    return { context, page, errors }
  }

  /* Where slide `n` sits against the viewport, once the slide has settled. */
  async function slideOffset(page: Page, n: number): Promise<number> {
    await page.waitForTimeout(450)
    return page.evaluate((i) => {
      const viewport = document.querySelector('.t-carousel__viewport')!.getBoundingClientRect()
      return Math.round(document.querySelectorAll('[data-carousel-slide]')[i]!.getBoundingClientRect().left - viewport.left)
    }, n)
  }

  it('carousel: hidden slides take no focus, the keys move and stop at the ends', async () => {
    const { context, page, errors } = await open()
    // A slide not shown cannot be focused, by script or by Tab.
    const hiddenFocus = await page.evaluate(() => {
      const link = document.querySelectorAll<HTMLElement>('[data-carousel-slide] a')[1]!
      link.focus()
      return document.activeElement === link
    })
    expect(hiddenFocus).toBe(false)
    await page.locator('.slide-link').first().focus()
    const tabbed: string[] = []
    for (let i = 0; i < 4; i++) {
      await page.keyboard.press('Tab')
      tabbed.push(await page.evaluate(() => document.activeElement?.textContent?.trim() || document.activeElement?.getAttribute('aria-label') || ''))
    }
    expect(tabbed).toEqual(['Previous slide', 'Next slide', 'Slide 1', 'Slide 2'])
    expect(tabbed).not.toContain('Second story')

    await page.locator('.slide-link').first().focus()
    await page.keyboard.press('ArrowRight')
    expect((await state(page)).index).toBe(1)
    // Focus left the slide now hidden for the one shown, not for the page.
    expect(await page.evaluate(() => document.activeElement?.getAttribute('aria-label'))).toBe('2 of 3')
    expect(await slideOffset(page, 1)).toBe(0)
    await page.keyboard.press('End')
    await page.keyboard.press('ArrowRight')
    expect((await state(page)).index).toBe(2)
    await page.keyboard.press('Home')
    await page.keyboard.press('ArrowLeft')
    expect((await state(page)).index).toBe(0)
    expect(await slideOffset(page, 0)).toBe(0)
    // The next button at the end stays focusable and does nothing.
    await page.click('[data-carousel-dot] >> nth=2')
    await page.focus('[data-carousel-next]')
    await page.keyboard.press('Enter')
    expect((await state(page)).index).toBe(2)
    expect(await page.evaluate(() => document.activeElement?.hasAttribute('data-carousel-next'))).toBe(true)
    expect(errors).toEqual([])
    await context.close()
  })

  it('carousel: a sideways swipe moves it, a vertical one scrolls the page and leaves it', async () => {
    const { context, page, errors } = await open({ viewport: { width: 390, height: 700 }, hasTouch: true, isMobile: true })
    const cdp = await context.newCDPSession(page)
    const box = (await page.locator('.t-carousel__viewport').boundingBox())!
    const y = box.y + box.height / 2
    async function drag(from: { x: number; y: number }, to: { x: number; y: number }) {
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [from] })
      for (let step = 1; step <= 10; step++) {
        const point = { x: from.x + ((to.x - from.x) * step) / 10, y: from.y + ((to.y - from.y) * step) / 10 }
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [point] })
        await page.waitForTimeout(16)
      }
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
      await page.waitForTimeout(450)
    }
    await drag({ x: box.x + box.width - 30, y }, { x: box.x + 40, y })
    expect((await state(page)).index).toBe(1)
    // A swipe that ends on the slide's link does not follow it.
    const link = (await page.locator('[data-carousel-slide][data-active] .slide-link').boundingBox())!
    await drag({ x: link.x + link.width / 2 + 40, y: link.y + link.height / 2 }, { x: link.x + link.width / 2 - 60, y: link.y + link.height / 2 })
    expect(await page.evaluate(() => location.hash)).toBe('')
    await page.click('[data-carousel-dot] >> nth=1')
    // Past the first slide's start: it springs back.
    await drag({ x: box.x + 40, y }, { x: box.x + box.width - 30, y })
    expect((await state(page)).index).toBe(0)
    await drag({ x: box.x + 40, y }, { x: box.x + box.width - 30, y })
    expect((await state(page)).index).toBe(0)
    // Up the page: the page scrolls, the slide stays.
    const before = await page.evaluate(() => window.scrollY)
    await drag({ x: box.x + box.width / 2, y: y + 60 }, { x: box.x + box.width / 2 + 10, y: y - 120 })
    expect(await page.evaluate(() => window.scrollY)).toBeGreaterThan(before + 50)
    expect((await state(page)).index).toBe(0)
    expect(errors).toEqual([])
    await context.close()
  })

  it('carousel: no slide animation under reduced motion', async () => {
    const { context, page } = await open({ reducedMotion: 'reduce' })
    expect(await page.evaluate(() => getComputedStyle(document.querySelector('.t-carousel__track')!).transitionDuration)).toBe('0s')
    await page.click('[data-carousel-next]')
    // Settled at once, no waiting.
    const offset = await page.evaluate(() => {
      const viewport = document.querySelector('.t-carousel__viewport')!.getBoundingClientRect()
      return Math.round(document.querySelectorAll('[data-carousel-slide]')[1]!.getBoundingClientRect().left - viewport.left)
    })
    expect(offset).toBe(0)
    await context.close()
  })

  it('tag input: Enter, comma, Backspace, a paste of several, and a refusal at max', async () => {
    const { context, page, errors } = await open()
    const field = page.locator('.tags input')
    await field.click()
    await page.keyboard.type('go')
    await page.keyboard.press('Enter')
    await page.keyboard.type('zig,')
    expect((await state(page)).tags).toEqual(['rust', 'go', 'zig'])
    await page.keyboard.press('Backspace')
    expect((await state(page)).tags).toEqual(['rust', 'go'])
    await field.evaluate((input) => {
      const data = new DataTransfer()
      data.setData('text/plain', 'c, d\ne')
      input.dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }))
    })
    await page.waitForTimeout(50)
    expect((await state(page)).tags).toEqual(['rust', 'go', 'c', 'd'])
    expect(await page.locator('[data-tag-message]').textContent()).toBe('Up to 4 items')
    // The box grew no wider than the field, and the input still has room on its row.
    const widths = await page.evaluate(() => ({
      box: document.querySelector('.t-tag-input__box')!.getBoundingClientRect().width,
      field: document.querySelector('.t-field')!.getBoundingClientRect().width,
    }))
    expect(widths.box).toBeLessThanOrEqual(widths.field + 0.5)
    expect(errors).toEqual([])
    await context.close()
  })

  it('number: keys step, typed text is bounded on leaving, plus is off at the max', async () => {
    const { context, page } = await open()
    const field = page.locator('.count input')
    await field.focus()
    await page.keyboard.press('ArrowUp')
    expect((await state(page)).count).toBe(6)
    await field.fill('42')
    await page.keyboard.press('Tab')
    expect((await state(page)).count).toBe(10)
    expect(await page.locator('.count [data-step-up]').isDisabled()).toBe(true)
    await page.locator('.count [data-step-down]').click()
    expect((await state(page)).count).toBe(9)
    await context.close()
  })

  it('slider: keys step on its stops, a drag lands on a stop, change comes once let go, the label names it', async () => {
    const { context, page, errors } = await open()
    const slider = page.locator('.level input')
    expect(await page.getByLabel('Level').evaluate((el) => el.classList.contains('t-slider__input'))).toBe(true)
    await slider.focus()
    await page.keyboard.press('ArrowRight')
    expect((await state(page)).level).toBe(45)
    await page.keyboard.press('End')
    expect((await state(page)).level).toBe(100)
    await page.keyboard.press('Home')
    expect((await state(page)).level).toBe(0)
    expect(await slider.getAttribute('aria-valuetext')).toBe('0%')
    expect(await page.locator('.level .t-slider__value').textContent()).toBe('0%')

    const box = (await slider.boundingBox())!
    await page.mouse.move(box.x + 2, box.y + box.height / 2)
    await page.mouse.down()
    await page.mouse.move(box.x + box.width * 0.62, box.y + box.height / 2, { steps: 5 })
    await page.mouse.up()
    const dragged = (await state(page)).level as number
    expect(dragged % 5).toBe(0)
    expect(dragged).toBeGreaterThanOrEqual(55)
    expect(dragged).toBeLessThanOrEqual(65)
    expect((await state(page)).levelChanges.at(-1)).toBe(dragged)
    /* The filled part of the track ends under the thumb. */
    expect(await page.locator('.level').evaluate((el) => (el as HTMLElement).style.getPropertyValue('--_slider-fill'))).toBe(`${dragged}%`)
    expect(errors).toEqual([])
    await context.close()
  })

  it('swatches: one tab stop, the arrows move the choice and the focus', async () => {
    const { context, page } = await open()
    await page.locator('.count input').focus()
    await page.keyboard.press('Tab')
    expect(await page.evaluate(() => document.activeElement?.getAttribute('aria-label'))).toBe('Teal')
    await page.keyboard.press('ArrowRight')
    expect((await state(page)).colour).toBe('gold')
    expect(await page.evaluate(() => document.activeElement?.getAttribute('aria-label'))).toBe('Gold')
    await page.keyboard.press('Tab')
    expect(await page.evaluate(() => document.activeElement?.closest('[role="radiogroup"]'))).toBeNull()
    await context.close()
  })

  it('images: loaded with the header, the far ones only near the viewport, a refusal shown, all gone on clear', async () => {
    imageRequests.length = 0
    const { context, page, errors } = await open()
    await page.waitForSelector('.slide [data-image][data-state="loaded"]')
    await page.waitForSelector('.denied[data-state="error"]')
    expect(imageRequests.every((r) => r.authorized)).toBe(true)
    let loads: string[] = (await state(page)).loads
    expect(loads).toContain('/img/1.svg')
    expect(loads).not.toContain('/img/2.svg')
    await page.locator('.far').scrollIntoViewIfNeeded()
    await page.waitForFunction(() => document.querySelectorAll('.far [data-state="loaded"]').length === 4)
    loads = (await state(page)).loads
    expect(loads.filter((l) => l === '/img/1.svg')).toHaveLength(1)
    expect(await page.evaluate(() => (document.querySelector('.far img') as HTMLImageElement).src.startsWith('blob:'))).toBe(true)
    await page.evaluate(() => (window as unknown as { __cache: { clear(): void } }).__cache.clear())
    await page.waitForFunction(() => document.querySelectorAll('[data-image] img').length === 0)
    expect(errors).toEqual([])
    await context.close()
  })
})
