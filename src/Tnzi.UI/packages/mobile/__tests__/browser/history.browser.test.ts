/**
 * The page stack and the browser history, on the real engine and a real vue-router with the
 * browser's own history (`fixtures/history-page.ts`, bundled here with Vite from the built
 * `dist/`): a pushed page adds a history entry, so the browser's back returns to the page under
 * it; a page that changed its query in place keeps that address when it comes back; opening the
 * app deep in a `:path(.*)` route builds the folders under it.
 *
 * Safari's own edge swipe, which a page cannot turn off, competes with the view's swipe back for
 * the same finger. Its three outcomes are played here with real touches (CDP) and `history.back()`
 * standing in for Safari's gesture: Safari taking the finger mid-swipe (`touchcancel`), both
 * gestures finishing (one back too many, in either order), and Safari's alone. Each time the page
 * under is the same element with its scroll, nothing is mounted again, a page is always on screen,
 * and the back the browser made is not animated a second time.
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`); where either is
 * missing the suite is skipped and says so.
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

let browser: Browser | null = null
let skipReason = ''
if (!existsSync(resolve(pkgRoot, 'dist/index.js')) || !existsSync(resolve(pkgRoot, 'dist/style.css'))) {
  skipReason = 'dist/ is not built (run `pnpm build` first)'
} else {
  try {
    const playwright = (await import(/* @vite-ignore */ 'playwright' as string)) as Playwright
    browser = await playwright.chromium.launch()
  } catch (error) {
    skipReason = `Playwright with Chromium is not available here (${(error as Error).message.split('\n')[0]})`
  }
}

/** `@tnzi/ui-ai`'s back layers are built (the suite with them runs only then). */
const layersBuilt = existsSync(resolve(pkgRoot, '../ui-ai/dist/headless/back-layers.js'))

const PAGE = `<!DOCTYPE html><html lang="en"><head>
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`page stack and browser history${skipReason ? ` (skipped: ${skipReason})` : ''}`, { timeout: 20_000 }, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-history-'))
    const { build } = await import('vite')
    // One bundle per page: in a bundle of its own the back layers start before the router is
    // created, as an app does it (shared chunks of a two-entry build would run first).
    const bundle = async (entry: string, name: string) => {
      await build({
        configFile: false,
        root: pkgRoot,
        logLevel: 'silent',
        define: { 'process.env.NODE_ENV': '"production"' },
        build: {
          outDir: join(outDir, name),
          emptyOutDir: true,
          minify: false,
          lib: { entry: resolve(pkgRoot, `__tests__/browser/fixtures/${entry}`), formats: ['es'], fileName: () => `${name}.js` },
        },
      })
      return readFileSync(join(outDir, name, `${name}.js`), 'utf8')
    }
    const files: Record<string, { body: string; type: string }> = {
      '/page.js': { body: await bundle('history-page.ts', 'page'), type: 'text/javascript' },
      ...(layersBuilt ? { '/layers.js': { body: await bundle('history-layers-page.ts', 'layers'), type: 'text/javascript' } } : {}),
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
    }
    // A `layers` cookie serves the app with the back layers installed.
    server = createServer((req, res) => {
      const page = /(^|;\s*)layers=1/.test(req.headers.cookie ?? '') ? PAGE.replace('/page.js', '/layers.js') : PAGE
      const file = files[(req.url ?? '/').split('?')[0]!] ?? { body: page, type: 'text/html' }
      res.writeHead(200, { 'content-type': `${file.type}; charset=utf-8` })
      res.end(file.body)
    })
    pageUrl = await new Promise((done) => server!.listen(0, '127.0.0.1', () => done(`http://127.0.0.1:${(server!.address() as AddressInfo).port}`)))
  }, 120_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  type Api = { setQuery(v: string): boolean; back(): void; routerPath(): string; location(): string; length(): number }
  const call = <T>(page: Page, fn: (api: Api) => T) =>
    page.evaluate((source) => new Function('api', `return (${source})(api)`)((window as unknown as { shell: Api }).shell), fn.toString()) as Promise<T>

  const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1'

  /** `layers`: with `@tnzi/ui-ai`'s back layers, on an iPhone. */
  async function open(path: string, options: { layers?: boolean } = {}) {
    const context = await browser!.newContext({
      viewport: { width: 390, height: 844 },
      hasTouch: true,
      isMobile: true,
      deviceScaleFactor: 2,
      ...(options.layers ? { userAgent: IPHONE } : {}),
    })
    if (options.layers) await context.addCookies([{ name: 'layers', value: '1', url: pageUrl }])
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(`${pageUrl}${path}`)
    await page.waitForSelector('.page-current .page-content')
    await page.waitForTimeout(500)
    return { page, errors, close: () => context.close() }
  }

  /** The text of the page on screen. */
  const current = (page: Page) => page.evaluate(() => document.querySelector('.view-main > .page-current .page-content')?.textContent?.trim() ?? '')

  it('a pushed page adds a history entry; the browser back returns to the page under it', async () => {
    const { page, errors, close } = await open('/news')
    const start = await call(page, (api) => api.length())
    await page.locator('.page-current .open-story a, .page-current .open-story').first().click()
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('story 1')
    expect(await call(page, (api) => api.location())).toBe('/news/1')
    expect(await call(page, (api) => api.length())).toBe(start + 1)

    await page.goBack()
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('view=')
    expect(await call(page, (api) => api.location())).toBe('/news')
    expect(await call(page, (api) => api.routerPath())).toBe('/news')
    expect(errors).toEqual([])
    await close()
  })

  it('the view going back goes back one entry, so the browser cannot go back to the page left', async () => {
    const { page, close } = await open('/news')
    await page.locator('.page-current .open-story').first().click()
    await page.waitForTimeout(800)
    const pushed = await call(page, (api) => api.length())
    await call(page, (api) => api.back())
    await page.waitForTimeout(800)
    expect(await call(page, (api) => api.location())).toBe('/news')
    // The entry is still there to go forward to, as after any back; the length did not grow.
    expect(await call(page, (api) => api.length())).toBe(pushed)
    expect(await page.evaluate(() => (history.state as { forward?: string } | null)?.forward)).toBe('/news/1')
    await close()
  })

  it('a page that changed its query keeps that address when it comes back', async () => {
    const { page, close } = await open('/news')
    expect(await call(page, (api) => api.setQuery('x'))).toBe(true)
    await page.waitForTimeout(300)
    expect(await call(page, (api) => api.location())).toBe('/news?view=x')
    await page.locator('.page-current .open-story').first().click()
    await page.waitForTimeout(800)
    expect(await call(page, (api) => api.location())).toBe('/news/1')

    await call(page, (api) => api.back())
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('view=x')
    expect(await call(page, (api) => api.location())).toBe('/news?view=x')
    expect(await call(page, (api) => api.routerPath())).toBe('/news?view=x')

    // And again through the browser's own back.
    await page.locator('.page-current .open-story').first().click()
    await page.waitForTimeout(800)
    await page.goBack()
    await page.waitForTimeout(800)
    expect(await call(page, (api) => api.location())).toBe('/news?view=x')
    expect(await call(page, (api) => api.routerPath())).toBe('/news?view=x')
    await close()
  })

  it('opening the app deep in a :path(.*) route builds the folders under it', async () => {
    const { page, errors, close } = await open('/library/drive/a/b')
    expect(await current(page)).toContain('folder a/b')
    await call(page, (api) => api.back())
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('folder a')
    expect(await call(page, (api) => api.location())).toBe('/library/drive/a')
    await call(page, (api) => api.back())
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('library')
    expect(await call(page, (api) => api.location())).toBe('/library')
    expect(errors).toEqual([])
    await close()
  })

  // --- Safari's edge swipe ---------------------------------------------------

  type Recorder = { transitions: number; blank: number }

  /** Open a story with its comments over it, the story scrolled; returns the page. */
  async function openComments(options: { layers?: boolean } = {}) {
    const opened = await open('/news', options)
    const { page } = opened
    await page.locator('.page-current .open-story').first().click()
    await page.waitForTimeout(800)
    await page.evaluate(() => {
      const content = document.querySelector('.view-main > .page-current .page-content') as HTMLElement
      content.scrollTop = 400
    })
    // Tapped from script: a pointer click would scroll the row into view first.
    await page.evaluate(() => {
      const row = document.querySelector('.view-main > .page-current .open-comments')!
      ;((row.querySelector('a') ?? row) as HTMLElement).click()
    })
    await page.waitForTimeout(800)
    expect(await current(page)).toContain('comments 1')
    await page.evaluate(() => {
      ;(window as unknown as { story: Element | null }).story = document.querySelector('.view-main > .page-previous')
    })
    return opened
  }

  /** From now on count page transitions that start and frames with no page on screen. */
  async function record(page: Page) {
    await page.evaluate(() => {
      const rec = { transitions: 0, blank: 0 }
      ;(window as unknown as { rec: typeof rec }).rec = rec
      const view = document.querySelector('.view-main')!
      // One slide changes several classes at once: a batch with any start counts once.
      new MutationObserver((changes) => {
        const started = changes.some((change) => {
          const el = change.target as Element
          const was = (change.oldValue ?? '').split(/\s+/)
          const starts = (name: string) => el.classList.contains(name) && !was.includes(name)
          return starts('router-transition') || starts('page-transitioning')
        })
        if (started) rec.transitions += 1
      }).observe(view, { attributes: true, attributeFilter: ['class'], attributeOldValue: true, subtree: true })
      const frame = () => {
        if (!document.querySelector('.view-main > .page-current')) rec.blank += 1
        requestAnimationFrame(frame)
      }
      requestAnimationFrame(frame)
    })
  }

  const recorded = (page: Page) => page.evaluate(() => (window as unknown as { rec: Recorder }).rec)

  /** The story is back on screen as it was: the same element, its scroll, mounted once. */
  async function expectStoryAsLeft(page: Page) {
    expect(await call(page, (api) => api.location())).toBe('/news/1')
    expect(await call(page, (api) => api.routerPath())).toBe('/news/1')
    const state = await page.evaluate(() => {
      const el = document.querySelector('.view-main > .page-current')
      return {
        same: el !== null && el === (window as unknown as { story: Element | null }).story,
        scroll: (el?.querySelector('.page-content') as HTMLElement | null)?.scrollTop ?? -1,
        left: el?.getBoundingClientRect().left ?? -1,
        transform: [...document.querySelectorAll<HTMLElement>('.view-main > .page')].map(p => p.style.transform).join(''),
      }
    })
    expect(state).toEqual({ same: true, scroll: 400, left: 0, transform: '' })
    expect(await current(page)).toContain('story 1')
    const mounts = await page.evaluate(() => (window as unknown as { shell: { mounts(): Record<string, number> } }).shell.mounts())
    // The story was never mounted again. The root page two down left the document when the
    // comments were pushed (the engine keeps one page under) and is loaded again under the story.
    expect(mounts.story).toBe(1)
    expect(mounts.comments).toBe(1)
    expect(mounts.news).toBeLessThanOrEqual(2)
  }

  async function finger(page: Page) {
    const cdp = await page.context().newCDPSession(page)
    const send = (type: string, points: Array<{ x: number; y: number }>) =>
      cdp.send('Input.dispatchTouchEvent', { type: type as 'touchStart', touchPoints: points })
    return {
      start: (x: number, y: number) => send('touchStart', [{ x, y }]),
      move: (x: number, y: number) => send('touchMove', [{ x, y }]),
      end: () => send('touchEnd', []),
      cancel: () => send('touchCancel', []),
    }
  }

  it('Safari taking the finger mid-swipe: the swipe springs back, Safari\'s back lands without a second slide', async () => {
    const { page, errors, close } = await openComments()
    const touch = await finger(page)
    await touch.start(4, 400)
    for (const x of [30, 60, 90, 110]) {
      await touch.move(x, 400)
      await page.waitForTimeout(100)
    }
    await touch.cancel()
    await page.waitForTimeout(700)
    // Nothing frozen: the swipe is over, the pages are back in place.
    expect(await page.evaluate(() => (document.querySelector('.view-main') as unknown as { f7View: { router: { swipeBackActive: boolean } } }).f7View.router.swipeBackActive)).toBe(false)
    expect(await page.evaluate(() => [...document.querySelectorAll<HTMLElement>('.view-main > .page')].map(p => p.style.transform).join(''))).toBe('')
    expect(await current(page)).toContain('comments 1')

    await record(page)
    await page.evaluate(() => history.back())
    await page.waitForTimeout(900)
    await expectStoryAsLeft(page)
    expect(await recorded(page)).toEqual({ transitions: 0, blank: 0 })
    expect(errors).toEqual([])
    await close()
  })

  for (const [order, delay] of [['before', 100], ['after', 700]] as const) {
    it(`both finishing (Safari's back landing ${order} the view's swipe): one page back, not two`, async () => {
      const { page, errors, close } = await openComments()
      await record(page)
      const touch = await finger(page)
      await touch.start(4, 400)
      for (const x of [80, 160, 240, 300]) await touch.move(x, 400)
      await touch.end()
      await page.waitForTimeout(delay)
      await page.evaluate(() => history.back())
      await page.waitForTimeout(1200)
      await expectStoryAsLeft(page)
      const rec = await recorded(page)
      // The swipe's own slide only.
      expect(rec.transitions).toBe(1)
      expect(rec.blank).toBe(0)
      expect(errors).toEqual([])
      await close()
    })
  }

  it('Safari\'s back alone: the view goes back with no slide of its own', async () => {
    const { page, errors, close } = await openComments()
    await record(page)
    await page.goBack()
    await page.waitForTimeout(900)
    await expectStoryAsLeft(page)
    expect(await recorded(page)).toEqual({ transitions: 0, blank: 0 })
    expect(errors).toEqual([])
    await close()
  })

  it('the browser going back two entries at once goes back two pages, without reloading the stack', async () => {
    const { page, errors, close } = await openComments()
    await page.evaluate(() => history.go(-2))
    await page.waitForTimeout(1200)
    expect(await call(page, (api) => api.location())).toBe('/news')
    expect(await current(page)).toContain('view=')
    // The root page under is loaded again (only the page right under is kept), the stack is not rebuilt.
    const f7 = await page.evaluate(() => (document.querySelector('.view-main') as unknown as { f7View: { router: { history: string[] } } }).f7View.router.history)
    expect(f7.filter((url, i) => i === 0 || url !== f7[i - 1])).toEqual(['/news'])
    expect(await page.evaluate(() => document.querySelector('.view-main > .page-current') !== null)).toBe(true)
    expect(errors).toEqual([])
    await close()
  })

  // --- with @tnzi/ui-ai's back layers, which write the history too -----------

  it.skipIf(!layersBuilt)('with the back layers: one swipe, two backs still lands one page back, and the history stays usable', async () => {
    const { page, errors, close } = await openComments({ layers: true })
    const touch = await finger(page)
    await touch.start(4, 400)
    for (const x of [80, 160, 240, 300]) await touch.move(x, 400)
    await touch.end()
    await page.waitForTimeout(700)
    await page.evaluate(() => history.back())
    // Past the layers' quiet moment, when they clear forward history.
    await page.waitForTimeout(1500)
    await expectStoryAsLeft(page)

    // The browser's back from there reaches the page under, once.
    await page.goBack()
    await page.waitForTimeout(1200)
    expect(await call(page, (api) => api.location())).toBe('/news')
    expect(await call(page, (api) => api.routerPath())).toBe('/news')
    expect(await current(page)).toContain('view=')
    expect(errors).toEqual([])
    await close()
  })

  it.skipIf(!layersBuilt)('with the back layers: after the view\'s back the forward history is cleared and the view stays put', async () => {
    const { page, errors, close } = await open('/news', { layers: true })
    await page.locator('.page-current .open-story').first().click()
    await page.waitForTimeout(800)
    await call(page, (api) => api.back())
    await page.waitForTimeout(1500)
    expect(await call(page, (api) => api.location())).toBe('/news')
    expect(await call(page, (api) => api.routerPath())).toBe('/news')
    expect(await current(page)).toContain('view=')
    // Nothing for Safari's forward swipe to land on.
    expect(await page.evaluate(() => (window as unknown as { navigation?: { canGoForward: boolean } }).navigation?.canGoForward ?? false)).toBe(false)
    // The layers push the first entry twice on iOS: a back from the start page stays on it.
    await page.goBack()
    await page.waitForTimeout(800)
    expect(await call(page, (api) => api.location())).toBe('/news')
    expect(await current(page)).toContain('view=')
    expect(errors).toEqual([])
    await close()
  })
})
