// @vitest-environment node
/**
 * `TThreadComposer` dictation by upload in a real browser: Chromium's fake microphone
 * feeds a real `MediaRecorder` and Web Audio, the shortcut is pressed with real key
 * events, and the failed-transcription notice is measured where it is drawn (inside the
 * box, Retry on its line, nothing cut off on a phone). `TNZI_SCREENSHOTS=<dir>` saves
 * what it looked like.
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
    browser = await playwright.chromium.launch({
      // A fake microphone, granted without a prompt.
      args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream', '--autoplay-policy=no-user-gesture-required'],
    })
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

interface Probe {
  fail: number
  calls: Array<{ size: number; type: string; mimeType: string; language: string }>
  sent: string[]
  pageEscapes: number
}

describe.skipIf(!browser)(`TThreadComposer dictation${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-dictation-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/composer-dictation-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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

  async function open(viewport: { width: number; height: number }, query = '') {
    const context = await browser!.newContext({ viewport })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl + query)
    await page.waitForSelector('.t-thread-composer__send')
    const probe = () => page.evaluate(() => (window as unknown as { __dictation: Probe }).__dictation)
    const action = () => page.getAttribute('.t-thread-composer__send', 'data-action')
    return { context, page, errors, probe, action }
  }

  it('records the microphone, uploads it once on stop and inserts the words', async () => {
    const { context, page, errors, probe, action } = await open({ width: 1100, height: 700 })
    await page.click('.t-thread-composer__send')
    await page.waitForFunction(() => document.querySelector('.t-thread-composer__send')?.getAttribute('data-action') === 'end-dictation')
    await page.waitForTimeout(1200)
    await page.click('.t-thread-composer__send')
    await page.waitForFunction(() => (document.querySelector('textarea') as HTMLTextAreaElement).value === 'dictated words')
    const { calls } = await probe()
    expect(calls).toHaveLength(1)
    expect(calls[0]!.size).toBeGreaterThan(1000)
    expect(calls[0]!.mimeType).toMatch(/^audio\/webm/)
    expect(calls[0]!.type).toMatch(/^audio\/webm/)
    expect(await action()).toBe('send')
    expect(errors).toEqual([])
    await context.close()
  })

  it('Ctrl+Shift+Space dictates into text already there, at the caret; Enter mid-dictation sends it with the last words', async () => {
    const { context, page, errors, probe } = await open({ width: 1100, height: 700 }, '?initial=Hello%20team')
    await page.click('textarea')
    await page.keyboard.press('End')
    await page.keyboard.press('Control+Shift+Space')
    await page.waitForFunction(() => document.querySelector('.t-thread-composer__send')?.getAttribute('data-action') === 'end-dictation')
    // No stray space typed by the shortcut.
    expect(await page.inputValue('textarea')).toBe('Hello team')
    await page.waitForTimeout(800)
    await page.keyboard.press('Enter')
    await page.waitForFunction(() => (window as unknown as { __dictation: Probe }).__dictation.sent.length > 0)
    expect((await probe()).sent).toEqual(['Hello team dictated words'])
    expect(errors).toEqual([])
    await context.close()
  })

  it('Escape cancels the dictation, puts the text back and does not reach the page', async () => {
    const { context, page, probe, action } = await open({ width: 1100, height: 700 }, '?initial=Keep%20this')
    await page.click('textarea')
    await page.keyboard.press('Control+Shift+Space')
    await page.waitForTimeout(500)
    await page.keyboard.type(' and typing')
    await page.keyboard.press('Escape')
    await page.waitForFunction(() => document.querySelector('.t-thread-composer__send')?.getAttribute('data-action') !== 'end-dictation')
    expect(await page.inputValue('textarea')).toBe('Keep this')
    const result = await probe()
    expect(result.pageEscapes).toBe(0)
    expect(result.calls).toHaveLength(0)
    expect(await action()).toBe('send')
    // With no dictation, Escape is the page's again.
    await page.keyboard.press('Escape')
    expect((await probe()).pageEscapes).toBe(1)
    await context.close()
  })

  for (const viewport of [
    { name: 'desktop', width: 1100, height: 700 },
    { name: 'phone', width: 390, height: 760 },
  ]) {
    it(`a failed upload shows the notice with Retry inside the box (${viewport.name}), and Retry inserts the words`, async () => {
      const { context, page, probe } = await open(viewport)
      await page.evaluate(() => ((window as unknown as { __dictation: Probe }).__dictation.fail = 1))
      await page.click('.t-thread-composer__send')
      await page.waitForTimeout(800)
      await page.click('.t-thread-composer__send')
      await page.waitForSelector('.t-thread-composer__transcribe-failed')

      const box = await page.evaluate(() => {
        const rect = (s: string) => document.querySelector(s)!.getBoundingClientRect()
        const notice = rect('.t-thread-composer__transcribe-failed')
        const composer = rect('.t-thread-composer')
        const retry = rect('[data-action="retry-transcription"]')
        const close = rect('[data-action="discard-transcription"]')
        const input = rect('textarea')
        const text = document.querySelector('.t-thread-composer__transcribe-failed .t-thread-composer__reject-text')!
        return { notice, composer, retry, close, input, vw: innerWidth, text: text.textContent, overflow: text.scrollWidth > text.clientWidth }
      })
      expect(box.text).toBe('Transcription failed')
      expect(box.overflow).toBe(false)
      // Inside the box, above the text field.
      expect(box.notice.left).toBeGreaterThanOrEqual(box.composer.left)
      expect(box.notice.right).toBeLessThanOrEqual(box.composer.right)
      expect(box.notice.bottom).toBeLessThanOrEqual(box.input.top + 1)
      // Retry and close on the notice's line, inside the window.
      expect(Math.abs(box.retry.top + box.retry.height / 2 - (box.close.top + box.close.height / 2))).toBeLessThanOrEqual(2)
      expect(box.close.right).toBeLessThanOrEqual(box.vw)
      if (shots) await page.screenshot({ path: `${shots}/dictation-failed-${viewport.name}-after.png` })

      await page.click('[data-action="retry-transcription"]')
      await page.waitForSelector('.t-thread-composer__transcribe-failed', { state: 'detached' })
      expect(await page.inputValue('textarea')).toBe('dictated words')
      const { calls } = await probe()
      expect(calls).toHaveLength(2)
      expect(calls[1]!.size).toBe(calls[0]!.size)
      await context.close()
    })
  }
})
