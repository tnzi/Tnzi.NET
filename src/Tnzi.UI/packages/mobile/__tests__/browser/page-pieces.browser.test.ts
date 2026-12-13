// @vitest-environment node
/**
 * The page pieces in a real browser, on the real engine (`fixtures/page-pieces-page.ts`, bundled
 * here with Vite from the built `dist/`), on a phone-sized iOS screen:
 *
 * - a drawer app's root page with a large title, a menu button, pull to refresh and a searchbar
 *   under the title: the large title shows, collapses into the bar on scroll, the searchbar sits
 *   under it, and pulling down refreshes;
 * - back links name the page underneath, and a page reached deeper names its own parent;
 * - the ⓘ beside a list title opens its note in a popover;
 * - an input's stacked label stays readable on the dark list, and a row's ⓘ does not move its
 *   switch out of line with the switches of rows without one;
 * - a sheet's bar: Cancel closes the sheet, the bold confirm only reports, Done alone closes it,
 *   and the viewer shape puts Done on the left with the actions on the right.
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

// A variable, not a literal: Vite resolves a literal specifier when it transforms this file,
// so a machine without Playwright would fail the whole file instead of skipping it.
const PLAYWRIGHT = 'playwright'
let browser: Browser | null = null
let skipReason = ''
if (!existsSync(resolve(pkgRoot, 'dist/index.js')) || !existsSync(resolve(pkgRoot, 'dist/style.css'))) {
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
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

/** WCAG contrast of a CSS colour (alpha blended over `bg`) against the opaque `bg`. */
function contrast(fg: string, bg: string): number {
  const parse = (c: string) => (c.match(/[\d.]+/g) ?? []).map(Number)
  const [br, bgG, bb] = parse(bg)
  const [fr, fgG, fb, fa = 1] = parse(fg)
  const mix = (f: number, b: number) => f * fa + b * (1 - fa)
  const lum = (r: number, g: number, b: number) => {
    const ch = (v: number) => {
      const s = v / 255
      return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
    }
    return 0.2126 * ch(r) + 0.7152 * ch(g) + 0.0722 * ch(b)
  }
  const a = lum(mix(fr!, br!), mix(fgG!, bgG!), mix(fb!, bb!))
  const b = lum(br!, bgG!, bb!)
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)
}

let server: Server | null = null
let pageUrl = ''
let outDir = ''

interface PiecesState {
  refreshes: number
  opened: Record<string, boolean>
  events: string[]
}

describe.skipIf(!browser)(`page pieces on the engine${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-mobile-pieces-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/page-pieces-page.ts'), formats: ['es'], fileName: () => 'page.js' },
      },
    })
    const files: Record<string, { body: string; type: string }> = {
      '/': { body: PAGE, type: 'text/html' },
      '/page.js': { body: readFileSync(join(outDir, 'page.js'), 'utf8'), type: 'text/javascript' },
      '/style.css': { body: readFileSync(resolve(pkgRoot, 'dist/style.css'), 'utf8'), type: 'text/css' },
    }
    server = createServer((req, res) => {
      const file = files[(req.url ?? '/').split('?')[0]!]
      if (!file) {
        res.writeHead(404).end()
        return
      }
      res.writeHead(200, { 'content-type': `${file.type}; charset=utf-8` })
      res.end(file.body)
    })
    pageUrl = await new Promise((done) => server!.listen(0, '127.0.0.1', () => done(`http://127.0.0.1:${(server!.address() as AddressInfo).port}/`)))
  }, 120_000)

  afterAll(async () => {
    await browser?.close()
    await new Promise((done) => (server ? server.close(done) : done(undefined)))
    if (outDir) rmSync(outDir, { recursive: true, force: true })
  })

  async function open(theme: 'ios' | 'md' = 'ios') {
    const context = await browser!.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 })
    const page = await context.newPage()
    const errors: string[] = []
    page.on('pageerror', (error) => errors.push(error.message))
    await page.goto(theme === 'md' ? `${pageUrl}?theme=md` : pageUrl)
    await page.waitForFunction(() => 'pieces' in window && document.querySelector('.page-current .title-large-text') !== null)
    await settle(page)
    const cdp = await context.newCDPSession(page)
    return { page, errors, cdp, close: () => context.close() }
  }

  async function settle(page: Page) {
    await page.waitForTimeout(100)
    await page.waitForFunction(() => document.getAnimations().length === 0)
    await page.waitForTimeout(100)
  }

  const read = (page: Page) => page.evaluate(() => (window as unknown as { pieces: { state: () => PiecesState } }).pieces.state())

  /** The back link's visible text on the page on screen ('' for an arrow alone). */
  const backText = (page: Page) =>
    page.evaluate(() => {
      const back = document.querySelector('.page-current .navbar .left .back')
      return back ? (back.textContent ?? '').trim() : null
    })

  async function push(page: Page, rowClass: string) {
    await page.click(`.page-current .${rowClass} a`)
    await page.waitForTimeout(50)
    await settle(page)
  }

  it('root page: large title over a searchbar, menu button, collapses on scroll, pull to refresh', async () => {
    const { page, errors, cdp, close } = await open()
    try {
      const layout = await page.evaluate(() => {
        const current = document.querySelector('.page-current')!
        const navbar = document.querySelector('.navbar-current, .page-current .navbar')!
        const large = navbar.querySelector('.title-large-text')!.getBoundingClientRect()
        const search = current.querySelector('.root-search')!.getBoundingClientRect()
        return {
          navbarLarge: navbar.classList.contains('navbar-large'),
          largeText: navbar.querySelector('.title-large-text')!.textContent?.trim(),
          largeVisible: large.height > 20 && large.top >= 0,
          searchBelowTitle: search.top >= large.bottom - 1,
          menuButton: !!navbar.querySelector('.tnzi-mobile-page__menu'),
          ptr: current.querySelector('.page-content')!.classList.contains('ptr-content'),
        }
      })
      expect(layout).toEqual({ navbarLarge: true, largeText: 'Inbox', largeVisible: true, searchBelowTitle: true, menuButton: true, ptr: true })

      // Pull to refresh with a finger from the top of the content.
      const x = 195
      const y = 220
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] })
      for (let i = 1; i <= 20; i++) {
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x, y: y + i * 12 }] })
        await new Promise((done) => setTimeout(done, 16))
      }
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
      await page.waitForTimeout(600)
      expect((await read(page)).refreshes).toBe(1)
      await settle(page)

      // Scrolling the content collapses the large title into the bar.
      await page.evaluate(() => {
        const content = document.querySelector<HTMLElement>('.page-current .page-content')!
        content.scrollTop = 300
        content.dispatchEvent(new Event('scroll'))
      })
      await page.waitForTimeout(200)
      const collapsed = await page.evaluate(() => document.querySelector('.navbar-current, .page-current .navbar')!.classList.contains('navbar-large-collapsed'))
      expect(collapsed).toBe(true)
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it('back links name the page underneath', async () => {
    const { page, errors, close } = await open()
    try {
      await push(page, 'to-settings')
      expect(await backText(page)).toBe('Inbox')
      await push(page, 'to-privacy')
      expect(await backText(page)).toBe('Settings')
      await page.click('.page-current .navbar .left .back')
      await settle(page)
      expect(await backText(page)).toBe('Inbox')
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it('the ⓘ beside a list title opens its note in a popover', async () => {
    const { page, errors, close } = await open()
    try {
      await page.click('.page-current .tnzi-mobile-list__tip .tnzi-mobile-info-tip__button')
      await page.waitForSelector('.tnzi-mobile-info-tip__popover.modal-in')
      await settle(page)
      const popover = await page.evaluate(() => {
        const el = document.querySelector('.tnzi-mobile-info-tip__popover.modal-in')!
        const box = el.getBoundingClientRect()
        return {
          text: el.textContent?.trim(),
          onScreen: box.width > 50 && box.top >= 0 && box.bottom <= window.innerHeight,
          // Moved out of the row to the shell root by the engine, not drawn open where it was mounted.
          atShellRoot: el.parentElement?.classList.contains('framework7-root'),
        }
      })
      expect(popover).toEqual({ text: 'Mail older than 30 days is archived.', onScreen: true, atShellRoot: true })
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it('the ⓘ opens without the app root\'s DOM helper (an app bundling two copies of it)', async () => {
    const { page, errors, close } = await open()
    try {
      // With two copies, the app root's wrapper cannot append the popover's
      // own wrapper and throws this; the popover must not go through it.
      await page.evaluate(() => {
        const app = (document.querySelector('.framework7-root') as unknown as { f7: { $el: { append: () => never } } }).f7
        app.$el.append = () => {
          throw new TypeError("Failed to execute 'appendChild' on 'Node': parameter 1 is not of type 'Node'.")
        }
      })
      await page.click('.page-current .tnzi-mobile-list__tip .tnzi-mobile-info-tip__button')
      await page.waitForSelector('.framework7-root > .tnzi-mobile-info-tip__popover.modal-in')
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it('sheet bars: editor, picker and viewer', async () => {
    const { page, errors, close } = await open()
    try {
      // Editor: Save only reports, Cancel closes.
      await page.click('.page-current .open-editor')
      await page.waitForSelector('.sheet-editor.modal-in')
      await settle(page)
      expect(await page.textContent('.sheet-editor .tnzi-mobile-sheet-bar__title')).toBe('New mailbox')
      const weight = await page.evaluate(() => getComputedStyle(document.querySelector('.sheet-editor .tnzi-mobile-sheet-bar__confirm')!).fontWeight)
      expect(Number(weight)).toBeGreaterThanOrEqual(600)
      await page.click('.sheet-editor .tnzi-mobile-sheet-bar__confirm')
      await page.waitForTimeout(100)
      expect((await read(page)).opened.editor).toBe(true)
      await page.click('.sheet-editor .tnzi-mobile-sheet-bar__cancel')
      await page.waitForSelector('.sheet-editor.modal-in', { state: 'detached' }).catch(() => undefined)
      await settle(page)
      let state = await read(page)
      expect(state.opened.editor).toBe(false)
      expect(state.events).toEqual(['editor:confirm', 'editor:cancel'])

      // Picker: Done on the right closes.
      await page.click('.page-current .open-picker')
      await page.waitForSelector('.sheet-picker.modal-in')
      await settle(page)
      const pickerDone = await page.evaluate(() => {
        const bar = document.querySelector('.sheet-picker .tnzi-mobile-sheet-bar')!.getBoundingClientRect()
        const done = document.querySelector('.sheet-picker .tnzi-mobile-sheet-bar__close')!.getBoundingClientRect()
        return done.left > bar.left + bar.width / 2
      })
      expect(pickerDone).toBe(true)
      await page.click('.sheet-picker .tnzi-mobile-sheet-bar__close')
      await settle(page)
      expect((await read(page)).opened.picker).toBe(false)

      // Viewer: Done on the left, the share action on the right.
      await page.click('.page-current .open-viewer')
      await page.waitForSelector('.sheet-viewer.modal-in')
      await settle(page)
      const viewer = await page.evaluate(() => {
        const bar = document.querySelector('.sheet-viewer .tnzi-mobile-sheet-bar')!.getBoundingClientRect()
        const done = document.querySelector('.sheet-viewer .tnzi-mobile-sheet-bar__close')!.getBoundingClientRect()
        const share = document.querySelector('.sheet-viewer .viewer-share')!.getBoundingClientRect()
        return { doneLeft: done.right < bar.left + bar.width / 2, shareRight: share.left > bar.left + bar.width / 2 }
      })
      expect(viewer).toEqual({ doneLeft: true, shareRight: true })
      await page.click('.sheet-viewer .tnzi-mobile-sheet-bar__close')
      await settle(page)
      state = await read(page)
      expect(state.opened.viewer).toBe(false)
      expect(state.events).toEqual(['editor:confirm', 'editor:cancel', 'picker:close', 'viewer:close'])
      expect(errors).toEqual([])
    } finally {
      await close()
    }
  }, 30_000)

  it.each(['ios', 'md'] as const)('a stacked input label is readable in dark mode, on a page and in a sheet (%s)', async (theme) => {
    const { page, close } = await open(theme)
    try {
      if (theme === 'ios') {
        // Light mode is as before: black like the row titles.
        const light = await page.evaluate(() => getComputedStyle(document.querySelector('.page-current .name-input .item-label')!).color)
        expect(light).toBe('rgb(0, 0, 0)')
      }
      // The page text token set to a light-mode colour must not reach the labels: they take
      // the list's own text colour, as the row titles do.
      await page.evaluate(() => {
        document.documentElement.classList.add('dark')
        document.documentElement.style.setProperty('--tnzi-mobile-text', 'rgb(51, 54, 57)')
      })
      await page.click('.page-current .open-editor')
      await page.waitForSelector('.sheet-editor.modal-in')
      await page.focus('.sheet-editor .sheet-input input')
      await settle(page)
      const colours = await page.evaluate(() =>
        ['.page-current .name-input', '.sheet-editor .sheet-input'].map((field) => {
          const label = document.querySelector(`${field} .item-label`)!
          let el: Element | null = label
          let bg = 'rgba(0, 0, 0, 0)'
          while (el) {
            bg = getComputedStyle(el).backgroundColor
            if (bg !== 'rgba(0, 0, 0, 0)' && bg !== 'transparent') break
            el = el.parentElement
          }
          return { field, text: getComputedStyle(label).color, bg }
        }),
      )
      for (const { text, bg } of colours) expect(contrast(text, bg)).toBeGreaterThanOrEqual(4.5)
    } finally {
      await close()
    }
  }, 30_000)

  it("a row's ⓘ keeps its switch in line with the other rows' switches", async () => {
    const { page, close } = await open()
    try {
      const edges = await page.evaluate(() => {
        const right = (row: string) => Math.round(document.querySelector(`.page-current .${row} .tnzi-mobile-toggle`)!.getBoundingClientRect().right)
        const tip = document.querySelector('.page-current .switch-tip .tnzi-mobile-list-item__tip')!.getBoundingClientRect()
        // A title too long for the row ends in an ellipsis before its ⓘ, which stays whole before the switch.
        const longTip = document.querySelector('.page-current .switch-long .tnzi-mobile-list-item__tip')!.getBoundingClientRect()
        const longToggle = document.querySelector('.page-current .switch-long .tnzi-mobile-toggle')!.getBoundingClientRect()
        return {
          plain: right('switch-plain'),
          tipped: right('switch-tip'),
          long: right('switch-long'),
          tipShown: tip.width > 0,
          longTipBeforeSwitch: longTip.width > 0 && longTip.right <= longToggle.left,
        }
      })
      expect(edges.tipShown).toBe(true)
      expect(edges.tipped).toBe(edges.plain)
      expect(edges.long).toBe(edges.plain)
      expect(edges.longTipBeforeSwitch).toBe(true)
    } finally {
      await close()
    }
  }, 30_000)

  it('a small button keeps a 44 px touch target', async () => {
    const { page, close } = await open()
    try {
      const sizes = await page.evaluate(() => {
        const target = document.querySelector('.page-current .open-viewer')!.closest('.tnzi-mobile-button-target')!.getBoundingClientRect()
        const button = document.querySelector('.page-current .open-viewer .tnzi-mobile-button')!.getBoundingClientRect()
        const medium = document.querySelector('.page-current .open-editor')!.getBoundingClientRect()
        return { target: Math.round(target.height), button: Math.round(button.height), medium: Math.round(medium.height) }
      })
      expect(sizes).toEqual({ target: 44, button: 32, medium: 44 })
    } finally {
      await close()
    }
  }, 30_000)
})
