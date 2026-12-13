// @vitest-environment node
/**
 * Find in the conversation, in a real browser (`fixtures/thread-find-page.ts`): a 500-message conversation with the
 * newest 50 loaded. Ctrl+F (⌘F on a Mac) in the conversation opens find; a word only message 3 holds is found through
 * the server search, the transcript pages back to it, and it is painted as the current hit with the CSS Custom
 * Highlight API; Enter and Shift+Enter move between hits; a hit folded away in a finished turn is opened.
 *
 * Needs Chromium through Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright cannot be loaded
 * (or has no browser) the suite is skipped and says so.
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

const pageHtml = `<!DOCTYPE html><html lang="en"><head>
<meta name="viewport" content="width=device-width, initial-scale=1">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/find/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

/** The current hit as painted: its text and the message it is in; null when nothing is. */
interface Current {
  text: string
  message: string | undefined
  inView: boolean
}

describe.skipIf(!browser)(`TChatApp find in the conversation${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-thread-find-'))
    const { build } = await import('vite')
    await build({
      configFile: false,
      root: pkgRoot,
      logLevel: 'silent',
      define: { 'process.env.NODE_ENV': '"production"' },
      build: {
        outDir: join(outDir, 'find'),
        emptyOutDir: true,
        minify: false,
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/thread-find-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const fixed: Record<string, { body: string; type: string }> = {
      '/': { body: pageHtml, type: 'text/html' },
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const path = (req.url ?? '/').split('?')[0]!
      const built = /^\/find\/[\w.-]+\.js$/.test(path) && existsSync(join(outDir, path)) ? join(outDir, path) : null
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

  async function open(): Promise<{ page: Page; errors: string[] }> {
    const page = await browser!.newPage({ viewport: { width: 1280, height: 800 } })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('[data-message-id="m500"]')
    await page.waitForTimeout(200)
    // Into the conversation, then the shortcut.
    await page.click('[data-message-id="m490"]')
    const mac = await page.evaluate(() => /Mac|iPhone|iPad/.test(navigator.platform))
    await page.keyboard.press(mac ? 'Meta+f' : 'Control+f')
    await page.waitForSelector('.t-thread-find input')
    return { page, errors }
  }

  const current = (page: Page) =>
    page.evaluate((): Current | null => {
      const highlight = (CSS as unknown as { highlights: Map<string, Set<Range>> }).highlights.get('t-thread-find-current')
      const range = highlight ? [...highlight][0] : undefined
      if (!range) return null
      const rect = range.getBoundingClientRect()
      const scroller = document.querySelector('.t-chat-app__thread')!.getBoundingClientRect()
      return {
        text: range.toString(),
        message: range.startContainer.parentElement?.closest<HTMLElement>('[data-message-id]')?.dataset.messageId,
        inView: rect.height > 0 && rect.top >= scroller.top && rect.bottom <= scroller.bottom,
      }
    })
  const status = (page: Page) => page.textContent('[data-find-status]').then((s) => s?.trim())

  it('finds a word of message 3, paging the transcript back to it, and paints it as the current hit', async () => {
    const { page, errors } = await open()
    await page.fill('.t-thread-find input', 'needle')
    await page.waitForFunction(() => document.querySelector('[data-message-id="m3"]') !== null, null, { timeout: 15_000 })
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '1 of 1')
    await page.waitForTimeout(200)

    expect(await current(page)).toEqual({ text: 'needle', message: 'm3', inView: true })
    expect(await page.evaluate(() => (window as unknown as { fixture: { pages: () => number } }).fixture.pages())).toBe(9)
    expect(errors).toEqual([])
    await page.close()
  }, 60_000)

  it('moves between hits with Enter and Shift+Enter, over loaded and older messages', async () => {
    const { page, errors } = await open()
    await page.fill('.t-thread-find input', 'parser')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '4 of 4', null, { timeout: 10_000 })
    await page.waitForTimeout(200)
    expect(await current(page)).toMatchObject({ message: 'm497', inView: true })

    await page.keyboard.press('Shift+Enter')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '3 of 4')
    await page.waitForTimeout(200)
    expect(await current(page)).toMatchObject({ message: 'm497', text: 'parser', inView: true })

    await page.keyboard.press('Shift+Enter')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '2 of 4')
    await page.waitForTimeout(200)
    expect(await current(page)).toMatchObject({ message: 'm480', inView: true })

    await page.keyboard.press('Shift+Enter')
    await page.waitForFunction(() => document.querySelector('[data-message-id="m3"]') !== null, null, { timeout: 15_000 })
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '1 of 4')
    await page.waitForTimeout(200)
    expect(await current(page)).toMatchObject({ message: 'm3', inView: true })

    await page.keyboard.press('Enter')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '2 of 4')
    await page.waitForTimeout(200)
    expect(await current(page)).toMatchObject({ message: 'm480', inView: true })
    expect(errors).toEqual([])
    await page.close()
  }, 60_000)

  it('opens the folded turn that holds a hit', async () => {
    const { page, errors } = await open()
    expect(await page.textContent('[data-message-id="m499"]')).not.toContain('foldedword')
    await page.fill('.t-thread-find input', 'foldedword')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '1 of 1', null, { timeout: 10_000 })
    await page.waitForTimeout(300)
    expect(await current(page)).toMatchObject({ text: 'foldedword', message: 'm499' })
    expect(errors).toEqual([])
    await page.close()
  }, 60_000)

  it('closes on Esc, clearing the highlights and giving the focus back', async () => {
    const { page } = await open()
    await page.fill('.t-thread-find input', 'parser')
    await page.waitForFunction(() => document.querySelector('[data-find-status]')?.textContent?.trim() === '4 of 4', null, { timeout: 10_000 })
    await page.keyboard.press('Escape')
    await page.waitForSelector('.t-thread-find', { state: 'detached' })
    expect(await page.evaluate(() => (CSS as unknown as { highlights: Map<string, unknown> }).highlights.size)).toBe(0)
    await page.close()
  }, 60_000)
})
