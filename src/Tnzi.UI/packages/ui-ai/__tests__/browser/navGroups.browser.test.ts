// @vitest-environment node
/**
 * The person's own groups and hidden entries in a `TSidebarNav`, in a real
 * browser with a real mouse and keyboard: an entry dragged into a group of
 * theirs, a group dragged below another (the groups slide, it settles, then
 * `group-reorder`), never past More, Escape, reduced motion; the menus by
 * right click and by Shift+F10 / the context-menu key on a focused row (the
 * "Move to" and "Hidden" submenus flying out on hover and opened with the
 * keys, or in the menu's place on a touch screen; Hide, the group menu, New
 * group); the hidden entries never drawn
 * (`fixtures/nav-groups-page.ts`, bundled here with Vite, on the built
 * `@tnzi/ui-ai/components`).
 *
 * Needs Chromium through Playwright and `pnpm build` first (it reads `dist/`);
 * where Playwright cannot be loaded the suite is skipped and says so. With
 * `NAV_GROUPS_SHOTS=<folder>` it also saves screenshots there.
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

describe.skipIf(!browser)(`TSidebarNav groups and hidden entries${skipReason ? ` (skipped: ${skipReason})` : ''}`, () => {
  beforeAll(async () => {
    outDir = mkdtempSync(join(tmpdir(), 'tnzi-nav-groups-'))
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
        lib: { entry: resolve(pkgRoot, '__tests__/browser/fixtures/nav-groups-page.ts'), formats: ['es'], fileName: () => 'page.js' },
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
  interface Box { x: number; y: number; width: number; height: number }

  const open = async (options: { reduced?: boolean; dark?: boolean } = {}): Promise<Page> => {
    const page = await browser!.newPage({ viewport: { width: 1024, height: 640 } })
    if (options.reduced) await page.emulateMedia({ reducedMotion: 'reduce' })
    await page.goto(pageUrl + (options.dark ? '?dark' : ''))
    await page.waitForSelector('[data-nav-item="files"]')
    return page
  }
  const box = async (page: Page, selector: string): Promise<Box> => (await page.locator(selector).boundingBox())!
  const item = (id: string) => `[data-nav-item="${id}"]`
  const group = (id: string) => `[data-nav-group="${id}"]`
  const toggle = (id: string) => `[data-nav-group="${id}"] [data-nav-toggle]`
  const groupOrder = (page: Page) => page.evaluate(() => [...document.querySelectorAll<HTMLElement>('[data-nav-group]')].map((el) => el.dataset.navGroup))
  const itemsOf = (page: Page, id: string) =>
    page.evaluate((g) => [...document.querySelectorAll<HTMLElement>(`[data-nav-group="${g}"] [data-nav-item]`)].map((el) => el.dataset.navItem), id)
  const events = (page: Page) => page.evaluate(() => (window as unknown as { events: unknown[] }).events)
  const wait = (ms: number) => new Promise((done) => setTimeout(done, ms))
  const shots = process.env.NAV_GROUPS_SHOTS

  /** Presses on the middle of a row (an entry or a group's) and moves the mouse past the drag threshold. */
  const pick = async (page: Page, selector: string): Promise<{ x: number; y: number }> => {
    const from = await box(page, selector)
    const x = from.x + 60
    const y = from.y + from.height / 2
    await page.mouse.move(x, y)
    await page.mouse.down()
    await page.mouse.move(x, y + 6, { steps: 3 })
    return { x, y }
  }

  it('draws the groups after the top run and before More, the empty one and the hidden entries not at all', async () => {
    const page = await open()
    expect(await groupOrder(page)).toEqual(['top', 'work', 'home', 'more'])
    expect(await page.locator(item('billing')).count()).toBe(0)
    expect(await page.locator('.t-sidebar-nav').textContent()).not.toContain('Hidden')
    // A group of the person's own looks like More: a row of the run, same height, icon, label, chevron.
    const work = await box(page, toggle('work'))
    const more = await box(page, toggle('more'))
    expect(work.height).toBeCloseTo(more.height, 0)
    expect(await page.locator(`${toggle('work')} svg`).count()).toBe(2)
    if (shots) await page.screenshot({ path: `${shots}/nav-groups.png`, clip: { x: 0, y: 0, width: 320, height: 520 } })
    await page.close()
  }, 30_000)

  it('drags an entry from the top run into a group of the person’s own', async () => {
    const page = await open()
    const schedules = await box(page, item('schedules'))
    const pitch = (await box(page, item('files'))).y - (await box(page, item('projects'))).y
    const start = await pick(page, item('agents'))
    // Read with Agents taken out, everything below it is a pitch higher: past
    // the middle of Schedules there, above Home's row.
    await page.mouse.move(start.x, schedules.y + schedules.height - pitch - 3, { steps: 12 })
    await wait(300)
    await page.mouse.up()
    await wait(400)
    expect(await events(page)).toEqual([['reorder', { itemId: 'agents', fromGroupId: 'top', toGroupId: 'work', index: 2 }]])
    expect(await itemsOf(page, 'work')).toEqual(['skills', 'schedules', 'agents'])
    await page.close()
  }, 30_000)

  it('drags a group below the next: the next slides up, it settles, then group-reorder; never past More', async () => {
    const page = await open()
    const work = await box(page, group('work'))
    const home = await box(page, group('home'))
    const more = await box(page, toggle('more'))
    const start = await pick(page, toggle('work'))
    await page.mouse.move(start.x, more.y + more.height + 120, { steps: 14 })
    await wait(300)
    // Lifted, kept above More however far the pointer goes.
    const lifted = await box(page, group('work'))
    expect(lifted.y + lifted.height).toBeLessThan(more.y + 4)
    expect(await page.locator(group('work')).evaluate((el) => getComputedStyle(el).boxShadow)).not.toBe('none')
    // Home slid up into the place Work left.
    expect((await box(page, group('home'))).y).toBeCloseTo(work.y, 0)
    expect((await box(page, toggle('more'))).y).toBeCloseTo(more.y, 0)
    if (shots) await page.screenshot({ path: `${shots}/nav-group-drag.png`, clip: { x: 0, y: 0, width: 320, height: 520 } })
    await page.mouse.up()
    await wait(60)
    expect(await events(page)).toEqual([])
    await wait(400)
    expect(await events(page)).toEqual([['group-reorder', { groupId: 'work', index: 1 }]])
    expect(await groupOrder(page)).toEqual(['top', 'home', 'work', 'more'])
    // It sits where its slot opened, and the release did not fold it.
    expect((await box(page, group('work'))).y).toBeCloseTo(work.y + home.height + (home.y - (work.y + work.height)), 0)
    expect(await page.locator(toggle('work')).getAttribute('aria-expanded')).toBe('true')
    await page.close()
  }, 30_000)

  it('Escape puts a dragged group back; reduced motion moves it without animation or scale', async () => {
    const page = await open()
    const start = await pick(page, toggle('home'))
    await page.mouse.move(start.x, (await box(page, toggle('work'))).y, { steps: 8 })
    await wait(250)
    await page.keyboard.press('Escape')
    await wait(400)
    await page.mouse.up()
    expect(await events(page)).toEqual([])
    expect(await page.evaluate(() => [...document.querySelectorAll<HTMLElement>('[data-nav-sortable]')].map((el) => el.style.transform).filter(Boolean))).toEqual([])
    await page.close()

    const reduced = await open({ reduced: true })
    const top = await box(reduced, toggle('work'))
    const at = await pick(reduced, toggle('home'))
    await reduced.mouse.move(at.x, top.y + 2, { steps: 8 })
    await wait(30)
    expect(await reduced.locator(group('work')).evaluate((el) => getComputedStyle(el).transitionDuration)).toBe('0s')
    expect(await reduced.locator(group('home')).evaluate((el) => el.style.transform)).not.toContain('scale')
    await reduced.mouse.up()
    await wait(30)
    expect(await events(reduced)).toEqual([['group-reorder', { groupId: 'home', index: 0 }]])
    await reduced.close()
  }, 30_000)

  it('flies Move to out beside the menu on hover, as the account menu does, and hides an entry', async () => {
    const page = await open()
    await page.locator(item('files')).click({ button: 'right' })
    const menu = page.locator('[data-context-menu]')
    const moveTo = menu.locator('[data-nav-move-to]')
    expect(await moveTo.getAttribute('aria-haspopup')).toBe('menu')
    expect(await menu.locator('[data-nav-move="later"]').count()).toBe(0)
    // Resting the pointer on it opens it: no click.
    await moveTo.hover()
    const flyout = page.locator('[data-menu-submenu-panel="nav-move-to"]')
    await flyout.waitFor()
    expect(await moveTo.getAttribute('aria-expanded')).toBe('true')
    const listed = await flyout.locator('[data-nav-move]').allTextContents()
    expect(listed.map((s) => s.trim())).toEqual(['Top', 'Work', 'Home', 'Later', 'More'])
    // Beside the menu, its first row level with Move to, and the menu unchanged under it.
    const menuBox = await box(page, '[data-context-menu]')
    const flyoutBox = await box(page, '[data-menu-submenu-panel="nav-move-to"]')
    const triggerBox = await box(page, '[data-context-menu] [data-nav-move-to]')
    const firstBox = await box(page, '[data-menu-submenu-panel="nav-move-to"] [data-nav-move="top"]')
    expect(flyoutBox.x >= menuBox.x + menuBox.width - 1 || flyoutBox.x + flyoutBox.width <= menuBox.x + 1).toBe(true)
    expect(Math.abs(firstBox.y - triggerBox.y)).toBeLessThan(3)
    expect(await menu.locator('[data-nav-move="up"]').isVisible()).toBe(true)
    // The current group is checked.
    expect(await flyout.locator('[data-nav-move="top"] .t-popover-menu__item-check').count()).toBe(1)
    if (shots) await page.screenshot({ path: `${shots}/nav-move-to.png`, clip: { x: 0, y: 0, width: 420, height: 520 } })
    // Across to it diagonally (over Hide, below) and pick a group.
    const target = await box(page, '[data-menu-submenu-panel="nav-move-to"] [data-nav-move="later"]')
    await page.mouse.move(target.x + 20, target.y + target.height / 2, { steps: 8 })
    await page.mouse.click(target.x + 20, target.y + target.height / 2)
    await wait(100)
    expect(await groupOrder(page)).toEqual(['top', 'work', 'home', 'later', 'more'])

    // Resting on another row closes it.
    await page.locator(item('projects')).click({ button: 'right' })
    await menu.locator('[data-nav-move-to]').hover()
    await flyout.waitFor()
    await menu.locator('[data-nav-move="up"]').hover()
    await flyout.waitFor({ state: 'detached' })

    await page.locator('[data-context-menu] [data-nav-hide]').click()
    await wait(100)
    expect(await events(page)).toEqual([
      ['reorder', { itemId: 'files', fromGroupId: 'top', toGroupId: 'later', index: 0 }],
      ['reorder', { itemId: 'projects', fromGroupId: 'top', toGroupId: 'hidden', index: 2 }],
    ])
    expect(await page.locator(item('projects')).count()).toBe(0)
    await page.close()
  }, 30_000)

  it('lists the hidden entries checked in a Hidden submenu of every menu; unchecking one shows it at the end of More', async () => {
    const page = await open()
    const menu = page.locator('[data-context-menu]')
    const hidden = page.locator('[data-menu-submenu-panel="nav-hidden"]')
    for (const target of [item('files'), toggle('work'), toggle('more'), item('new')]) {
      await page.locator(target).click({ button: 'right' })
      await menu.locator('[data-nav-hidden]').hover()
      await hidden.waitFor()
      expect((await hidden.locator('[data-nav-show]').allTextContents()).map((s) => s.trim())).toEqual(['Billing', 'Archive'])
      expect(await hidden.locator('[role="menuitemcheckbox"][aria-checked="true"] .t-popover-menu__item-check').count()).toBe(2)
      await page.keyboard.press('Escape')
      await page.keyboard.press('Escape')
      await menu.waitFor({ state: 'detached' })
    }
    await page.locator(toggle('more')).click()
    await page.locator(item('files')).click({ button: 'right' })
    await menu.locator('[data-nav-hidden]').hover()
    await hidden.locator('[data-nav-show="archive"]').click()
    await wait(100)
    expect(await events(page)).toEqual([['reorder', { itemId: 'archive', fromGroupId: 'hidden', toGroupId: 'more', index: 1 }]])
    expect(await itemsOf(page, 'more')).toEqual(['usage', 'archive'])
    await page.close()
  }, 30_000)

  it('opens the menus from the keyboard: Shift+F10 on an entry, the context-menu key on a group row; Right / Left / Escape for the submenus', async () => {
    const page = await open()
    await page.locator(item('files')).focus()
    await page.keyboard.press('Shift+F10')
    // Focus goes into the menu, on its first entry, once the menu is placed.
    await page.waitForFunction(() => document.activeElement?.getAttribute('data-nav-move') === 'up', null, { timeout: 2000 })
    // Down past the disabled Move up... to Move to, Right opens it on its checked choice (disabled: the first one after it).
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('ArrowDown')
    expect(await page.evaluate(() => document.activeElement?.hasAttribute('data-nav-move-to'))).toBe(true)
    await page.keyboard.press('ArrowRight')
    await page.waitForFunction(() => document.activeElement?.closest('[data-menu-submenu-panel="nav-move-to"]') !== null, null, { timeout: 2000 })
    expect(await page.evaluate(() => document.activeElement?.getAttribute('data-nav-move'))).toBe('work')
    await page.keyboard.press('ArrowLeft')
    await page.locator('[data-menu-submenu-panel="nav-move-to"]').waitFor({ state: 'detached' })
    expect(await page.evaluate(() => document.activeElement?.hasAttribute('data-nav-move-to'))).toBe(true)
    // Enter opens it too; Escape closes the submenu only, then the menu.
    await page.keyboard.press('Enter')
    await page.locator('[data-menu-submenu-panel="nav-move-to"]').waitFor()
    await page.keyboard.press('Escape')
    await page.locator('[data-menu-submenu-panel="nav-move-to"]').waitFor({ state: 'detached' })
    expect(await page.locator('[data-context-menu]').count()).toBe(1)
    // End is Hidden; Right, then Enter on its first entry shows it again.
    await page.keyboard.press('End')
    expect(await page.evaluate(() => document.activeElement?.hasAttribute('data-nav-hidden'))).toBe(true)
    await page.keyboard.press('ArrowRight')
    await page.waitForFunction(() => document.activeElement?.getAttribute('data-nav-show') === 'billing', null, { timeout: 2000 })
    await page.keyboard.press('Enter')
    await wait(100)
    expect(await events(page)).toEqual([['reorder', { itemId: 'billing', fromGroupId: 'hidden', toGroupId: 'more', index: 1 }]])

    await page.locator(toggle('home')).focus()
    await page.keyboard.press('ContextMenu')
    await page.locator('[data-context-menu] [data-nav-group-edit]').waitFor()
    await page.locator('[data-context-menu] [data-nav-group-edit]').click()
    await page.locator(toggle('work')).click({ button: 'right' })
    await page.locator('[data-context-menu] [data-nav-group-delete]').click()
    // Between the rows: New group.
    const nav = await box(page, '.t-sidebar-nav')
    await page.mouse.click(nav.x + 100, nav.y + nav.height - 2, { button: 'right' })
    await page.locator('[data-context-menu] [data-nav-group-create]').click()
    expect((await events(page)).slice(1)).toEqual([['group-edit', 'home'], ['group-delete', 'work'], ['group-create']])
    await page.close()
  }, 30_000)

  it('opens a submenu in the menu’s place on a touch screen, under a back row', async () => {
    const context = await browser!.newContext({ viewport: { width: 420, height: 640 }, hasTouch: true, isMobile: true })
    const page = await context.newPage()
    await page.goto(pageUrl)
    await page.waitForSelector(item('files'))
    await page.locator(item('files')).focus()
    await page.keyboard.press('Shift+F10')
    const menu = page.locator('[data-context-menu]')
    await menu.locator('[data-nav-move-to]').tap()
    await menu.locator('[data-menu-submenu-back]').waitFor()
    expect(await menu.getAttribute('data-menu-drilled')).toBe('')
    expect(await menu.locator('[data-nav-move="up"]').isVisible()).toBe(false)
    expect(await menu.locator('[data-nav-move="later"]').isVisible()).toBe(true)
    if (shots) await page.screenshot({ path: `${shots}/nav-move-to-touch.png`, clip: { x: 0, y: 0, width: 420, height: 520 } })
    await menu.locator('[data-menu-submenu-back]').tap()
    expect(await menu.locator('[data-nav-move="up"]').isVisible()).toBe(true)
    await menu.locator('[data-nav-hidden]').tap()
    await menu.locator('[data-nav-show="billing"]').tap()
    await wait(100)
    expect(await events(page)).toEqual([['reorder', { itemId: 'billing', fromGroupId: 'hidden', toGroupId: 'more', index: 1 }]])
    await context.close()
  }, 30_000)

  it('draws the lifted group in the dark palette too', async () => {
    const page = await open({ dark: true })
    const start = await pick(page, toggle('home'))
    await page.mouse.move(start.x, (await box(page, toggle('work'))).y, { steps: 8 })
    await wait(300)
    expect(await page.locator(group('home')).evaluate((el) => getComputedStyle(el).backgroundColor)).not.toBe('rgba(0, 0, 0, 0)')
    if (shots) await page.screenshot({ path: `${shots}/nav-group-drag-dark.png`, clip: { x: 0, y: 0, width: 320, height: 520 } })
    await page.mouse.up()
    await page.close()
  }, 30_000)
})
