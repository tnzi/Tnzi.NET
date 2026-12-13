// @vitest-environment node
/**
 * `TSettingsDialog`'s top in a real browser: one gap under the dialog's head,
 * the same for the rail and the pane, so the first section and the pane's first
 * content (a row, or a dialog content page's toolbar controls) start at the same
 * height. The content page's toolbar still sticks there when the pane scrolls,
 * nothing scrolls into view above a stuck toolbar (for a content page at the
 * top of the pane and for one further down), a `flush` pane starts right under the head, and on the phone sheet the
 * sections' row and the pane each start the same gap under what is above them.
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
interface Tops {
  head: number
  gap: number
  item: number
  rail: number
  pane: number
  first: number
}

/** The tops that matter, and the gap token as the dialog resolves it (px). */
const tops = (page: Page, first: string) =>
  page.evaluate((selector): Tops => {
    const rect = (s: string) => document.querySelector(s)!.getBoundingClientRect()
    const probe = document.createElement('div')
    probe.style.height = 'var(--t-settings-top)'
    document.querySelector('.t-settings')!.appendChild(probe)
    const gap = probe.getBoundingClientRect().height
    probe.remove()
    return {
      head: rect('.t-dialog__header').bottom,
      gap,
      item: rect('.t-settings__item').top,
      rail: rect('.t-settings__rail').bottom,
      pane: rect('[data-settings-pane]').top,
      first: rect(selector).top,
    }
  }, first)

const open = async (section: string, viewport = { width: 1100, height: 820 }) => {
  const page = await browser!.newPage({ viewport })
  const errors: string[] = []
  page.on('pageerror', (error) => errors.push(error.message))
  await page.goto(`${pageUrl}?section=${section}`)
  await page.waitForSelector('.t-settings__item')
  return { page, errors }
}

describe.skipIf(!browser)(`TSettingsDialog top gap${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-settings-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/settings-dialog-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  it('the first section and the first row start one gap token under the head', async () => {
    const { page, errors } = await open('rows')
    const t = await tops(page, '.t-setting-group')
    expect(t.gap).toBe(8)
    expect(t.item).toBeCloseTo(t.head + t.gap, 0)
    expect(t.first).toBeCloseTo(t.item, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it("a dialog content page's toolbar controls start there too, and stick there when the pane scrolls", async () => {
    const { page, errors } = await open('members')
    const t = await tops(page, '.fixture-invite')
    expect(t.item).toBeCloseTo(t.head + t.gap, 0)
    expect(t.first).toBeCloseTo(t.item, 0)
    // The head's background reaches up to the pane's top, so nothing shows above the stuck toolbar.
    const headTop = await page.evaluate(() => document.querySelector('.t-content-page__head')!.getBoundingClientRect().top)
    expect(headTop).toBeCloseTo(t.pane, 0)

    await page.evaluate(() => (document.querySelector('[data-settings-pane]')!.scrollTop = 300))
    await page.waitForFunction(() => document.querySelector('.t-content-page__head.is-stuck'))
    const stuck = await tops(page, '.fixture-invite')
    expect(stuck.first).toBeCloseTo(t.first, 0)
    const stuckHead = await page.evaluate(() => document.querySelector('.t-content-page__head')!.getBoundingClientRect().top)
    expect(stuckHead).toBeCloseTo(t.pane, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  /** What is drawn 2px under the pane's top edge, above the stuck toolbar: the head (its background) or something else. */
  const aboveToolbar = (page: Page, head: string) =>
    page.evaluate((selector) => {
      const pane = document.querySelector('[data-settings-pane]')!.getBoundingClientRect()
      const hit = document.elementFromPoint(pane.left + pane.width / 2, pane.top + 2)
      return { inHead: Boolean(hit && document.querySelector(selector)!.contains(hit)), hit: hit ? `${hit.tagName}.${hit.className}` : 'none' }
    }, head)

  it('a stuck toolbar at the top of the pane has nothing scrolling above it', async () => {
    const { page, errors } = await open('members')
    // Scroll by amounts that leave a row's edge right under the pane's top.
    for (const top of [13, 37, 300]) {
      await page.evaluate((y) => (document.querySelector('[data-settings-pane]')!.scrollTop = y), top)
      await page.waitForFunction(() => document.querySelector('.t-content-page__head.is-stuck'))
      expect(await aboveToolbar(page, '.t-content-page__head')).toEqual({ inHead: true, hit: expect.any(String) })
    }
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('a content page further down the pane sticks at its top with nothing scrolling above it', async () => {
    const { page, errors } = await open('nested')
    const head = '.fixture-nested .t-content-page__head'
    // At rest it starts under the field before it, which shows whole.
    const rest = await page.evaluate((selector) => {
      const field = document.querySelector('.fixture-instructions')!.getBoundingClientRect()
      return { field: field.bottom, head: document.querySelector(selector)!.getBoundingClientRect().top }
    }, head)
    expect(rest.head).toBeGreaterThanOrEqual(rest.field)

    const toolbar = await page.evaluate((selector) => {
      const pane = document.querySelector('[data-settings-pane]')!
      const h = document.querySelector(selector)!.getBoundingClientRect().top - pane.getBoundingClientRect().top
      return h
    }, head)
    for (const extra of [13, 37, 300]) {
      await page.evaluate((y) => (document.querySelector('[data-settings-pane]')!.scrollTop = y), toolbar + extra)
      await page.waitForFunction((selector) => document.querySelector(selector)!.classList.contains('is-stuck'), head)
      expect(await aboveToolbar(page, head)).toEqual({ inHead: true, hit: expect.any(String) })
      const t = await tops(page, '.fixture-add')
      expect(t.first).toBeCloseTo(t.pane + t.gap, 0)
    }
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('a flush pane starts right under the head; the rail keeps its gap', async () => {
    const { page, errors } = await open('panel')
    await page.evaluate(() => (window as unknown as { settings: { flush: (on: boolean) => void } }).settings.flush(true))
    await page.waitForSelector('.t-settings--flush')
    const t = await tops(page, '.fixture-panel')
    expect(t.first).toBeCloseTo(t.head, 0)
    expect(t.item).toBeCloseTo(t.head + t.gap, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('on the phone sheet the sections row and the pane each start one gap under what is above them', async () => {
    const { page, errors } = await open('rows', { width: 390, height: 780 })
    await page.evaluate(() => (window as unknown as { settings: { narrow: (on: boolean) => void } }).settings.narrow(true))
    await page.waitForSelector('.t-settings--sheet')
    const t = await tops(page, '.t-setting-group')
    expect(t.item).toBeCloseTo(t.head + t.gap, 0)
    expect(t.first).toBeCloseTo(t.rail + t.gap, 0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)
})
