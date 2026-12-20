// @vitest-environment node
/**
 * The back layers next to a real vue-router on the browser's own history
 * (`fixtures/back-layers-router-page.ts`, bundled from the sources). The layers start before the
 * router, so the first entry is theirs to touch first; vue-router must still write its own state
 * there and keep it: the position it tells a back from a forward by, and the neighbours. So on a
 * phone width (where the layers keep a model of the history from the start and clear forward
 * history after each back) and on a desktop width (where they start with the first layer opened),
 * a `popstate` reaches vue-router's listener with its direction and delta, and a guard that refuses
 * a browser back brings the address back.
 *
 * Needs Chromium through Playwright; where it cannot be loaded the suite is skipped and says so.
 */
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import { createServer, type Server } from 'node:http'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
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
try {
  const playwright = (await import(/* @vite-ignore */ 'playwright' as string)) as Playwright
  browser = await playwright.chromium.launch()
} catch (error) {
  skipReason = `Playwright with Chromium is not available here (${(error as Error).message.split('\n')[0]})`
}

const PAGE = `<!DOCTYPE html><html lang="en"><head><meta name="viewport" content="width=device-width, initial-scale=1"></head>
<body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

interface Api {
  push(path: string): Promise<unknown>
  refuse(path: string | null): void
  openLayer(): void
  closeLayer(): void
  pops(): Array<{ to: string; from: string; direction: string; delta: number | null }>
  path(): string
  ready(): Promise<boolean>
}

describe.skipIf(!browser)(`back layers and vue-router's history state${skipReason ? ` (skipped: ${skipReason})` : ''}`, { timeout: 30_000 }, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-back-layers-router-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/back-layers-router-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const script = readFileSync(join(outDir, 'page.js'), 'utf8')
    // Every other address is the app (a single-page app's fallback).
    server = createServer((req, res) => {
      const isScript = (req.url ?? '/').split('?')[0] === '/page.js'
      res.writeHead(200, { 'content-type': `${isScript ? 'text/javascript' : 'text/html'}; charset=utf-8` })
      res.end(isScript ? script : PAGE)
    })
    pageUrl = await new Promise((done) => server!.listen(0, '127.0.0.1', () => done(`http://127.0.0.1:${(server!.address() as AddressInfo).port}`)))
  }, 120_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  const call = <T>(page: Page, fn: (api: Api) => T) =>
    page.evaluate((source) => new Function('api', `return (${source})(api)`)((window as unknown as { api: Api }).api), fn.toString()) as Promise<T>

  /** Longer than the layers wait after a back before clearing forward history. */
  const still = (page: Page) => page.waitForTimeout(700)

  async function open(width: number) {
    const context = await browser!.newContext({ viewport: { width, height: 800 } })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(`${pageUrl}/a`)
    await call(page, (api) => api.ready())
    return { page, errors, close: () => context.close() }
  }

  const routerState = (page: Page) =>
    page.evaluate(() => {
      const { __tnziBackLayer: marker, ...rest } = (history.state ?? {}) as Record<string, unknown>
      return { marker: marker !== undefined, ...rest }
    })

  for (const [shell, width, layerFirst] of [['phone', 390, false], ['desktop', 1280, true]] as const) {
    it(`${shell}: vue-router keeps its state, and a back reaches it with its direction and delta`, async () => {
      const { page, errors, close } = await open(width)
      if (layerFirst) {
        // On a wide screen the layers start with the first one opened (here, closed again).
        await call(page, (api) => api.openLayer())
        await page.waitForTimeout(100)
        await call(page, (api) => api.closeLayer())
        await page.waitForTimeout(200)
      }
      expect(await routerState(page)).toMatchObject({ marker: true, position: expect.any(Number), current: '/a' })
      await call(page, (api) => api.push('/b'))
      await call(page, (api) => api.push('/c'))
      const top = (await routerState(page)) as { position: number }
      expect(top).toMatchObject({ marker: true, current: '/c', back: '/b' })

      await page.goBack()
      await still(page)
      expect(await call(page, (api) => api.path())).toBe('/b')
      expect((await call(page, (api) => api.pops())).at(-1)).toEqual({ to: '/b', from: '/c', direction: 'back', delta: -1 })
      expect(await routerState(page)).toMatchObject({ marker: true, position: top.position - 1, current: '/b', back: '/a' })

      await page.goBack()
      await still(page)
      expect((await call(page, (api) => api.pops())).at(-1)).toEqual({ to: '/a', from: '/b', direction: 'back', delta: -1 })
      await page.goForward()
      await still(page)
      if (shell === 'desktop') {
        // Forward history is cleared only on a phone width.
        expect((await call(page, (api) => api.pops())).at(-1)).toEqual({ to: '/b', from: '/a', direction: 'forward', delta: 1 })
      }
      expect(errors).toEqual([])
      await close()
    })

    it(`${shell}: a guard that refuses the browser's back brings the address back`, async () => {
      const { page, errors, close } = await open(width)
      if (layerFirst) {
        await call(page, (api) => api.openLayer())
        await page.waitForTimeout(100)
        await call(page, (api) => api.closeLayer())
        await page.waitForTimeout(200)
      }
      await call(page, (api) => api.push('/b'))
      await call(page, (api) => api.push('/c'))
      await call(page, (api) => api.refuse('/b'))
      await page.goBack()
      await still(page)
      expect(await call(page, (api) => api.path())).toBe('/c')
      expect(await page.evaluate(() => location.pathname)).toBe('/c')
      // And the history under it is still the app's: once the guard lets it, back reaches /b.
      await call(page, (api) => api.refuse(null))
      await page.goBack()
      await still(page)
      expect(await call(page, (api) => api.path())).toBe('/b')
      expect(await page.evaluate(() => location.pathname)).toBe('/b')
      expect(errors).toEqual([])
      await close()
    })
  }
})
