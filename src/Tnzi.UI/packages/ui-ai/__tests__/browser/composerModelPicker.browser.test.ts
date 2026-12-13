// @vitest-environment node
/**
 * `TComposerModelPicker`'s thinking effort submenu in a real browser: with a mouse the
 * efforts fly out beside the menu (not over it, inside the window, their first row level
 * with the effort row); on a phone they open in place under a back row, the menu placed
 * again for its new size, and every row is a touch target of at least 44px. `TNZI_SCREENSHOTS=<dir>` saves what it looked like.
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`); where either
 * is missing the suite is skipped and says so.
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
const shots = process.env.TNZI_SCREENSHOTS

describe.skipIf(!browser)(`TComposerModelPicker effort submenu${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-model-picker-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/composer-model-picker-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  it('with a mouse the efforts fly out beside the menu, level with the effort row', async () => {
    const page = await browser!.newPage({ viewport: { width: 1100, height: 760 } })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.click('.t-model-picker__trigger')
    await page.waitForSelector('[data-effort-row]')
    await page.hover('[data-effort-row]')
    await page.waitForSelector('.t-model-picker__flyout:not(.t-model-picker__flyout--placing)')

    const box = await page.evaluate(() => {
      const rect = (s: string) => document.querySelector(s)!.getBoundingClientRect()
      const menu = rect('.t-popover-menu')
      const flyout = rect('.t-model-picker__flyout')
      const row = rect('[data-effort-row]')
      const first = rect('.t-model-picker__flyout [data-picker-item]')
      return { menu, flyout, row, first, vw: innerWidth, vh: innerHeight }
    })
    // Beside the menu (on the left: the picker sits at the right edge), not over it.
    expect(box.flyout.right).toBeLessThanOrEqual(box.menu.left)
    expect(box.flyout.left).toBeGreaterThanOrEqual(0)
    expect(box.flyout.bottom).toBeLessThanOrEqual(box.vh)
    // Its first row level with the effort row, unless the window pushed it up.
    if (box.row.top + box.flyout.height < box.vh - 8) expect(Math.abs(box.first.top - box.row.top)).toBeLessThanOrEqual(2)
    expect(await page.locator('.t-model-picker__flyout [data-picker-item]').count()).toBe(5)
    if (shots) await page.screenshot({ path: `${shots}/picker-desktop-after.png` })

    // Picking one closes the menu and the trigger shows it.
    await page.click('.t-model-picker__flyout [data-value="max"]')
    await page.waitForSelector('.t-popover-menu', { state: 'detached' })
    expect(await page.textContent('.t-model-picker__trigger')).toContain('Opus 5.5 · Max')
    expect(errors).toEqual([])
    await page.close()
  })

  it('on a phone the efforts open in place under a back row, every row at least 44px', async () => {
    const context = await browser!.newContext({ viewport: { width: 390, height: 760 }, hasTouch: true, isMobile: true })
    const page = await context.newPage()
    await page.goto(pageUrl)
    await page.tap('.t-model-picker__trigger')
    await page.waitForSelector('[data-effort-row]')
    const topHeights = await page.$$eval('.t-popover-menu [data-picker-item]', (rows) => rows.map((r) => r.getBoundingClientRect().height))
    expect(Math.min(...topHeights)).toBeGreaterThanOrEqual(44)
    if (shots) await page.screenshot({ path: `${shots}/picker-phone-after-menu.png` })

    await page.tap('[data-effort-row]')
    await page.waitForSelector('.t-model-picker__back')
    expect(await page.locator('.t-model-picker__flyout').count()).toBe(0)
    const heights = await page.$$eval('.t-popover-menu [data-picker-item]', (rows) => rows.map((r) => r.getBoundingClientRect().height))
    expect(heights).toHaveLength(6)
    expect(Math.min(...heights)).toBeGreaterThanOrEqual(44)
    // The menu is placed again for its new size once it has grown (after a frame).
    await page.waitForFunction(() => {
      const box = document.querySelector('.t-popover-menu')?.getBoundingClientRect()
      return !!box && box.top >= 0 && box.bottom <= window.innerHeight
    }, undefined, { timeout: 2000 }).catch(() => undefined)
    const menu = (await page.locator('.t-popover-menu').boundingBox())!
    expect(menu.x).toBeGreaterThanOrEqual(0)
    expect(menu.x + menu.width).toBeLessThanOrEqual(390)
    // Placed again for its new size: still inside the window.
    expect(menu.y).toBeGreaterThanOrEqual(0)
    expect(menu.y + menu.height).toBeLessThanOrEqual(760)
    if (shots) await page.screenshot({ path: `${shots}/picker-phone-after-submenu.png` })
    await context.close()
  })

  it('the bordered picker of a settings row fills its column, opens below with a menu at least as wide, default entries first', async () => {
    const page = await browser!.newPage({ viewport: { width: 1100, height: 760 } })
    await page.goto(`${pageUrl}?settings`)
    const field = (await page.locator('.t-model-picker__trigger').boundingBox())!
    expect(Math.round(field.width)).toBe(300)
    expect(await page.textContent('.t-model-picker__trigger')).toContain('Default model')
    await page.click('.t-model-picker__trigger')
    await page.waitForSelector('[data-effort-row]')
    const menu = (await page.locator('.t-popover-menu').boundingBox())!
    expect(menu.y).toBeGreaterThan(field.y + field.height)
    expect(menu.width).toBeGreaterThanOrEqual(300)
    expect(Math.round(menu.x)).toBe(Math.round(field.x))
    const ids = await page.$$eval('.t-popover-menu [data-picker-item]', (rows) => rows.map((r) => (r as HTMLElement).dataset.pickerItem))
    expect(ids).toEqual(['model-default', 'model:opus', 'model:sonnet', 'model:haiku', 'model:kimi', 'effort'])
    if (shots) await page.screenshot({ path: `${shots}/picker-bordered-menu.png` })
    await page.hover('[data-effort-row]')
    await page.waitForSelector('.t-model-picker__flyout:not(.t-model-picker__flyout--placing)')
    await page.click('.t-model-picker__flyout [data-value="max"]')
    expect(await page.textContent('.t-model-picker__trigger')).toContain('Default model · Max')
    if (shots) await page.screenshot({ path: `${shots}/picker-bordered-after.png` })
    await page.close()
  })
})
