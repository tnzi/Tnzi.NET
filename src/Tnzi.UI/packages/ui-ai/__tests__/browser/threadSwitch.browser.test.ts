// @vitest-environment node
/**
 * `TChatApp` opening another conversation, in a real browser (`fixtures/thread-switch-page.ts`).
 * The conversation scroller is sampled in every frame around the switch, at the frame's start and
 * once more right after it was painted, so a frame painted with the new transcript anywhere but at
 * its latest turn fails the test:
 * - the loading path (`openingThreadId`, then the transcript) and a direct switch both paint the
 *   new transcript at its bottom in the first frame that shows it;
 * - a run picked up after the open keeps the bottom in view while its answer streams in, in the
 *   fixture's own model and with the real `useChatThreads` against a run whose stream replays its
 *   answers so far (`fixtures/live-run-switch-page.ts`);
 * - a conversation left mid-scroll for a page and returned to is where it was left.
 *
 * Needs Chromium through Playwright, and `pnpm build` first (it reads `dist/`). Where Playwright
 * cannot be loaded (or has no browser) the suite is skipped and says so.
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

const pageHtml = (folder: string) => `<!DOCTYPE html><html lang="en"><head>
<meta name="viewport" content="width=device-width, initial-scale=1">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/${folder}/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

/** One look at the conversation scroller. */
interface Sample {
  /** `frame`: at the start of a frame; `painted`: right after that frame was painted. */
  when: 'frame' | 'painted'
  /** The thread the first message on screen belongs to, `''` when none is. */
  thread: string
  count: number
  scrollTop: number
  /** Distance from the bottom, in px. */
  fromBottom: number
}

const DESKTOP = { width: 1280, height: 800 }

describe.skipIf(!browser)(`TChatApp opening a conversation${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-thread-switch-'))
    const { build } = await import('vite')
    // One page per fixture, each in a folder of its own (their chunks import each other by relative path).
    for (const [folder, fixture] of [['switch', 'thread-switch-page.ts'], ['live', 'live-run-switch-page.ts']] as const) {
      await build({
        configFile: false,
        root: pkgRoot,
        logLevel: 'silent',
        define: { 'process.env.NODE_ENV': '"production"' },
        build: {
          outDir: join(outDir, folder),
          emptyOutDir: true,
          minify: false,
          lib: { entry: resolve(pkgRoot, `__tests__/browser/fixtures/${fixture}`), formats: ['es'], fileName: () => 'page.js' },
        },
      })
    }
    const fixed: Record<string, { body: string; type: string }> = {
      '/': { body: pageHtml('switch'), type: 'text/html' },
      '/live': { body: pageHtml('live'), type: 'text/html' },
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const path = (req.url ?? '/').split('?')[0]!
      const built = /^\/(switch|live)\/[\w.-]+\.js$/.test(path) && existsSync(join(outDir, path)) ? join(outDir, path) : null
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
    const page = await browser!.newPage({ viewport: DESKTOP })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(pageUrl)
    await page.waitForSelector('[data-message-id="a-u0"]')
    await page.waitForTimeout(300)
    return { page, errors }
  }

  /** Samples the scroller in every frame until `stop()`; the samples come back from `stop()`. */
  const record = (page: Page) =>
    page.evaluate(() => {
      const samples: Sample[] = []
      const take = (when: Sample['when']) => {
        const el = document.querySelector<HTMLElement>('.t-chat-app__thread')
        const first = el?.querySelector<HTMLElement>('[data-message-id]')
        samples.push({
          when,
          thread: first?.dataset.messageId?.split('-')[0] ?? '',
          count: el?.querySelectorAll('[data-message-id]').length ?? 0,
          scrollTop: el?.scrollTop ?? NaN,
          fromBottom: el ? el.scrollHeight - el.scrollTop - el.clientHeight : NaN,
        })
      }
      const channel = new MessageChannel()
      channel.port1.onmessage = () => take('painted')
      let running = true
      const frame = () => {
        if (!running) return
        take('frame')
        // A message posted from a frame callback is handled after that frame was painted.
        channel.port2.postMessage(null)
        requestAnimationFrame(frame)
      }
      requestAnimationFrame(frame)
      ;(window as unknown as { stopRecording: () => Sample[] }).stopRecording = () => {
        running = false
        return samples
      }
    })
  const stop = (page: Page) => page.evaluate(() => (window as unknown as { stopRecording: () => Sample[] }).stopRecording())

  /** The samples that show `thread`'s transcript, and any of them away from its bottom. */
  function shown(samples: Sample[], thread: string) {
    const ofThread = samples.filter((s) => s.thread === thread && s.count > 0)
    return { ofThread, away: ofThread.filter((s) => s.fromBottom > 2) }
  }

  const scrollThreadTo = (page: Page, top: number) =>
    page.evaluate((t) => (document.querySelector<HTMLElement>('.t-chat-app__thread')!.scrollTop = t), top)

  it('the loading path paints the opened transcript at its latest turn from its first frame', async () => {
    const { page, errors } = await open()
    // Left mid-scroll: the next conversation must not open at this offset either.
    await page.mouse.move(700, 400)
    await page.mouse.wheel(0, -1500)
    await page.waitForTimeout(300)
    await record(page)
    await page.evaluate(() => (window as unknown as { chat: { open: (id: string) => Promise<void> } }).chat.open('b'))
    await page.waitForTimeout(600)
    const { ofThread, away } = shown(await stop(page), 'b')
    expect(ofThread.length).toBeGreaterThan(0)
    expect(away).toEqual([])
    expect(errors).toEqual([])
    await page.close()
  })

  it('a direct switch paints the new transcript at its latest turn from its first frame', async () => {
    const { page, errors } = await open()
    await page.mouse.move(700, 400)
    await page.mouse.wheel(0, -1500)
    await page.waitForTimeout(300)
    await record(page)
    await page.evaluate(() => (window as unknown as { chat: { switchTo: (id: string) => void } }).chat.switchTo('b'))
    await page.waitForTimeout(600)
    const { ofThread, away } = shown(await stop(page), 'b')
    expect(ofThread.length).toBeGreaterThan(0)
    expect(away).toEqual([])
    expect(errors).toEqual([])
    await page.close()
  })

  it('a run picked up after the open keeps the bottom in view as its answer streams', async () => {
    const { page, errors } = await open()
    await record(page)
    await page.evaluate(async () => {
      const chat = (window as unknown as { chat: { open: (id: string) => Promise<void>; reattach: () => Promise<void> } }).chat
      await chat.open('c')
      await chat.reattach()
    })
    await page.waitForTimeout(300)
    const { ofThread, away } = shown(await stop(page), 'c')
    expect(ofThread.length).toBeGreaterThan(0)
    expect(away).toEqual([])
    expect(errors).toEqual([])
    await page.close()
  })

  it('opening a conversation whose run is live paints it at its latest turn while the run is picked up and streams', async () => {
    const page = await browser!.newPage({ viewport: DESKTOP })
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(`${pageUrl}live`)
    type LiveChat = { chat: { ready: () => Promise<void>; open: (id: string) => Promise<void> } }
    await page.evaluate(() => (window as unknown as LiveChat).chat.ready())
    await page.evaluate(() => (window as unknown as LiveChat).chat.open('a'))
    await page.waitForSelector('[data-message-id="a-u0"]')
    await page.mouse.move(700, 400)
    await page.mouse.wheel(0, -800)
    await page.waitForTimeout(300)
    await record(page)
    await page.evaluate(() => void (window as unknown as LiveChat).chat.open('live'))
    // The transcript, then the run's catch-up (answers already stored, questions handed to it), then its live answer.
    await page.waitForSelector('.t-thread-message .t-stream-markdown')
    await page.waitForTimeout(1200)
    const samples = await stop(page)
    const { ofThread, away } = shown(samples, 'live')
    expect(ofThread.length).toBeGreaterThan(0)
    expect(away).toEqual([])
    // The catch-up was reconciled with the stored transcript: one row per message, the live answer last.
    const ids = await page.evaluate(() => Array.from(document.querySelectorAll<HTMLElement>('[data-message-id]'), (el) => el.dataset.messageId))
    expect(new Set(ids).size).toBe(ids.length)
    expect(ids.slice(0, 13)).toEqual(Array.from({ length: 13 }, (_, i) => (i % 2 ? `live-a${(i - 1) / 2}` : `live-u${i / 2}`)))
    expect(ids).toHaveLength(14)
    expect(errors).toEqual([])
    await page.close()
  })

  it('a conversation left mid-scroll for a page comes back where it was', async () => {
    const { page, errors } = await open()
    await scrollThreadTo(page, 1200)
    await page.waitForTimeout(200)
    await page.evaluate(() => (window as unknown as { chat: { showPage: () => void } }).chat.showPage())
    await page.waitForSelector('.fixture-page')
    await page.evaluate(() => (window as unknown as { chat: { showChat: () => void } }).chat.showChat())
    await page.waitForSelector('[data-message-id="a-u0"]')
    await page.waitForTimeout(300)
    const top = await page.evaluate(() => document.querySelector<HTMLElement>('.t-chat-app__thread')!.scrollTop)
    expect(Math.abs(top - 1200)).toBeLessThan(2)
    expect(errors).toEqual([])
    await page.close()
  })
})
