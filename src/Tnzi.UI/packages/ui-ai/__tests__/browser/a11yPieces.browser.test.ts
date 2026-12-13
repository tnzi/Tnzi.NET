// @vitest-environment node
/**
 * What assistive technology meets in the file chip and the clickable card, in a
 * real browser (accessible names and the tab order are the browser's to work
 * out; no test DOM does): a chip is named by its whole file name, and a
 * clickable card is one button or link named by its title, with the controls
 * inside it as separate targets after it in the tab order, a click on one
 * never selecting the card.
 *
 * Needs Chromium through Playwright, and `pnpm build` first (it reads `dist/`).
 * Where Playwright cannot be loaded (or has no browser) the suite is skipped and says so.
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

describe.skipIf(!browser)(`accessible names and targets of TFileChip and TCard${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-a11y-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/a11y-pieces-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  const events = (page: Page) => page.evaluate(() => [...(window as unknown as { events: string[] }).events])
  const open = async () => {
    const page = await browser!.newPage({ viewport: { width: 800, height: 1000 } })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('[data-card]')
    return { page, errors }
  }

  it('names a file chip by its whole file name', async () => {
    const { page, errors } = await open()
    const button = page.getByRole('button', { name: 'summary.md', exact: true })
    await expect(button.count()).resolves.toBe(1)
    await expect(button.getAttribute('aria-describedby').then((id) => page.locator(`#${id}`).textContent())).resolves.toBe('2.4 KB')
    await button.click()
    expect(await events(page)).toEqual(['open:summary.md'])
    await expect(page.getByRole('link', { name: 'quarterly-report-final.pdf', exact: true }).count()).resolves.toBe(1)
    await expect(page.getByRole('button', { name: 'Remove notes.txt', exact: true }).count()).resolves.toBe(1)
    // A plain chip reads the whole name, then the size.
    const plain = await page.locator('[data-file-chip]').nth(2).evaluate((el) => (el as HTMLElement).innerText)
    expect(plain.replace(/\s+/g, ' ')).toContain('notes.txt')
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('makes a clickable card one target named by its title, with its controls outside it', async () => {
    const { page, errors } = await open()
    const alpha = page.getByRole('button', { name: 'Alpha', exact: true })
    await expect(alpha.count()).resolves.toBe(1)
    await expect(alpha.evaluate((el) => el.querySelector('button, a') === null)).resolves.toBe(true)
    await expect(page.getByRole('button', { name: 'More for Alpha', exact: true }).count()).resolves.toBe(1)
    await expect(page.getByRole('button', { name: 'Share Alpha', exact: true }).count()).resolves.toBe(1)
    await expect(page.getByRole('link', { name: 'Docs', exact: true }).count()).resolves.toBe(1)
    // No target holds another one.
    const nested = await page.evaluate(() =>
      [...document.querySelectorAll('[data-card] button, [data-card] a')].filter((el) => el.parentElement?.closest('button, a')).length,
    )
    expect(nested).toBe(0)
    expect(errors).toEqual([])
    await page.close()
  }, 30_000)

  it('tabs to the card, then to each control inside it, then to the next card', async () => {
    const { page } = await open()
    await page.getByRole('button', { name: 'Alpha', exact: true }).focus()
    const order: string[] = []
    for (let i = 0; i < 5; i += 1) {
      order.push(await page.evaluate(() => document.activeElement?.getAttribute('aria-label') || (document.activeElement as HTMLElement | null)?.innerText.trim() || ''))
      await page.keyboard.press('Tab')
    }
    expect(order).toEqual(['Alpha', 'More for Alpha', 'Share Alpha', 'Beta', 'More for Beta'])
    await page.close()
  }, 30_000)

  it('selects the card from anywhere on it and from the keyboard, never from a control inside it', async () => {
    const { page } = await open()
    const alpha = page.locator('[data-card]').filter({ hasText: 'About Alpha' })
    await page.getByRole('button', { name: 'More for Alpha', exact: true }).click()
    await page.getByRole('button', { name: 'Share Alpha', exact: true }).click()
    expect(await events(page)).toEqual(['menu:Alpha', 'action:Alpha'])

    // Where the description and the footer are drawn, the stretched target is on top: a pointer there selects.
    for (const text of ['About Alpha', 'Updated today']) {
      const box = (await alpha.getByText(text).boundingBox())!
      await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2)
    }
    expect((await events(page)).slice(2)).toEqual(['select:Alpha', 'select:Alpha'])

    await page.getByRole('button', { name: 'Beta', exact: true }).focus()
    await page.keyboard.press('Enter')
    await page.keyboard.press('Space')
    expect((await events(page)).slice(4)).toEqual(['select:Beta', 'select:Beta'])
    await page.close()
  }, 30_000)
})
