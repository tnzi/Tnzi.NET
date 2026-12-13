// @vitest-environment node
/**
 * A dialog content page (`TContentPage` variant="dialog") inside a plain
 * `TDialog`, in a real browser. The dialog's body tells the page its padding,
 * so the page's sticky head sits flush with the body's top edge, spans the
 * body's gutters and is opaque: nothing scrolls into view above it. The page's
 * content keeps the dialog's side spacing. A flush body has no padding, so the
 * page starts at its edges.
 *
 * Layout needs Chromium through Playwright and `pnpm build` first (it reads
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

type Page = Awaited<ReturnType<NonNullable<typeof browser>['newPage']>>
interface Boxes {
  body: { top: number; left: number; right: number; bottom: number }
  pad: { top: number; left: number; right: number; bottom: number }
  head: { top: number; left: number; right: number }
  action: { top: number; right: number }
  row: { left: number; right: number }
  stuck: boolean
}

const boxes = (page: Page) =>
  page.evaluate((): Boxes => {
    const body = document.querySelector('.t-dialog__body')!
    const style = getComputedStyle(body)
    const r = body.getBoundingClientRect()
    const head = document.querySelector('.t-content-page__head')!
    const h = head.getBoundingClientRect()
    const a = document.querySelector('.fixture-action')!.getBoundingClientRect()
    const row = document.querySelector('.fixture-row')!.getBoundingClientRect()
    return {
      body: { top: r.top, left: r.left, right: r.right, bottom: r.bottom },
      pad: {
        top: parseFloat(style.paddingTop),
        left: parseFloat(style.paddingLeft),
        right: parseFloat(style.paddingRight),
        bottom: parseFloat(style.paddingBottom),
      },
      head: { top: h.top, left: h.left, right: h.right },
      action: { top: a.top, right: a.right },
      row: { left: row.left, right: row.right },
      stuck: head.classList.contains('is-stuck'),
    }
  })

/** What is drawn just under the body's top edge, near its left, at its middle and near its right (inside the panel's rounded corners): the head (its background) or a row. */
const underTopEdge = (page: Page) =>
  page.evaluate(() => {
    const body = document.querySelector('.t-dialog__body')!.getBoundingClientRect()
    const head = document.querySelector('.t-content-page__head')!
    return [body.left + 24, body.left + body.width / 2, body.right - 24].map((x) => {
      const hit = document.elementFromPoint(x, body.top + 1)
      return Boolean(hit && head.contains(hit))
    })
  })

const open = async (dialog: string) => {
  const page = await browser!.newPage({ viewport: { width: 1100, height: 820 } })
  const errors: string[] = []
  page.on('pageerror', (error) => errors.push(error.message))
  await page.goto(`${pageUrl}?dialog=${dialog}`)
  await page.waitForSelector('.fixture-action')
  return { page, errors }
}

const scrollBody = async (page: Page, y: number) => {
  await page.evaluate((top) => (document.querySelector('.t-dialog__body')!.scrollTop = top), y)
  await page.waitForFunction(() => document.querySelector('.t-content-page__head.is-stuck'))
}

describe.skipIf(!browser)(`TContentPage in a TDialog${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-dialog-page-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/dialog-content-page-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  for (const dialog of ['headless', 'titled']) {
    it(`${dialog}: the head starts at the body's top, spans it, and the content keeps the dialog's gutters`, async () => {
      const { page, errors } = await open(dialog)
      const b = await boxes(page)
      expect(b.pad.left).toBe(24)
      expect(b.pad.top).toBe(dialog === 'headless' ? 24 : 8)
      expect(b.head.top).toBeCloseTo(b.body.top, 0)
      expect(b.head.left).toBeCloseTo(b.body.left, 0)
      // The toolbar's controls start where the body's content would, inside its gutters.
      expect(b.action.top).toBeCloseTo(b.body.top + b.pad.top, 0)
      expect(b.row.left).toBeCloseTo(b.body.left + b.pad.left, 0)
      expect(b.action.right).toBeLessThanOrEqual(b.body.right - b.pad.right + 0.5)
      expect(b.pad.bottom).toBe(24)
      expect(errors).toEqual([])
      await page.close()
    }, 30_000)

    it(`${dialog}: stuck, the head sits flush at the body's top with nothing scrolling above it`, async () => {
      const { page, errors } = await open(dialog)
      const rest = await boxes(page)
      // Scroll by amounts that leave a row's edge right under the body's top.
      for (const y of [13, 37, 300]) {
        await scrollBody(page, y)
        const b = await boxes(page)
        expect(b.stuck).toBe(true)
        expect(b.head.top).toBeCloseTo(b.body.top, 0)
        expect(b.action.top).toBeCloseTo(rest.action.top, 0)
        expect(await underTopEdge(page)).toEqual([true, true, true])
      }
      expect(errors).toEqual([])
      await page.close()
    }, 30_000)
  }

  it('flush: the body has no padding and the page starts at its edges', async () => {
    const { page, errors } = await open('flush')
    const b = await boxes(page)
    expect(b.pad).toEqual({ top: 0, left: 0, right: 0, bottom: 0 })
    expect(b.head.left).toBeCloseTo(b.body.left, 0)
    expect(b.row.left).toBeCloseTo(b.body.left, 0)
    await scrollBody(page, 300)
    const stuck = await boxes(page)
    expect(stuck.head.top).toBeCloseTo(stuck.body.top, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)
})
