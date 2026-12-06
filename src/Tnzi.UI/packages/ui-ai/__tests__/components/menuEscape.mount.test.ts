/**
 * Escape in the menus that keep their own submenus (`TModelPicker`, and the
 * composer's picker built on it, and `TUserMenu`): with a submenu open it goes
 * back one level; at the top it closes the menu alone and gives focus back to
 * the trigger. A `TDialog` around the menu stays open either way: the menu is
 * on the page's overlay stack for as long as it is open, so the dialog under it
 * does not hear the key.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue'

const { TDialog } = await import('../../src/dialogs')
const { default: TModelPicker } = await import('../../src/components/chat/TModelPicker.vue')
const { default: TComposerModelPicker } = await import('../../src/components/chat/TComposerModelPicker.vue')
const { default: TUserMenu } = await import('../../src/components/overlay/TUserMenu.vue')

const MODELS = [
  { id: 'opus', displayName: 'Opus 5.5', efforts: ['low', 'medium', 'high'], defaultEffort: 'medium' },
  { id: 'sonnet', displayName: 'Sonnet 5.5', efforts: ['low', 'high'], defaultEffort: 'high' },
]

const USER_MENU_ITEMS = [
  {
    id: 'language',
    label: 'Language',
    children: [
      { id: 'lang:en', label: 'English', checked: true },
      { id: 'lang:fr', label: 'Français' },
    ],
  },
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
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
})

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

/** Mounts `component` inside an open `TDialog`; returns the dialog's open state. */
async function mountInDialog(component: Component, props: Record<string, unknown>) {
  const dialogOpen = ref(true)
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(
    defineComponent({
      setup: () => () =>
        h(
          TDialog,
          { modelValue: dialogOpen.value, 'onUpdate:modelValue': (v: boolean) => (dialogOpen.value = v), title: 'Settings' },
          () => h(component, props),
        ),
    }),
  )
  app.mount(host)
  await settle()
  return dialogOpen
}

const key = (target: Element, name: string) =>
  target.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }))
const click = (el: Element, detail = 1) => el.dispatchEvent(new MouseEvent('click', { bubbles: true, detail }))

const pickerTrigger = () => document.querySelector<HTMLButtonElement>('.t-model-picker__trigger')!
const pickerOpen = () => pickerTrigger().getAttribute('aria-expanded') === 'true'
const effortRow = () => document.querySelector<HTMLButtonElement>('[data-effort-row]')
const flyout = () => document.querySelector<HTMLElement>('.t-model-picker__flyout')
const backRow = () => document.querySelector<HTMLButtonElement>('.t-model-picker__back')

describe.each([
  ['TModelPicker', TModelPicker, { variant: 'bordered' }],
  ['TComposerModelPicker', TComposerModelPicker, {}],
] as const)('%s inside a TDialog', (_name, component, extra) => {
  const props = { models: MODELS, modelValue: 'opus', effort: 'high', ...extra }

  it('Escape at the top closes the menu alone and gives focus back to the trigger', async () => {
    stubPointer('touch')
    const dialogOpen = await mountInDialog(component, props)
    pickerTrigger().focus()
    pickerTrigger().click()
    await settle()
    expect(pickerOpen()).toBe(true)

    key(document.activeElement!, 'Escape')
    await settle()
    expect(pickerOpen()).toBe(false)
    expect(dialogOpen.value).toBe(true)
    expect(document.activeElement).toBe(pickerTrigger())

    // The next Escape, with the menu closed, is the dialog's again.
    key(document.activeElement!, 'Escape')
    await settle()
    expect(dialogOpen.value).toBe(false)
  })

  it('Escape with focus on a row of the menu closes only the menu', async () => {
    stubPointer('touch')
    const dialogOpen = await mountInDialog(component, props)
    key(pickerTrigger(), 'ArrowDown')
    await settle()
    expect(pickerOpen()).toBe(true)
    expect(document.activeElement?.getAttribute('data-picker-item')).toBe('model:opus')

    key(document.activeElement!, 'Escape')
    await settle()
    expect(pickerOpen()).toBe(false)
    expect(dialogOpen.value).toBe(true)
    expect(document.activeElement).toBe(pickerTrigger())
  })

  it('in place: Escape steps back from the efforts to the models, then closes the menu', async () => {
    stubPointer('touch')
    const dialogOpen = await mountInDialog(component, props)
    pickerTrigger().click()
    await settle()
    click(effortRow()!, 0)
    await settle()
    expect(backRow()).not.toBeNull()

    key(document.activeElement!, 'Escape')
    await settle()
    expect(backRow()).toBeNull()
    expect(pickerOpen()).toBe(true)
    expect(document.activeElement).toBe(effortRow())
    expect(dialogOpen.value).toBe(true)

    key(document.activeElement!, 'Escape')
    await settle()
    expect(pickerOpen()).toBe(false)
    expect(dialogOpen.value).toBe(true)
  })

  it('flying out: Escape closes the fly-out to its row, then closes the menu', async () => {
    stubPointer('fine')
    const dialogOpen = await mountInDialog(component, props)
    pickerTrigger().click()
    await settle()
    effortRow()!.focus()
    click(effortRow()!, 0)
    await settle()
    expect(flyout()!.contains(document.activeElement)).toBe(true)

    key(document.activeElement!, 'Escape')
    await settle()
    expect(flyout()).toBeNull()
    expect(pickerOpen()).toBe(true)
    expect(document.activeElement).toBe(effortRow())

    key(document.activeElement!, 'Escape')
    await settle()
    expect(pickerOpen()).toBe(false)
    expect(dialogOpen.value).toBe(true)
    expect(document.activeElement).toBe(pickerTrigger())
  })
})

describe('TUserMenu inside a TDialog', () => {
  const userTrigger = () => document.querySelector<HTMLButtonElement>('.t-user-menu__trigger')!
  const userMenuOpen = () => userTrigger().getAttribute('aria-expanded') === 'true'
  const itemNamed = (label: string) =>
    Array.from(document.querySelectorAll<HTMLButtonElement>('.t-popover-menu__item')).find(
      (b) => b.querySelector('.t-user-menu__item-label')?.textContent?.trim() === label,
    )!

  it('Escape steps back from a submenu, then closes the menu alone with focus on the trigger', async () => {
    stubPointer('touch')
    const dialogOpen = await mountInDialog(TUserMenu, { name: 'Ada', extraItems: USER_MENU_ITEMS })
    userTrigger().focus()
    userTrigger().click()
    await settle()
    expect(userMenuOpen()).toBe(true)

    click(itemNamed('Language'), 0)
    await settle()
    expect(itemNamed('English')).toBeTruthy()

    key(document.activeElement!, 'Escape')
    await settle()
    expect(userMenuOpen()).toBe(true)
    expect(itemNamed('Language')).toBeTruthy()
    expect(dialogOpen.value).toBe(true)

    key(document.activeElement!, 'Escape')
    await settle()
    expect(userMenuOpen()).toBe(false)
    expect(dialogOpen.value).toBe(true)
    expect(document.activeElement).toBe(userTrigger())
  })
})
