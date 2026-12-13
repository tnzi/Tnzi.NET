// @vitest-environment node
/**
 * `TChatApp`'s top bar above a main `TContentPage`, in a real browser (`fixtures/topbar-scroll-page.ts`):
 * - desktop: the bar scrolls away with the page, and past its height the page's toolbar row is at
 *   the very top of the content column with the bar out of sight; back at the top both are where
 *   they were. Nothing moves but the scroll, and the scroll position stays where it was put;
 * - phone: the same on the way down; a scroll up brings the bar back over the page with the
 *   toolbar under it, and a bar left half shown settles;
 * - Tab into the bar shows it; reduced motion settles without a transition;
 * - the conversation, a page that is not a content page and a dialog content page keep the bar.
 *
 * Layout and sticky positioning are what is checked, which no test DOM models, so this needs
 * Chromium through Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright cannot
 * be loaded (or has no browser) the suite is skipped and says so.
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

let server: Server | null = null
let pageUrl = ''
let outDir = ''

interface Snapshot {
  scrollTop: number
  barTop: number
  barBottom: number
  /** The bar's action can be hit where it is drawn (nothing covers it, it is on screen). */
  actionHit: boolean
  toolbarTop: number
  columnTop: number
  firstRowTop: number
  stuck: boolean
}

const DESKTOP = { width: 1280, height: 800 }
const PHONE = { width: 390, height: 760 }

describe.skipIf(!browser)(`TChatApp top bar over a content page${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-topbar-scroll-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/topbar-scroll-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  async function open(viewport: { width: number; height: number }, view = 'projects', phone = false): Promise<{ page: Page; errors: string[] }> {
    const page = await browser!.newPage({ viewport, hasTouch: phone, isMobile: phone })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(`${pageUrl}?view=${view}`)
    await page.waitForSelector('.t-chat-app__topbar')
    await page.waitForTimeout(150)
    return { page, errors }
  }

  const snapshot = (page: Page, scroller = '.t-chat-app__view:not([style*="display: none"])') =>
    page.evaluate((selector): Snapshot => {
      const el = document.querySelector<HTMLElement>(selector)!
      const bar = document.querySelector('.t-chat-app__topbar')!.getBoundingClientRect()
      const action = document.querySelector('.fixture-topbar-action')!
      const a = action.getBoundingClientRect()
      const hit = a.bottom > 0 ? document.elementFromPoint(a.left + a.width / 2, a.top + a.height / 2) : null
      const column = document.querySelector('.t-chat-app__main')!.getBoundingClientRect()
      const toolbar = document.querySelector('.t-content-page__toolbar')?.getBoundingClientRect()
      const row = document.querySelector('.fixture-row, .fixture-pane-row, .fixture-canvas')?.getBoundingClientRect()
      return {
        scrollTop: el.scrollTop,
        barTop: bar.top,
        barBottom: bar.bottom,
        actionHit: Boolean(hit && action.contains(hit)),
        toolbarTop: toolbar?.top ?? NaN,
        columnTop: column.top,
        firstRowTop: row?.top ?? NaN,
        stuck: Boolean(document.querySelector('.t-content-page__head.is-stuck')),
      }
    }, scroller)

  const scrollTo = async (page: Page, top: number, selector = '.t-chat-app__view:not([style*="display: none"])') => {
    await page.evaluate(([s, t]) => (document.querySelector<HTMLElement>(s as string)!.scrollTop = t as number), [selector, top])
    await page.waitForTimeout(250)
  }

  it('desktop: the bar scrolls away and the toolbar row pins to the very top; at the top both are back', async () => {
    const { page, errors } = await open(DESKTOP)
    const rest = await snapshot(page)
    expect(rest.barTop).toBe(rest.columnTop)
    expect(rest.actionHit).toBe(true)
    expect(rest.toolbarTop).toBeGreaterThanOrEqual(rest.barBottom)
    expect(rest.stuck).toBe(false)
    const barHeight = rest.barBottom - rest.barTop

    // Part of the way: everything moves with the scroll and nothing else.
    await page.mouse.move(800, 400)
    await page.mouse.wheel(0, 30)
    await page.waitForTimeout(250)
    const part = await snapshot(page)
    expect(part.scrollTop).toBe(30)
    expect(part.barTop).toBeCloseTo(rest.barTop - 30, 0)
    expect(part.toolbarTop).toBeCloseTo(rest.toolbarTop - 30, 0)
    expect(part.firstRowTop).toBeCloseTo(rest.firstRowTop - 30, 0)

    // Past the bar's height: the toolbar row is at the top of the column, the bar out of sight.
    await scrollTo(page, barHeight + 300)
    const down = await snapshot(page)
    expect(down.scrollTop).toBe(barHeight + 300)
    expect(Math.abs(down.toolbarTop - down.columnTop)).toBeLessThan(0.5)
    expect(down.barBottom).toBeLessThanOrEqual(down.columnTop + 0.5)
    expect(down.actionHit).toBe(false)
    expect(down.stuck).toBe(true)
    expect(down.firstRowTop).toBeCloseTo(rest.firstRowTop - (barHeight + 300), 0)

    // Tab into the bar: it shows whole, the stuck toolbar under it.
    await page.focus('.fixture-topbar-action')
    await page.waitForTimeout(300)
    const focused = await snapshot(page)
    expect(focused.barTop).toBe(focused.columnTop)
    expect(focused.actionHit).toBe(true)
    expect(focused.toolbarTop).toBeGreaterThanOrEqual(focused.barBottom - 0.5)
    expect(focused.scrollTop).toBe(barHeight + 300)
    await page.evaluate(() => (document.activeElement as HTMLElement | null)?.blur())

    // Back at the top: as it was.
    await scrollTo(page, 0)
    const back = await snapshot(page)
    expect(back.barTop).toBe(rest.barTop)
    expect(back.toolbarTop).toBeCloseTo(rest.toolbarTop, 1)
    expect(back.firstRowTop).toBeCloseTo(rest.firstRowTop, 1)
    expect(back.actionHit).toBe(true)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('desktop: the selection bar still shows at the bottom while the toolbar is pinned', async () => {
    const { page, errors } = await open(DESKTOP)
    await scrollTo(page, 600)
    await page.evaluate(() => (window as unknown as { shell: { select: (n: number) => void } }).shell.select(2))
    await page.waitForSelector('[data-selection-bar]')
    await page.waitForTimeout(300)
    const bar = await page.evaluate(() => {
      const r = document.querySelector('[data-selection-bar]')!.getBoundingClientRect()
      return { top: r.top, bottom: r.bottom, height: innerHeight }
    })
    expect(bar.bottom).toBeLessThanOrEqual(bar.height)
    expect(bar.top).toBeGreaterThan(bar.height / 2)
    expect((await snapshot(page)).toolbarTop).toBeCloseTo(0, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('phone: down hides the bar and pins the toolbar; up brings the bar back over it, and a half shown bar settles', async () => {
    const { page, errors } = await open(PHONE, 'projects', true)
    const rest = await snapshot(page)
    expect(rest.actionHit).toBe(true)
    const barHeight = rest.barBottom - rest.barTop
    const menuHit = () =>
      page.evaluate(() => {
        const button = document.querySelector('.t-chat-app__topbar-toggle')
        if (!button) return false
        const r = button.getBoundingClientRect()
        const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2)
        return r.bottom > 0 && Boolean(hit && button.contains(hit))
      })
    expect(await menuHit()).toBe(true)

    await scrollTo(page, 600)
    const down = await snapshot(page)
    expect(Math.abs(down.toolbarTop - down.columnTop)).toBeLessThan(0.5)
    expect(down.barBottom).toBeLessThanOrEqual(0.5)
    expect(await menuHit()).toBe(false)

    // A small scroll up: a sliver of the bar, which settles back out of sight.
    await scrollTo(page, 590)
    await page.waitForTimeout(250)
    const sliver = await snapshot(page)
    expect(sliver.barBottom).toBeLessThanOrEqual(0.5)

    // A real scroll up: the bar comes back whole, the toolbar under it; the list is not moved.
    await scrollTo(page, 540)
    await page.waitForTimeout(300)
    const up = await snapshot(page)
    expect(up.scrollTop).toBe(540)
    expect(up.barTop).toBeCloseTo(0, 0)
    expect(up.barBottom).toBeCloseTo(barHeight, 0)
    expect(up.toolbarTop).toBeGreaterThanOrEqual(up.barBottom - 0.5)
    expect(up.toolbarTop).toBeLessThan(up.barBottom + 8)
    expect(up.firstRowTop).toBeCloseTo(rest.firstRowTop - 540, 0)
    expect(up.actionHit).toBe(true)
    expect(await menuHit()).toBe(true)

    // Down again: gone again.
    await scrollTo(page, 700)
    await page.waitForTimeout(300)
    expect((await snapshot(page)).barBottom).toBeLessThanOrEqual(0.5)

    await scrollTo(page, 0)
    const back = await snapshot(page)
    expect(back.barTop).toBe(rest.barTop)
    expect(back.toolbarTop).toBeCloseTo(rest.toolbarTop, 1)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('phone with reduced motion: the bar settles without a transition', async () => {
    const page = await browser!.newPage({ viewport: PHONE, hasTouch: true, isMobile: true, reducedMotion: 'reduce' })
    await page.goto(`${pageUrl}?view=projects`)
    await page.waitForSelector('.fixture-row')
    await page.waitForTimeout(150)
    await scrollTo(page, 600)
    await scrollTo(page, 560)
    await page.waitForTimeout(300)
    const durations = await page.evaluate(() => ({
      bar: getComputedStyle(document.querySelector('.t-chat-app__topbar')!).transitionDuration,
      head: getComputedStyle(document.querySelector('.t-content-page__head')!).transitionDuration,
    }))
    expect(durations.bar.split(',').every((d) => parseFloat(d) === 0)).toBe(true)
    expect(durations.head.split(',').every((d) => parseFloat(d) === 0)).toBe(true)
    expect((await snapshot(page)).barTop).toBeCloseTo(0, 0)
    await page.close()
  }, 30_000)

  for (const [name, viewport, phone] of [['desktop', DESKTOP, false], ['phone', PHONE, true]] as const) {
    it(`${name}: the conversation keeps its top bar while scrolling`, async () => {
      const { page, errors } = await open(viewport, 'chat', phone)
      await page.waitForSelector('.t-chat-app__thread')
      const thread = '.t-chat-app__thread'
      await scrollTo(page, 0, thread)
      const rest = await snapshot(page, thread)
      await scrollTo(page, 400, thread)
      const down = await snapshot(page, thread)
      expect(down.scrollTop).toBeGreaterThan(0)
      expect(down.barTop).toBe(rest.barTop)
      expect(down.actionHit).toBe(true)
      expect(await page.evaluate(() => document.querySelector('.t-chat-app__main--topbar-scrolls') === null)).toBe(true)
      expect(errors).toEqual([])
      await page.close()
    }, 30_000)
  }

  for (const view of ['canvas', 'pane']) {
    it(`desktop: a ${view === 'canvas' ? 'page that is not a content page' : 'dialog content page'} keeps the top bar`, async () => {
      const { page, errors } = await open(DESKTOP, view)
      const rest = await snapshot(page)
      await scrollTo(page, 500)
      const down = await snapshot(page)
      expect(down.scrollTop).toBe(500)
      expect(down.barTop).toBe(rest.barTop)
      expect(down.actionHit).toBe(true)
      expect(down.firstRowTop).toBeGreaterThanOrEqual(-500 + rest.barBottom - 1)
      expect(await page.evaluate(() => document.querySelector('.t-chat-app__main--topbar-scrolls') === null)).toBe(true)
      expect(errors).toEqual([])
      await page.close()
    }, 30_000)
  }

  it('desktop: moving from a content page to another page and back keeps each in place', async () => {
    const { page, errors } = await open(DESKTOP)
    const rest = await snapshot(page)
    await page.evaluate(() => (window as unknown as { shell: { show: (v: string) => void } }).shell.show('canvas'))
    await page.waitForTimeout(250)
    const canvas = await snapshot(page)
    expect(canvas.firstRowTop).toBeCloseTo(rest.barBottom, 0)
    await page.evaluate(() => (window as unknown as { shell: { show: (v: string) => void } }).shell.show('projects'))
    await page.waitForSelector('.fixture-row')
    await page.waitForTimeout(250)
    const again = await snapshot(page)
    expect(again.toolbarTop).toBeCloseTo(rest.toolbarTop, 1)
    expect(again.barTop).toBe(rest.barTop)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)
})
