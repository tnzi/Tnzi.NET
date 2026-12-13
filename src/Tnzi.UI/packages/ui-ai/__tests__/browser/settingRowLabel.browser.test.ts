// @vitest-environment node
/**
 * `TSettingRow` labels in a real browser: a name followed by an info tip (or a tag) reads as a
 * sentence. When the name wraps, the tip stays on the name's last line, right after its last
 * word, never alone on a line of its own; when everything fits, the tip sits on the name's one
 * line 8px after it. A label that starts with a link button and tags keeps its flex line (8px
 * between items, nothing past the row); the switches beside the label keep their own width.
 * Checked in a settings pane and in a dialog content page (compact rows), English and Chinese.
 *
 * Line breaking is the browser's, which no test DOM models, so this needs Chromium through
 * Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright cannot be loaded the
 * suite is skipped and says so.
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

describe.skipIf(!browser)(`TSettingRow label${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-setting-row-label-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/setting-row-label-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  const open = async (width: number): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: width + 200, height: 1600 } })
    await page.goto(`${pageUrl}?width=${width}`)
    await page.waitForSelector('[data-row="dialog-stacked"] [data-info-tip-button]')
    return page
  }

  /** Where the label's text lines and its trailing element are, for one row. */
  const measure = (page: Page, row: string) =>
    page.evaluate((row) => {
      const root = document.querySelector<HTMLElement>(`[data-row="${row}"]`)!
      const label = root.querySelector<HTMLElement>('.t-setting-row__label')!
      const trailing = (root.querySelector('[data-info-tip-button]') ?? root.querySelector('.t-tag'))!.getBoundingClientRect()
      // Each line of the label's text, from the rectangles of a range over its text nodes.
      const walker = document.createTreeWalker(label, NodeFilter.SHOW_TEXT)
      const rects: DOMRect[] = []
      for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        if (node.parentElement?.closest('.t-tag, button')) continue
        const range = document.createRange()
        range.selectNodeContents(node)
        rects.push(...Array.from(range.getClientRects()).filter((r) => r.width > 0))
      }
      const lines: { top: number; bottom: number; right: number }[] = []
      for (const r of rects) {
        const line = lines.find((l) => Math.abs(l.top - r.top) < 4)
        if (line) line.right = Math.max(line.right, r.right)
        else lines.push({ top: r.top, bottom: r.bottom, right: r.right })
      }
      lines.sort((a, b) => a.top - b.top)
      const control = root.querySelector<HTMLElement>('.t-setting-row__control')
      return {
        lines,
        trailing: { top: trailing.top, bottom: trailing.bottom, left: trailing.left, right: trailing.right },
        label: { right: label.getBoundingClientRect().right, scrollWidth: label.scrollWidth, clientWidth: label.clientWidth },
        row: root.getBoundingClientRect().right,
        control: control ? { width: control.getBoundingClientRect().width, natural: control.scrollWidth } : null,
        switches: control ? Array.from(control.children, (c) => c.getBoundingClientRect().width) : [],
      }
    }, row)

  type Measured = Awaited<ReturnType<typeof measure>>
  /** The trailing element is on the text's last line, after its last word, with nothing of the text after it. */
  const expectBesideLastWord = (m: Measured) => {
    const last = m.lines.at(-1)!
    const middle = (m.trailing.top + m.trailing.bottom) / 2
    expect(middle).toBeGreaterThan(last.top - 4)
    expect(middle).toBeLessThan(last.bottom + 4)
    expect(m.trailing.left - last.right).toBeGreaterThanOrEqual(4)
    expect(m.trailing.left - last.right).toBeLessThanOrEqual(12)
    expect(m.trailing.right).toBeLessThanOrEqual(m.label.right + 0.5)
  }

  for (const prefix of ['pane', 'dialog']) {
    it(`keeps a trailing tip or tag beside the last word of a wrapped name (${prefix})`, async () => {
      const page = await open(420)
      for (const kind of ['tip', 'prop', 'tag', 'zh', 'stacked']) {
        const m = await measure(page, `${prefix}-${kind}`)
        // The name does wrap at this width beside four switches (or in a stacked row of this width, it may not).
        if (kind !== 'stacked') expect(m.lines.length, `${prefix}-${kind} wraps`).toBeGreaterThan(1)
        expectBesideLastWord(m)
      }
      await page.close()
    }, 30_000)

    it(`changes nothing when the name and its tip fit on one line (${prefix})`, async () => {
      const page = await open(1100)
      for (const kind of ['tip', 'prop', 'tag', 'zh', 'short']) {
        const m = await measure(page, `${prefix}-${kind}`)
        expect(m.lines.length, `${prefix}-${kind} on one line`).toBe(1)
        expectBesideLastWord(m)
      }
      await page.close()
    }, 30_000)

    it(`never squeezes the switches beside the label (${prefix})`, async () => {
      const page = await open(420)
      const wide = await measure(page, `${prefix}-tip`)
      const page2 = await open(1100)
      const roomy = await measure(page2, `${prefix}-tip`)
      expect(wide.switches).toEqual(roomy.switches)
      expect(wide.control!.width).toBeGreaterThanOrEqual(wide.control!.natural - 0.5)
      await page.close()
      await page2.close()
    }, 30_000)

    it(`keeps a label that starts with a link button and tags inside the row, 8px apart (${prefix})`, async () => {
      for (const width of [300, 420, 1100]) {
        const page = await open(width)
        const found = await page.evaluate((row) => {
          const root = document.querySelector<HTMLElement>(`[data-row="${row}"]`)!
          const label = root.querySelector<HTMLElement>('.t-setting-row__label')!
          const items = Array.from(label.children, (c) => c.getBoundingClientRect())
          return {
            overflow: label.scrollWidth - label.clientWidth,
            rowRight: root.getBoundingClientRect().right,
            rights: items.map((r) => r.right),
            gaps: items.slice(1).map((r, i) => (Math.abs(r.top - items[i]!.top) < 4 ? r.left - items[i]!.right : null)),
          }
        }, `${prefix}-lead`)
        expect(found.overflow).toBeLessThanOrEqual(0)
        for (const right of found.rights) expect(right).toBeLessThanOrEqual(found.rowRight + 0.5)
        for (const gap of found.gaps) if (gap !== null) expect(Math.round(gap)).toBe(8)
        await page.close()
      }
    }, 60_000)
  }
})
