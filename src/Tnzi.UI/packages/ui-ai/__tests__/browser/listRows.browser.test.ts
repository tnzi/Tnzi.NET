// @vitest-environment node
/**
 * `TList` rows in a real browser, in both palettes: the divider between rows is
 * a straight line (no rounded ends from the row's corners, which a hover or
 * selected fill keeps), and a small row holding a title and a description has
 * room above and below it while a one-line small row keeps the tier's height.
 *
 * Layout and pseudo-elements are the browser's, which no test DOM models, so
 * this needs Chromium through Playwright, and `pnpm build` first (it reads
 * `dist/`). Where Playwright cannot be loaded the suite is skipped and says so.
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

describe.skipIf(!browser)(`TList rows${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-list-rows-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/list-rows-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  const open = async (dark: boolean): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: 600, height: 900 } })
    await page.goto(pageUrl + (dark ? '?dark' : ''))
    await page.waitForSelector('.default-two-line .t-list-item')
    return page
  }

  for (const dark of [false, true]) {
    const palette = dark ? 'dark' : 'light'

    it(`draws the divider as a straight line inside the row's corners (${palette})`, async () => {
      const page = await open(dark)
      const found = await page.evaluate(() => {
        const rows = [...document.querySelectorAll<HTMLElement>('.two-line .t-list-item')]
        const line = (row: HTMLElement) => {
          const style = getComputedStyle(row, '::before')
          return { content: style.content, radius: style.borderRadius, height: style.height, left: style.left, right: style.right, top: style.top, background: style.backgroundColor }
        }
        return {
          first: line(rows[0]!),
          second: line(rows[1]!),
          rowRadius: getComputedStyle(rows[1]!).borderTopLeftRadius,
          rowShadow: getComputedStyle(rows[1]!).boxShadow,
          dark: document.documentElement.classList.contains('dark'),
        }
      })
      expect(found.dark).toBe(dark)
      // The first row has no line above it; the others have one, flat, a hairline tall.
      expect(found.first.content).toBe('none')
      expect(found.second.content).not.toBe('none')
      expect(found.second.radius).toBe('0px')
      expect(found.second.height).toBe('1px')
      expect(found.second.top).toBe('0px')
      expect(found.second.background).not.toBe('rgba(0, 0, 0, 0)')
      // It stops where the row's rounded corner begins, and no shadow on the rounded row draws another.
      expect(found.second.left).toBe(found.rowRadius)
      expect(found.second.right).toBe(found.rowRadius)
      expect(found.rowRadius).not.toBe('0px')
      expect(found.rowShadow).toBe('none')
      // Around a selected row the lines give way, so its fill is one rounded block.
      const around = await page.evaluate(() => {
        const rows = [...document.querySelectorAll<HTMLElement>('.two-line .t-list-item')]
        return rows.map((row) => getComputedStyle(row, '::before').visibility)
      })
      expect(around).toEqual(['visible', 'hidden', 'hidden'])
      await page.close()
    }, 30_000)
  }

  it('gives a two-line small row room above its title and below its description; one-line rows keep the tier', async () => {
    const page = await open(false)
    const measured = await page.evaluate(() => {
      const measure = (selector: string) => {
        const row = document.querySelector<HTMLElement>(selector)!
        const box = row.getBoundingClientRect()
        const title = row.querySelector('.t-list-item__title')!.getBoundingClientRect()
        const desc = row.querySelector('.t-list-item__desc')?.getBoundingClientRect()
        return { height: box.height, above: title.top - box.top, below: desc ? box.bottom - desc.bottom : null }
      }
      return {
        smTwo: measure('.two-line .t-list-item:nth-child(2)'),
        smOne: measure('.one-line .t-list-item:nth-child(2)'),
        mdTwo: measure('.default-two-line .t-list-item:nth-child(2)'),
      }
    })
    expect(measured.smTwo.above).toBeGreaterThanOrEqual(6)
    expect(measured.smTwo.below).toBeGreaterThanOrEqual(6)
    // The same room as a two-line row of the default size.
    expect(Math.abs(measured.smTwo.above - measured.mdTwo.above)).toBeLessThanOrEqual(1)
    // The tiers are the row-height tokens: a one-line small row is row-height-sm.
    expect(measured.smOne.height).toBe(32)
    expect(measured.mdTwo.height).toBe(52)
    await page.close()
  }, 30_000)
})
