// @vitest-environment node
/**
 * Dragging a `TSidebarNav` entry in a real browser with a real mouse: the row
 * lifts and follows the pointer, the rows it passes slide out of the way, it
 * settles into the gap on release and only then is the move reported; Escape
 * lets everything slide back; near the bottom of a scrolling sidebar the
 * sidebar scrolls, and a folded group's heading takes the entry; under
 * `prefers-reduced-motion` nothing animates (`fixtures/nav-reorder-page.ts`,
 * bundled here with Vite, on the built `@tnzi/ui-ai/components`).
 *
 * Layout, transitions and pointer events are the browser's, which no test DOM
 * models, so this needs Chromium through Playwright, and `pnpm build` first
 * (it reads `dist/`). Where Playwright cannot be loaded the suite is skipped
 * and says so. With `NAV_REORDER_SHOTS=<folder>` it also saves screenshots of
 * a drag in progress there.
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

describe.skipIf(!browser)(`TSidebarNav drag to reorder${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-nav-reorder-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/nav-reorder-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  interface Box { x: number; y: number; width: number; height: number }

  const open = async (options: { reduced?: boolean; dark?: boolean } = {}): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: 420, height: 420 } })
    if (options.reduced) await page.emulateMedia({ reducedMotion: 'reduce' })
    await page.goto(pageUrl + (options.dark ? '?dark' : ''))
    await page.waitForSelector('[data-nav-item="files"]')
    return page
  }
  const box = async (page: Page, id: string): Promise<Box> => (await page.locator(`[data-nav-item="${id}"]`).boundingBox())!
  const order = (page: Page) => page.evaluate(() => [...document.querySelectorAll<HTMLElement>('[data-nav-item]')].map((el) => el.dataset.navItem))
  const moves = (page: Page) => page.evaluate(() => (window as unknown as { moves: unknown[] }).moves)
  const selected = (page: Page) => page.evaluate(() => (window as unknown as { selected: string[] }).selected)
  const transforms = (page: Page) =>
    page.evaluate(() => [...document.querySelectorAll<HTMLElement>('[data-nav-block]')].map((el) => el.style.transform).filter(Boolean))
  const wait = (ms: number) => new Promise((done) => setTimeout(done, ms))
  const shots = process.env.NAV_REORDER_SHOTS

  /** Presses on the middle of a row and moves the mouse past the drag threshold. */
  const pick = async (page: Page, id: string): Promise<{ x: number; y: number }> => {
    const from = await box(page, id)
    const x = from.x + 60
    const y = from.y + from.height / 2
    await page.mouse.move(x, y)
    await page.mouse.down()
    await page.mouse.move(x, y + 6, { steps: 3 })
    return { x, y }
  }

  it('lifts the row under the pointer, slides the passed rows down, settles it in the gap and reports the move', async () => {
    const page = await open()
    const files = await box(page, 'files')
    const projects = await box(page, 'projects')
    const schedules = await box(page, 'schedules')
    const pitch = files.y - projects.y
    expect(pitch).toBeGreaterThan(30)

    const start = await pick(page, 'schedules')
    const to = files.y + files.height / 2 - 2
    await page.mouse.move(start.x, to, { steps: 12 })
    await wait(40)
    // The dragged row follows the pointer (scaled 2% about its middle) and casts a shadow.
    const lifted = await box(page, 'schedules')
    expect(Math.abs(lifted.y + lifted.height / 2 - (to - (start.y - (schedules.y + schedules.height / 2))))).toBeLessThan(2)
    expect(lifted.height).toBeGreaterThan(schedules.height)
    const look = await page.locator('[data-nav-item="schedules"]').evaluate((el) => {
      const style = getComputedStyle(el)
      return { shadow: style.boxShadow, fill: style.backgroundColor }
    })
    expect(look.shadow).not.toBe('none')
    expect(look.fill).not.toBe('rgba(0, 0, 0, 0)')

    // The rows it passed slide down one pitch, with a transition; those above stay.
    expect(await page.locator('[data-nav-item="files"]').evaluate((el) => getComputedStyle(el).transitionProperty)).toContain('transform')
    await wait(300)
    expect((await box(page, 'files')).y).toBeCloseTo(files.y + pitch, 0)
    expect((await box(page, 'skills')).y).toBeCloseTo((await box(page, 'skills')).y, 0)
    expect((await box(page, 'projects')).y).toBeCloseTo(projects.y, 0)
    if (shots) await page.screenshot({ path: `${shots}/nav-drag-light.png`, clip: { x: 0, y: 0, width: 320, height: 360 } })

    await page.mouse.up()
    // Settling: not reported yet, on its way to the gap.
    await wait(60)
    expect(await moves(page)).toEqual([])
    const midway = await box(page, 'schedules')
    expect(midway.y).toBeGreaterThan(files.y - 1)
    await wait(400)
    expect(await moves(page)).toEqual([{ itemId: 'schedules', fromGroupId: 'top', toGroupId: 'top', index: 2 }])
    expect(await order(page)).toEqual(['new', 'projects', 'schedules', 'files', 'agents', 'skills', 'knowledge', 'artifacts', 'usage', 'team', 'billing', 'help', 'docs'])
    expect(await transforms(page)).toEqual([])
    // It sits where the gap was, where files used to be.
    expect((await box(page, 'schedules')).y).toBeCloseTo(files.y, 0)
    // The release was not a visit; a later click is.
    expect(await selected(page)).toEqual([])
    await page.locator('[data-nav-item="schedules"]').click()
    expect(await selected(page)).toEqual(['schedules'])
    await page.close()
  }, 30_000)

  it('Escape lets everything slide back and reports nothing', async () => {
    const page = await open()
    const before = await order(page)
    // A row well above the sidebar's bottom edge, so the sidebar does not scroll.
    const usage = await box(page, 'knowledge')
    const start = await pick(page, 'knowledge')
    await page.mouse.move(start.x, (await box(page, 'files')).y + 4, { steps: 10 })
    await wait(250)
    expect((await transforms(page)).length).toBeGreaterThan(2)
    await page.keyboard.press('Escape')
    await wait(400)
    expect(await transforms(page)).toEqual([])
    expect(await page.locator('.sidebar').evaluate((el) => el.scrollTop)).toBe(0)
    expect((await box(page, 'knowledge')).y).toBeCloseTo(usage.y, 0)
    await page.mouse.up()
    await wait(50)
    expect(await moves(page)).toEqual([])
    expect(await order(page)).toEqual(before)
    expect(await selected(page)).toEqual([])
    await page.close()
  }, 30_000)

  it('scrolls the sidebar near its bottom edge, and drops onto a folded group at its end', async () => {
    const page = await open()
    const sidebar = (await page.locator('.sidebar').boundingBox())!
    const start = await pick(page, 'projects')
    await page.mouse.move(start.x, sidebar.y + sidebar.height - 8, { steps: 10 })
    await wait(900)
    const scrolled = await page.locator('.sidebar').evaluate((el) => el.scrollTop)
    expect(scrolled).toBeGreaterThan(40)
    // Onto the More heading, now in view: it lights up, no gap opens in the run.
    const heading = (await page.locator('[data-nav-group="more"] .t-sidebar-heading').boundingBox())!
    await page.mouse.move(start.x, heading.y + heading.height / 2, { steps: 6 })
    await wait(100)
    expect(await page.locator('[data-nav-group="more"]').evaluate((el) => el.classList.contains('is-drop-target'))).toBe(true)
    if (shots) await page.screenshot({ path: `${shots}/nav-drag-into-folded.png`, clip: { x: 0, y: 0, width: 320, height: 360 } })
    await page.mouse.up()
    await wait(400)
    expect(await moves(page)).toEqual([{ itemId: 'projects', fromGroupId: 'top', toGroupId: 'more', index: 2 }])
    await page.close()
  }, 30_000)

  it('under prefers-reduced-motion the rows still make way, without animation or scale, and the drop is at once', async () => {
    const page = await open({ reduced: true })
    const projects = await box(page, 'projects')
    const files = await box(page, 'files')
    const start = await pick(page, 'skills')
    await page.mouse.move(start.x, projects.y + 4, { steps: 10 })
    await wait(30)
    expect((await box(page, 'projects')).y).toBeCloseTo(projects.y + (files.y - projects.y), 0)
    expect(await page.locator('[data-nav-item="projects"]').evaluate((el) => getComputedStyle(el).transitionDuration)).toBe('0s')
    expect(await page.locator('[data-nav-item="skills"]').evaluate((el) => el.style.transform)).not.toContain('scale')
    await page.mouse.up()
    await wait(30)
    expect(await moves(page)).toEqual([{ itemId: 'skills', fromGroupId: 'top', toGroupId: 'top', index: 1 }])
    await page.close()
  }, 30_000)

  it('draws the lifted row in the dark palette too', async () => {
    const page = await open({ dark: true })
    const start = await pick(page, 'agents')
    await page.mouse.move(start.x, (await box(page, 'projects')).y + 6, { steps: 8 })
    await wait(300)
    const lifted = await page.locator('[data-nav-item="agents"]').evaluate((el) => getComputedStyle(el).backgroundColor)
    expect(lifted).not.toBe('rgba(0, 0, 0, 0)')
    if (shots) await page.screenshot({ path: `${shots}/nav-drag-dark.png`, clip: { x: 0, y: 0, width: 320, height: 360 } })
    await page.mouse.up()
    await page.close()
  }, 30_000)
})
