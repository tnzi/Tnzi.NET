/**
 * TComposerModelPicker with thinking efforts: the trigger reads "model · effort"; the
 * menu lists the models and then one "Thinking effort" row showing the chosen effort,
 * which opens a submenu of the current model's efforts (each a row with its hint, the
 * default marked, the chosen one checked). With a mouse the submenu flies out beside
 * the menu; on a touch or narrow screen it opens in place under a back row. Picking a
 * model or an effort closes the menu.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'
import { SUBMENU_OPEN_DELAY_MS } from '../../src/headless/submenu-intent'

const { default: TComposerModelPicker } = await import('../../src/components/chat/TComposerModelPicker.vue')

const MODELS = [
  { id: 'opus', displayName: 'Opus 5.5', efforts: ['low', 'medium', 'high', 'xhigh', 'max'], defaultEffort: 'medium' },
  { id: 'sonnet', displayName: 'Sonnet 5.5', efforts: ['low', 'medium', 'high'], defaultEffort: 'high' },
  { id: 'haiku', displayName: 'Haiku 4.5' },
  { id: 'kimi', displayName: 'Kimi', efforts: ['off', 'on'], defaultEffort: 'on' },
]

let app: App | null = null
let host: HTMLElement | null = null

/* What the device says about its pointer: `fine` is a mouse that hovers. */
function stubPointer(kind: 'fine' | 'touch'): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: kind === 'fine' && query.includes('hover: hover'),
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }))
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
})

async function settle(): Promise<void> {
  for (let i = 0; i < 3; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

async function mount(model: string | null, effort: string | null, models: typeof MODELS = MODELS) {
  const state = { model: ref(model), effort: ref(effort), modelEvents: [] as string[], effortEvents: [] as string[] }
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({
    render: () =>
      h(TComposerModelPicker, {
        models,
        modelValue: state.model.value,
        effort: state.effort.value,
        'onUpdate:modelValue': (id: string) => {
          state.modelEvents.push(id)
          state.model.value = id
        },
        'onUpdate:effort': (value: string) => {
          state.effortEvents.push(value)
          state.effort.value = value
        },
      }),
  })
  app.mount(host)
  await settle()
  return state
}

const trigger = () => host!.querySelector<HTMLButtonElement>('.t-model-picker__trigger')!
const menu = () => host!.querySelector<HTMLElement>('.t-popover-menu')
const effortRow = () => host!.querySelector<HTMLButtonElement>('[data-effort-row]')
const flyout = () => host!.querySelector<HTMLElement>('.t-model-picker__flyout')
const backRow = () => host!.querySelector<HTMLButtonElement>('.t-model-picker__back')
/** The effort rows, wherever they are shown (in place or in the fly-out). */
const effortItems = () => [...host!.querySelectorAll<HTMLButtonElement>('[data-picker-item^="effort:"]')]
const modelItems = () => [...host!.querySelectorAll<HTMLButtonElement>('[data-picker-item^="model:"]')]
const isOpen = () => trigger().getAttribute('aria-expanded') === 'true'
const click = (el: Element, detail = 1) => el.dispatchEvent(new MouseEvent('click', { bubbles: true, detail }))
const key = (target: Element, name: string) =>
  target.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }))

async function openMenu() {
  trigger().click()
  await settle()
}

describe('TComposerModelPicker trigger', () => {
  it('reads "model · effort", or the model alone without efforts', async () => {
    stubPointer('touch')
    await mount('opus', 'xhigh')
    expect(trigger().textContent).toContain('Opus 5.5 · Extra high')
    app!.unmount()
    host!.remove()

    await mount('haiku', null)
    expect(trigger().textContent?.trim()).toBe('Haiku 4.5')
  })

  it('an effort the model does not offer is not shown as chosen', async () => {
    stubPointer('touch')
    await mount('sonnet', 'max')
    expect(trigger().textContent?.trim()).toBe('Sonnet 5.5')
  })
})

describe('TComposerModelPicker on a touch screen', () => {
  it('shows one effort row with the chosen effort and a chevron; no segmented control or hint paragraph', async () => {
    stubPointer('touch')
    await mount('opus', 'high')
    await openMenu()

    expect(modelItems()).toHaveLength(4)
    expect(effortRow()!.textContent).toContain('Thinking effort')
    expect(effortRow()!.querySelector('.t-popover-menu__item-value')?.textContent).toBe('High')
    expect(effortRow()!.getAttribute('aria-haspopup')).toBe('menu')
    expect(effortItems()).toHaveLength(0)
    expect(host!.querySelector('.t-segmented')).toBeNull()
    expect(host!.querySelector('.t-model-picker__effort-hint')).toBeNull()
  })

  it('opens the efforts in place under a back row, each with its hint, the default marked and the chosen checked', async () => {
    stubPointer('touch')
    await mount('sonnet', 'low')
    await openMenu()
    click(effortRow()!)
    await settle()

    expect(modelItems()).toHaveLength(0)
    expect(backRow()!.textContent).toContain('Thinking effort')
    expect(effortItems().map((b) => b.dataset.value)).toEqual(['low', 'medium', 'high'])
    expect(effortItems().map((b) => b.querySelector('.t-model-picker__item-name')?.textContent?.trim())).toEqual([
      'Low',
      'Medium',
      'HighDefault',
    ])
    expect(effortItems()[2]!.textContent).toContain('Thinks longer')
    expect(effortItems().map((b) => b.getAttribute('aria-checked'))).toEqual(['true', 'false', 'false'])
    expect(effortItems()[0]!.querySelector('.t-popover-menu__item-check')).not.toBeNull()
  })

  it('picking an effort emits it and closes the menu; reopening starts at the top', async () => {
    stubPointer('touch')
    const state = await mount('opus', 'medium')
    await openMenu()
    click(effortRow()!)
    await settle()
    effortItems().find((b) => b.dataset.value === 'max')!.click()
    await settle()

    expect(state.effortEvents).toEqual(['max'])
    expect(isOpen()).toBe(false)
    expect(trigger().textContent).toContain('Opus 5.5 · Max')

    await openMenu()
    expect(modelItems()).toHaveLength(4)
    expect(backRow()).toBeNull()
  })

  it('the back row returns to the models', async () => {
    stubPointer('touch')
    await mount('opus', 'medium')
    await openMenu()
    click(effortRow()!)
    await settle()
    backRow()!.click()
    await settle()
    expect(modelItems()).toHaveLength(4)
    expect(effortItems()).toHaveLength(0)
    expect(isOpen()).toBe(true)
  })

  it('choosing a model closes the menu', async () => {
    stubPointer('touch')
    const state = await mount('opus', 'medium')
    await openMenu()
    modelItems()[1]!.click()
    await settle()
    expect(state.modelEvents).toEqual(['sonnet'])
    expect(isOpen()).toBe(false)
  })

  it('a model without efforts has no effort row', async () => {
    stubPointer('touch')
    await mount('haiku', null)
    await openMenu()
    expect(effortRow()).toBeNull()
  })

  it('a single model with efforts lists its efforts directly, under the effort title', async () => {
    stubPointer('touch')
    await mount('opus', 'low', [MODELS[0]!])
    await openMenu()
    expect(modelItems()).toHaveLength(0)
    expect(effortRow()).toBeNull()
    expect(backRow()).toBeNull()
    expect(effortItems()).toHaveLength(5)
    expect(menu()!.querySelector('.t-popover-menu__head')?.textContent).toBe('Thinking effort')
  })

  it("names Kimi's off / on and shows an unnamed effort as it is, without a hint", async () => {
    stubPointer('touch')
    await mount('kimi', 'on')
    expect(trigger().textContent).toContain('Kimi · On')
    app!.unmount()
    host!.remove()

    await mount('odd', 'turbo', [{ id: 'odd', displayName: 'Odd', efforts: ['turbo', 'eco'], defaultEffort: 'eco' }])
    expect(trigger().textContent).toContain('Odd · turbo')
    await openMenu()
    expect(effortItems().map((b) => b.querySelector('.t-model-picker__item-name')?.textContent?.trim())).toEqual([
      'turbo',
      'ecoDefault',
    ])
    expect(host!.querySelector('.t-model-picker__item-desc')).toBeNull()
  })

  it('keyboard: ArrowRight opens in place with focus on the chosen effort, ArrowLeft comes back', async () => {
    stubPointer('touch')
    await mount('opus', 'high')
    await openMenu()
    effortRow()!.focus()
    key(effortRow()!, 'ArrowRight')
    await settle()
    expect((document.activeElement as HTMLElement).dataset.value).toBe('high')

    key(document.activeElement!, 'ArrowDown')
    expect((document.activeElement as HTMLElement).dataset.value).toBe('xhigh')

    key(document.activeElement!, 'ArrowLeft')
    await settle()
    expect(effortItems()).toHaveLength(0)
    expect(document.activeElement).toBe(effortRow())
    expect(isOpen()).toBe(true)
  })
})

describe('TComposerModelPicker with a mouse', () => {
  it('resting on the effort row flies the efforts out beside the menu, which stays', async () => {
    stubPointer('fine')
    vi.useFakeTimers()
    await mount('opus', 'medium')
    await openMenu()
    effortRow()!.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }))
    vi.advanceTimersByTime(SUBMENU_OPEN_DELAY_MS)
    await settle()

    expect(flyout()).not.toBeNull()
    expect(flyout()!.getAttribute('role')).toBe('menu')
    expect(effortRow()!.getAttribute('aria-expanded')).toBe('true')
    expect(effortRow()!.getAttribute('aria-controls')).toBe(flyout()!.id)
    expect(effortItems().every((b) => flyout()!.contains(b))).toBe(true)
    expect(modelItems()).toHaveLength(4)
    expect(backRow()).toBeNull()
  })

  it('a click opens it too, and picking an effort emits it and closes everything', async () => {
    stubPointer('fine')
    const state = await mount('opus', 'medium')
    await openMenu()
    click(effortRow()!)
    await settle()
    expect(flyout()).not.toBeNull()

    effortItems().find((b) => b.dataset.value === 'low')!.click()
    await settle()
    expect(state.effortEvents).toEqual(['low'])
    expect(menu()).toBeNull()
  })

  it('keyboard: Enter or ArrowRight open it with focus inside, ArrowLeft and Escape come back', async () => {
    stubPointer('fine')
    await mount('opus', 'xhigh')
    await openMenu()
    effortRow()!.focus()
    click(effortRow()!, 0)
    await settle()
    expect(flyout()!.contains(document.activeElement)).toBe(true)
    expect((document.activeElement as HTMLElement).dataset.value).toBe('xhigh')

    key(document.activeElement!, 'ArrowDown')
    expect((document.activeElement as HTMLElement).dataset.value).toBe('max')
    key(document.activeElement!, 'ArrowDown')
    expect((document.activeElement as HTMLElement).dataset.value).toBe('low')

    key(document.activeElement!, 'ArrowLeft')
    await settle()
    expect(flyout()).toBeNull()
    expect(document.activeElement).toBe(effortRow())

    key(effortRow()!, 'ArrowRight')
    await settle()
    expect(flyout()!.contains(document.activeElement)).toBe(true)

    key(document.activeElement!, 'Escape')
    await settle()
    expect(flyout()).toBeNull()
    expect(document.activeElement).toBe(effortRow())
    expect(menu()).not.toBeNull()
  })

  it('a narrow window opens the submenu in place even with a mouse', async () => {
    stubPointer('fine')
    vi.stubGlobal('innerWidth', 600)
    await mount('opus', 'medium')
    await openMenu()
    click(effortRow()!)
    await settle()
    expect(flyout()).toBeNull()
    expect(backRow()).not.toBeNull()
    expect(effortItems()).toHaveLength(5)
  })
})
