// @vitest-environment node
/**
 * TChatApp folding the top run's last entries into More while the sidebar is
 * short (`navAutoFoldRecentRows`), in a real browser: folded before the first
 * paint at a short window, given back in order as the window grows and folded
 * again as it shrinks, nothing emitted for any of it, More summing up the
 * badge of what folded into it, and an auto-folded entry dragged out of More
 * staying where it was dropped (`fixtures/nav-auto-fold-page.ts`, bundled here
 * with Vite, on the built `@tnzi/ui-ai/chat`).
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`);
 * where Playwright cannot be loaded the suite is skipped and says so. With
 * `NAV_AUTO_FOLD_SHOTS=<folder>` it also saves screenshots there.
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

describe.skipIf(!browser)(`TChatApp nav auto-fold${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-nav-auto-fold-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/nav-auto-fold-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  const SHORT = { width: 1280, height: 520 }
  const open = async (height = SHORT.height): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: SHORT.width, height } })
    await page.goto(pageUrl)
    await page.waitForSelector('[data-nav-item="files"]')
    await page.waitForFunction(() => (window as unknown as { firstFrame: unknown }).firstFrame !== null)
    return page
  }
  const itemsOf = (page: Page, id: string) =>
    page.evaluate((g) => [...document.querySelectorAll<HTMLElement>(`.t-collapsible-sidebar__nav [data-nav-group="${g}"] [data-nav-item]`)].map((el) => el.dataset.navItem), id)
  const events = (page: Page) => page.evaluate(() => (window as unknown as { events: unknown[] }).events)
  const frame = (page: Page) => page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))))
  /** The room the recents list has for rows below its heading (and the space above it), in rows. */
  const recentRows = (page: Page) =>
    page.evaluate(() => {
      const scroller = document.querySelector<HTMLElement>('.t-collapsible-sidebar__content')!
      const head = scroller.querySelector<HTMLElement>('.t-sidebar-section__head')!
      const row = document.querySelector<HTMLElement>('.t-collapsible-sidebar__nav [data-nav-item]')!
      const style = getComputedStyle(scroller)
      const box = head.getBoundingClientRect()
      // The space above the heading (its section's top padding) is not room for rows either.
      const lead = box.top - scroller.getBoundingClientRect().top - scroller.clientTop - parseFloat(style.paddingTop)
      const room = scroller.clientHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) - lead - box.height
      return room / (row.getBoundingClientRect().height + 1)
    })
  const shots = process.env.NAV_AUTO_FOLD_SHOTS
  const ALL = ['projects', 'files', 'agents', 'skills', 'schedules', 'knowledge', 'usage', 'inbox']

  it('folds the last entries into More before the first paint, keeping three recent rows', async () => {
    const page = await open()
    const more = await itemsOf(page, '__more')
    expect(more.length).toBeGreaterThan(0)
    expect(more.length).toBeLessThan(ALL.length)
    // The last ones, in order, and what the first frame showed: no flash of the unfolded nav.
    expect([...(await itemsOf(page, '__primary')), ...more].filter((id) => id !== '__new-chat')).toEqual(ALL)
    expect(await page.evaluate(() => (window as unknown as { firstFrame: string[] }).firstFrame)).toEqual(more)
    expect(await recentRows(page)).toBeGreaterThanOrEqual(3)
    // One entry fewer folded would leave less than three rows.
    expect(await recentRows(page)).toBeLessThan(4.05)
    // More, folded, sums up the badge of the Inbox folded into it.
    expect(await page.locator('[data-nav-group="__more"] [data-group-badge]').textContent()).toContain('4')
    expect(await events(page)).toEqual([])
    if (shots) await page.screenshot({ path: `${shots}/nav-auto-fold-short.png`, clip: { x: 0, y: 0, width: 320, height: SHORT.height } })
    await page.close()
  }, 30_000)

  it('gives the entries back in order as the window grows, and folds them again as it shrinks', async () => {
    const page = await open()
    const folded = await itemsOf(page, '__more')
    await page.setViewportSize({ width: SHORT.width, height: 1000 })
    await frame(page)
    expect(await itemsOf(page, '__more')).toEqual([])
    expect((await itemsOf(page, '__primary')).filter((id) => id !== '__new-chat')).toEqual(ALL)
    await page.setViewportSize(SHORT)
    await frame(page)
    expect(await itemsOf(page, '__more')).toEqual(folded)
    expect(await events(page)).toEqual([])
    await page.close()
  }, 30_000)

  it('keeps an auto-folded entry where it is dragged, and stores the rest unfolded', async () => {
    const page = await open()
    const folded = await itemsOf(page, '__more')
    const dragged = folded[0]!
    await page.locator('[data-nav-group="__more"] [data-nav-toggle]').click()
    await frame(page)
    const from = (await page.locator(`[data-nav-item="${dragged}"]`).boundingBox())!
    const to = (await page.locator('[data-nav-item="files"]').boundingBox())!
    await page.mouse.move(from.x + 60, from.y + from.height / 2)
    await page.mouse.down()
    await page.mouse.move(from.x + 60, from.y + from.height / 2 - 6, { steps: 3 })
    await page.mouse.move(to.x + 60, to.y + 3, { steps: 12 })
    await page.mouse.up()
    await page.waitForFunction(() => (window as unknown as { events: unknown[] }).events.length >= 2)
    const emitted = (await events(page)) as Array<[string, { main: string[]; more: string[] }]>
    const stored = emitted.find(([name]) => name === 'layout')![1]
    // The dragged one sits where it was dropped, the others go back to the end of the run.
    const rest = folded.slice(1)
    expect(stored.main).toEqual(['projects', dragged, ...ALL.filter((id) => id !== 'projects' && !folded.includes(id)), ...rest])
    expect(stored.more).toEqual([])
    await page.close()
  }, 30_000)
})
