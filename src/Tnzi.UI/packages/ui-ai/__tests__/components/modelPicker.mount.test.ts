/**
 * TModelPicker, the general model and effort picker: the borderless and the
 * bordered trigger, the default entries for the model and for the effort
 * (null meaning default), the rule that the effort row is there whenever the
 * model offers at least one level, the disabled state and opening from the
 * keyboard. The menu's submenu mechanics are pinned by
 * `composerModelPicker.mount.test.ts` (the composer is this picker).
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'

const { default: TModelPicker } = await import('../../src/components/chat/TModelPicker.vue')
const { default: TComposerModelPicker } = await import('../../src/components/chat/TComposerModelPicker.vue')

const MODELS = [
  { id: 'opus', displayName: 'Opus 5.5', description: 'Most capable', efforts: ['low', 'medium', 'high'], defaultEffort: 'medium' },
  { id: 'single', displayName: 'One level', efforts: ['high'] },
  { id: 'nodefault', displayName: 'No default', efforts: ['low', 'high'] },
  { id: 'plain', displayName: 'Plain' },
]

let app: App | null = null
let host: HTMLElement | null = null

/* A touch screen: the effort submenu opens in place, which happy-dom can show without layout. */
function stubTouch(): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: false,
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
  for (let i = 0; i < 3; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

interface MountOptions {
  model?: string | null
  effort?: string | null
  props?: Record<string, unknown>
  models?: typeof MODELS
}

async function mount({ model = null, effort = null, props = {}, models = MODELS }: MountOptions = {}) {
  stubTouch()
  const state = {
    model: ref<string | null>(model),
    effort: ref<string | null>(effort),
    modelEvents: [] as Array<string | null>,
    effortEvents: [] as Array<string | null>,
  }
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({
    render: () =>
      h(TModelPicker, {
        models,
        modelValue: state.model.value,
        effort: state.effort.value,
        ...props,
        'onUpdate:modelValue': (id: string | null) => {
          state.modelEvents.push(id)
          state.model.value = id
        },
        'onUpdate:effort': (value: string | null) => {
          state.effortEvents.push(value)
          state.effort.value = value
        },
      }),
  })
  app.mount(host)
  await settle()
  return state
}

const root = () => host!.querySelector<HTMLElement>('.t-model-picker')!
const trigger = () => host!.querySelector<HTMLButtonElement>('.t-model-picker__trigger')!
const effortRow = () => host!.querySelector<HTMLButtonElement>('[data-effort-row]')
const rows = () => [...host!.querySelectorAll<HTMLButtonElement>('[data-picker-item]')]
const row = (id: string) => host!.querySelector<HTMLButtonElement>(`[data-picker-item="${id}"]`)
const isOpen = () => trigger().getAttribute('aria-expanded') === 'true'

async function openMenu(): Promise<void> {
  trigger().click()
  await settle()
}

async function openEfforts(): Promise<void> {
  await openMenu()
  effortRow()!.click()
  await settle()
}

describe('TModelPicker triggers', () => {
  it('borderless by default: a text button with a chevron, not a field', async () => {
    await mount({ model: 'opus', effort: 'high' })
    expect(root().classList.contains('t-model-picker--borderless')).toBe(true)
    expect(trigger().classList.contains('t-select')).toBe(false)
    expect(trigger().querySelector('.t-picker-trigger__chevron')).not.toBeNull()
    expect(trigger().textContent?.trim()).toBe('Opus 5.5 · High')
    expect(trigger().getAttribute('aria-label')).toBe('Model: Opus 5.5 · High')
    expect(trigger().getAttribute('aria-haspopup')).toBe('menu')
  })

  it('bordered: a field in the .t-select look with its tier and width, filling its column when no width is given', async () => {
    await mount({ model: 'opus', props: { variant: 'bordered', size: 'md', width: 'sm' } })
    expect(root().classList.contains('t-model-picker--bordered')).toBe(true)
    expect(trigger().classList.contains('t-select')).toBe(true)
    expect(trigger().dataset.size).toBe('md')
    expect(root().style.width).toBe('var(--tnzi-ai-width-sm)')
    expect(root().hasAttribute('data-width')).toBe(true)
    expect(trigger().querySelector('.t-picker-trigger__chevron')).toBeNull()
    app!.unmount()
    host!.remove()

    await mount({ model: 'opus', props: { variant: 'bordered' } })
    expect(root().style.width).toBe('')
    expect(root().hasAttribute('data-width')).toBe(false)
  })

  it('a consumer label names the picker', async () => {
    await mount({ model: 'plain', props: { label: 'Title model' } })
    expect(trigger().getAttribute('aria-label')).toBe('Title model: Plain')
  })

  it('disabled: the trigger does not open the menu', async () => {
    await mount({ model: 'opus', props: { disabled: true } })
    expect(trigger().disabled).toBe(true)
    trigger().dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }))
    await settle()
    expect(isOpen()).toBe(false)
  })

  it('ArrowDown on the trigger opens the menu with focus on the chosen model', async () => {
    await mount({ model: 'nodefault' })
    trigger().dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }))
    await settle()
    expect(isOpen()).toBe(true)
    expect(document.activeElement).toBe(row('model:nodefault'))
  })
})

describe('TModelPicker effort row', () => {
  it('is there whenever the model offers at least one level: one level, no default, or several', async () => {
    for (const id of ['opus', 'single', 'nodefault']) {
      await mount({ model: id })
      await openMenu()
      expect(effortRow(), id).not.toBeNull()
      app!.unmount()
      host!.remove()
    }
    await mount({ model: 'plain' })
    await openMenu()
    expect(effortRow()).toBeNull()
  })

  it('a single model with efforts and no default entry: the menu is the effort list', async () => {
    await mount({ models: [MODELS[0]!] })
    await openMenu()
    expect(effortRow()).toBeNull()
    expect(rows().map((r) => r.dataset.pickerItem)).toEqual(['effort:low', 'effort:medium', 'effort:high'])
  })

  it('a single model with no efforts lists that model', async () => {
    await mount({ models: [MODELS[3]!] })
    await openMenu()
    expect(rows().map((r) => r.dataset.pickerItem)).toEqual(['model:plain'])
  })
})

describe('TModelPicker default entries', () => {
  const defaults = { defaultModelLabel: 'Default model', defaultModelId: 'opus', effortDefault: true }

  it('null is the default model entry: the trigger reads its label, the entry is first and checked, naming the model it stands for', async () => {
    await mount({ props: defaults })
    expect(trigger().textContent?.trim()).toBe('Default model')
    await openMenu()
    const first = rows()[0]!
    expect(first.dataset.pickerItem).toBe('model-default')
    expect(first.getAttribute('aria-checked')).toBe('true')
    expect(first.textContent).toContain('Default model')
    expect(first.querySelector('.t-model-picker__item-desc')?.textContent).toBe('Opus 5.5')
    expect(row('model:opus')!.getAttribute('aria-checked')).toBe('false')
  })

  it('an unknown id is the default entry too, not the first model', async () => {
    await mount({ model: 'gone', props: defaults })
    expect(trigger().textContent?.trim()).toBe('Default model')
  })

  it('the default entry offers the efforts of the model it stands for; none when it stands for no model', async () => {
    await mount({ effort: 'high', props: defaults })
    expect(trigger().textContent?.trim()).toBe('Default model · High')
    await openMenu()
    expect(effortRow()).not.toBeNull()
    app!.unmount()
    host!.remove()

    await mount({ props: { defaultModelLabel: 'Default model' } })
    await openMenu()
    expect(effortRow()).toBeNull()
  })

  it('picking the default model emits null; picking a model emits its id', async () => {
    const state = await mount({ model: 'opus', props: defaults })
    await openMenu()
    row('model-default')!.click()
    await settle()
    expect(state.modelEvents).toEqual([null])
    expect(isOpen()).toBe(false)
    await openMenu()
    row('model:plain')!.click()
    await settle()
    expect(state.modelEvents).toEqual([null, 'plain'])
  })

  it('"Model default" heads the efforts, checked for null, with the model\'s default under it; the row shows it', async () => {
    await mount({ model: 'opus', props: defaults })
    await openMenu()
    expect(effortRow()!.querySelector('.t-popover-menu__item-value')?.textContent).toBe('Model default')
    effortRow()!.click()
    await settle()
    const efforts = rows().filter((r) => r.dataset.pickerItem !== '__back')
    expect(efforts.map((r) => r.dataset.pickerItem)).toEqual(['effort-default', 'effort:low', 'effort:medium', 'effort:high'])
    expect(efforts[0]!.getAttribute('aria-checked')).toBe('true')
    expect(efforts[0]!.querySelector('.t-model-picker__item-name')?.textContent?.trim()).toBe('Model default')
    expect(efforts[0]!.querySelector('.t-model-picker__item-desc')?.textContent).toBe('Medium')
    expect(efforts[2]!.querySelector('.t-model-picker__default')?.textContent).toBe('Default')
  })

  it('the trigger shows the model alone while the model default is chosen', async () => {
    await mount({ model: 'opus', props: defaults })
    expect(trigger().textContent?.trim()).toBe('Opus 5.5')
  })

  it('picking "Model default" emits null; a string replaces its label', async () => {
    const state = await mount({ model: 'opus', effort: 'high', props: { effortDefault: 'Let the model decide' } })
    await openEfforts()
    const entry = row('effort-default')!
    expect(entry.textContent).toContain('Let the model decide')
    expect(entry.getAttribute('aria-checked')).toBe('false')
    entry.click()
    await settle()
    expect(state.effortEvents).toEqual([null])
    expect(trigger().textContent?.trim()).toBe('Opus 5.5')
  })

  it('without default entries nothing emits null and null shows the first model', async () => {
    const state = await mount()
    expect(trigger().textContent?.trim()).toBe('Opus 5.5')
    await openEfforts()
    expect(row('effort-default')).toBeNull()
    row('effort:low')!.click()
    await settle()
    expect(state.effortEvents).toEqual(['low'])
  })
})

describe('TComposerModelPicker is TModelPicker', () => {
  it('renders the borderless picker under its own class', async () => {
    stubTouch()
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({ render: () => h(TComposerModelPicker, { models: MODELS, modelValue: 'opus', effort: 'low' }) })
    app.mount(host)
    await settle()
    expect(root().classList.contains('t-composer-model-picker')).toBe(true)
    expect(root().classList.contains('t-model-picker--borderless')).toBe(true)
    expect(trigger().textContent?.trim()).toBe('Opus 5.5 · Low')
  })
})
