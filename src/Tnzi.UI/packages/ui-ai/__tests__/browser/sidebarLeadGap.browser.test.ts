// @vitest-environment node
/**
 * The sidebar section heading (`TSidebarSection`), in a real browser. Its
 * whole row but the trailing actions is the fold toggle, answering as a nav
 * row does (hover fill, radius, focus ring), with the label one font step
 * below the rows. And the space above the first section of TChatApp's sidebar content, right
 * under the pinned nav, in a real browser: the lead gap
 * (`--tnzi-ai-sidebar-lead-gap`, 4px) for the shell's own Recents and for a
 * `TSidebarSection` a page puts in `#sidebar-content` inside a wrapper, the
 * same in both; the section gap (`--tnzi-ai-sidebar-section-gap`, 12px) for a
 * section further down and for Recents under a titled nav group
 * (`fixtures/sidebar-lead-gap-page.ts`, bundled here with Vite, on the built
 * `@tnzi/ui-ai/chat`).
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`);
 * where Playwright cannot be loaded the suite is skipped and says so. With
 * `SIDEBAR_LEAD_GAP_SHOTS=<folder>` it also saves screenshots there.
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

const PAGE = `<!DOCTYPE html><html lang="en"><head>
<meta name="viewport" content="width=device-width, initial-scale=1">
<link rel="stylesheet" href="/style.css">
<style>html, body, #app { height: 100%; margin: 0 }</style>
</head><body><div id="app"></div><script type="module" src="/page.js"></script></body></html>`

let server: Server | null = null
let pageUrl = ''
let outDir = ''

describe.skipIf(!browser)(`TChatApp sidebar section heading${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-sidebar-lead-gap-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/sidebar-lead-gap-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  const shots = process.env.SIDEBAR_LEAD_GAP_SHOTS

  const open = async (which: string): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: 1280, height: 800 } })
    await page.goto(`${pageUrl}?case=${which}`)
    await page.waitForSelector('.t-sidebar-section__head')
    return page
  }

  /**
   * From the bottom of the pinned nav's last row to the top of a section's
   * heading box and to the top of its text (the label's line box), in px.
   */
  const gapAbove = (page: Page, sectionSelector: string) =>
    page.evaluate((selector) => {
      const rows = document.querySelectorAll<HTMLElement>('.t-collapsible-sidebar__nav [data-nav-item]')
      const last = rows[rows.length - 1]!.getBoundingClientRect().bottom
      const head = document.querySelector<HTMLElement>(`${selector} .t-sidebar-section__head`)!
      const text = head.querySelector<HTMLElement>('.t-sidebar-heading__label > span')!
      return {
        box: Math.round((head.getBoundingClientRect().top - last) * 100) / 100,
        text: Math.round((text.getBoundingClientRect().top - last) * 100) / 100,
      }
    }, sectionSelector)

  /** From the bottom of the element before a section to the top of its heading box, in px. */
  const gapAfterPrevious = (page: Page, sectionSelector: string, previousSelector: string) =>
    page.evaluate(
      ([selector, previous]) => {
        const head = document.querySelector<HTMLElement>(`${selector} .t-sidebar-section__head`)!
        const before = document.querySelector<HTMLElement>(previous!)!
        return Math.round((head.getBoundingClientRect().top - before.getBoundingClientRect().bottom) * 100) / 100
      },
      [sectionSelector, previousSelector],
    )

  it('opens the shell\'s own Recents with the lead gap under the pinned nav', async () => {
    const page = await open('own')
    const gap = await gapAbove(page, '.t-thread-list')
    // The nav's 1px seam, then the 4px lead gap.
    expect(gap.box).toBe(5)
    expect(gap.text).toBe(9)
    if (shots) await page.screenshot({ path: `${shots}/sidebar-lead-gap-own.png`, clip: { x: 0, y: 0, width: 320, height: 400 } })
    await page.close()
  }, 30_000)

  it('gives a page\'s first TSidebarSection in #sidebar-content the same gap, and the next one the section gap', async () => {
    const own = await open('own')
    const ownGap = await gapAbove(own, '.t-thread-list')
    await own.close()
    const page = await open('slot')
    expect(await gapAbove(page, '[data-section="sessions"]')).toEqual(ownGap)
    // The second section keeps the section gap: 12px above its heading, below the 4px under the first's rows.
    expect(await gapAfterPrevious(page, '[data-section="tasks"]', '[data-section="sessions"]')).toBe(12)
    if (shots) await page.screenshot({ path: `${shots}/sidebar-lead-gap-slot.png`, clip: { x: 0, y: 0, width: 320, height: 400 } })
    await page.close()
  }, 30_000)

  it('keeps the section gap above Recents under a titled nav group', async () => {
    const page = await open('groups')
    expect(await gapAfterPrevious(page, '.t-thread-list', '.t-collapsible-sidebar__content > .t-sidebar-nav')).toBe(12)
    await page.close()
  }, 30_000)

  it('keeps the lead gap with Recents folded', async () => {
    const page = await open('own')
    const before = await gapAbove(page, '.t-thread-list')
    await page.click('.t-thread-list .t-sidebar-heading__label')
    await page.waitForSelector('.t-thread-list.is-collapsed')
    expect(await gapAbove(page, '.t-thread-list')).toEqual(before)
    if (shots) await page.screenshot({ path: `${shots}/sidebar-lead-gap-folded.png`, clip: { x: 0, y: 0, width: 320, height: 400 } })
    await page.close()
  }, 30_000)

  /** The computed style of the element at a point of the heading row, and of the row. */
  const at = (page: Page, x: number, y: number) =>
    page.evaluate(([px, py]) => {
      const hit = document.elementFromPoint(px!, py!) as HTMLElement
      return { hit: hit.className, cursor: getComputedStyle(hit).cursor }
    }, [x, y])
  const headOf = (page: Page, selector: string) => page.locator(`${selector} .t-sidebar-section__head`)
  /** A row's look: its own box, or with `pseudo` its `::before` (the heading row's cover). */
  const rowStyle = (page: Page, selector: string, pseudo?: string) =>
    page.evaluate(([s, p]) => {
      const st = getComputedStyle(document.querySelector<HTMLElement>(s!)!, p ?? null)
      return { background: st.backgroundColor, radius: st.borderRadius, transition: st.transitionProperty, outline: st.outlineStyle }
    }, [selector, pseudo])

  it('toggles from anywhere on the heading row but its actions, with the nav row hover', async () => {
    const page = await open('slot')
    const section = '[data-section="sessions"]'
    const head = headOf(page, section)
    const label = page.locator(`${section} .t-sidebar-section__label`)
    const box = (await head.boundingBox())!
    const actions = (await page.locator(`${section} .t-sidebar-section__actions`).boundingBox())!
    // A point well right of the text, just left of the actions.
    const x = actions.x - 6
    const y = box.y + box.height / 2
    expect(await at(page, x, y)).toEqual({ hit: expect.stringContaining('t-sidebar-section__label'), cursor: 'pointer' })

    // A nav row's hover, for comparison.
    await page.hover('.t-collapsible-sidebar__nav [data-nav-item="projects"]')
    await page.waitForTimeout(250)
    const navRow = await rowStyle(page, '.t-collapsible-sidebar__nav [data-nav-item="projects"]')
    await page.mouse.move(x, y)
    await page.waitForTimeout(250)
    const hovered = await rowStyle(page, `${section} .t-sidebar-section__label`, '::before')
    expect(hovered.background).toBe(navRow.background)
    expect(hovered.background).not.toBe('rgba(0, 0, 0, 0)')
    expect(hovered.radius).toBe(navRow.radius)
    expect(hovered.transition).toContain('background')
    if (shots) await page.screenshot({ path: `${shots}/sidebar-heading-hover.png`, clip: { x: 0, y: 0, width: 320, height: 400 } })

    expect(await label.getAttribute('aria-expanded')).toBe('true')
    await page.mouse.click(x, y)
    expect(await label.getAttribute('aria-expanded')).toBe('false')
    await page.mouse.click(box.x + 3, y)
    expect(await label.getAttribute('aria-expanded')).toBe('true')

    // The action keeps its own hover and does not toggle; the row does not fill under it.
    const search = page.locator(`${section} [data-section-action="search"]`)
    await search.hover()
    await page.waitForTimeout(250)
    expect((await rowStyle(page, `${section} .t-sidebar-section__label`, '::before')).background).toBe('rgba(0, 0, 0, 0)')
    expect((await rowStyle(page, `${section} [data-section-action="search"]`)).background).toBe(navRow.background)
    await search.click()
    expect(await label.getAttribute('aria-expanded')).toBe('true')
    expect(await page.locator(`${section} .t-sidebar-section__search-input`).count()).toBe(1)
    await page.close()
  }, 30_000)

  it('rings the row on keyboard focus and toggles with Enter and Space', async () => {
    const page = await open('own')
    const label = page.locator('.t-thread-list .t-sidebar-section__label')
    await label.focus()
    expect(await label.evaluate((el) => el.matches(':focus-visible'))).toBe(true)
    expect((await rowStyle(page, '.t-thread-list .t-sidebar-section__label', '::before')).outline).toBe('solid')
    if (shots) await page.screenshot({ path: `${shots}/sidebar-heading-focus.png`, clip: { x: 0, y: 0, width: 320, height: 400 } })
    await page.keyboard.press('Enter')
    expect(await label.getAttribute('aria-expanded')).toBe('false')
    await page.keyboard.press('Space')
    expect(await label.getAttribute('aria-expanded')).toBe('true')
    await page.close()
  }, 30_000)

  it('sets the label one font step below the rows, here and in the narrow shell', async () => {
    const size = (page: Page, selector: string) => page.locator(selector).first().evaluate((el) => getComputedStyle(el).fontSize)
    const page = await open('own')
    expect(await size(page, '.t-thread-list .t-sidebar-heading__label')).toBe('13px')
    expect(await size(page, '.t-thread-list__title, .t-thread-list__row')).toBe('14px')
    await page.setViewportSize({ width: 390, height: 800 })
    await page.waitForSelector('.t-chat-app--narrow')
    expect(await page.locator('.t-chat-app--narrow').evaluate((el) => getComputedStyle(el).getPropertyValue('--tnzi-ai-sidebar-heading-font-size').trim())).toBe('15px')
    await page.close()
  }, 30_000)
})
