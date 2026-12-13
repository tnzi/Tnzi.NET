// @vitest-environment node
/**
 * `TInfoTip` in a real browser, with a real mouse and touch: pointing at the "i" opens the
 * text with no label tooltip first, the pointer may cross onto the panel, leaving both closes
 * it after the grace period; a tap opens it and a tap outside closes it
 * (`fixtures/info-tip-page.ts`, bundled here with Vite, on the built `@tnzi/ui-ai/controls`).
 *
 * Layout and the stylesheet are the browser's, which no test DOM models, so this needs Chromium
 * through Playwright, and `pnpm build` first (it reads `dist/`). Playwright is not a dependency
 * of the package: where it cannot be loaded (or has no browser) the suite is skipped and says so.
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
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`TImageViewer on a page of controls${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-info-tip-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/info-tip-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const files: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/page.js': { body: readFileSync(join(outDir, 'page.js'), 'utf8'), type: 'text/javascript' },
      '/controls.css': { body: readFileSync(resolve(pkgRoot, 'dist/controls.css'), 'utf8'), type: 'text/css' },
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
  }, 60_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  const tip = '[data-info-tip]'
  const tooltip = '.t-tooltip[data-open]'

  it('a mouse opens it by pointing, keeps it across onto the panel, and closes it after leaving both', async () => {
    const page = await browser!.newPage({ viewport: { width: 1000, height: 600 } })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.click('.field')
    const button = page.locator('[data-info-tip-button]')
    await button.hover()
    await page.waitForSelector(tip, { state: 'visible', timeout: 1000 })
    expect(await page.locator(tip).textContent()).toContain('Sorting orders only the rows shown on this page.')
    // No label tooltip, now or after a tooltip's delay; focus stayed in the field.
    await page.waitForTimeout(500)
    expect(await page.locator(tooltip).count()).toBe(0)
    expect(await page.evaluate(() => document.activeElement?.className)).toBe('field')
    // Onto the panel, through the gap: still open.
    const panelBox = (await page.locator(tip).boundingBox())!
    await page.mouse.move(panelBox.x + panelBox.width / 2, panelBox.y + panelBox.height / 2, { steps: 8 })
    await page.waitForTimeout(600)
    expect(await page.locator(tip).isVisible()).toBe(true)
    // Away from both: closed after the grace period.
    await page.mouse.move(900, 550)
    await page.waitForTimeout(100)
    expect(await page.locator(tip).count()).toBe(1)
    await page.waitForSelector(tip, { state: 'detached', timeout: 1000 })
    expect(errors).toEqual([])
    await page.close()
  })

  it('a tap opens it with no label tooltip, and a tap outside closes it', async () => {
    const context = await browser!.newContext({ viewport: { width: 390, height: 700 }, hasTouch: true, isMobile: true })
    const page = await context.newPage()
    await page.goto(pageUrl)
    const button = page.locator('[data-info-tip-button]')
    await button.tap()
    await page.waitForSelector(tip, { state: 'visible', timeout: 1000 })
    expect(await page.locator(tooltip).count()).toBe(0)
    await page.touchscreen.tap(20, 680)
    await page.waitForSelector(tip, { state: 'detached', timeout: 1000 })
    await page.close()
    await context.close()
  })
})
