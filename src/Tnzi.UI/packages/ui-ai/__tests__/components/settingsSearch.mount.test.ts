/**
 * Settings search in `TSettingsDialog`, mounted for real, with a sample index:
 *
 * - typing replaces the section list with the settings found (synonyms in
 *   either language), the words marked;
 * - choosing one opens its section, waits for its row (the pane loads late),
 *   opens the folding group around it, scrolls to it, marks it for about three
 *   seconds and focuses it; a key pressed meanwhile leaves the page alone;
 * - Escape clears the search, then closes;
 * - `reveal()` does the same from outside, and so does `TChatApp.openSettings`.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, nextTick, onMounted, ref, type App } from 'vue'
import type { SettingsIndexEntry } from '../../src/headless/settings-search'

const { default: TSettingsDialog } = await import('../../src/components/overlay/TSettingsDialog.vue')
const { default: TSettingRow } = await import('../../src/components/layout/TSettingRow.vue')
const { default: TSettingGroup } = await import('../../src/components/layout/TSettingGroup.vue')
const { default: TCollapsible } = await import('../../src/components/layout/TCollapsible.vue')
const { en } = await import('../../src/locales/en')
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue')
const { default: TCommandPalette } = await import('../../src/components/overlay/TCommandPalette.vue')
const { createSettingsCommandSource } = await import('../../src/headless/settings-search')

const sections = [
  { id: 'account', label: 'Account' },
  { id: 'usage', label: 'Usage' },
]

const index: SettingsIndexEntry[] = [
  { anchor: 'name', section: 'account', title: 'Display name', synonyms: ['nickname'] },
  { anchor: 'weekly', section: 'usage', title: 'Weekly usage', altTitles: ['每周用量'], synonyms: ['额度', 'quota'], groups: ['limits'], path: ['Limits'] },
  { anchor: 'session', section: 'usage', title: 'Session usage', synonyms: ['额度', 'quota'] },
]

/* The usage pane loads its data first, like a real one, and keeps its limits folded. */
const UsagePane = defineComponent({
  setup() {
    const loaded = ref(false)
    onMounted(() => setTimeout(() => (loaded.value = true), 120))
    return () =>
      loaded.value
        ? h(TSettingGroup, { title: 'Usage', anchor: 'usage-group' }, () => [
            h(TSettingRow, { label: 'Session usage', anchor: 'session' }),
            h(TCollapsible, { title: 'Limits', anchor: 'limits' }, () => [h(TSettingRow, { label: 'Weekly usage', anchor: 'weekly' }, () => h('button', { type: 'button' }, 'Edit'))]),
          ])
        : h('p', { class: 'loading' }, 'Loading')
  },
})

const slots = {
  account: () => h(TSettingRow, { label: 'Display name', anchor: 'name' }),
  usage: () => h(UsagePane),
}

let app: App | null = null
let host: HTMLElement | null = null
const dialogRef = ref<{ reveal: (target: { section: string; anchor?: string; groups?: readonly string[] }) => Promise<string> } | null>(null)

function mount(props: () => Record<string, unknown>): void {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render: () => h(TSettingsDialog, { ref: dialogRef, ...props() }, slots) })
  app.mount(host)
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms))

const q = <T extends Element = HTMLElement>(selector: string) => document.querySelector<T>(selector)
const searchBox = () => q<HTMLInputElement>('.t-settings__search-input')!
async function type(text: string): Promise<void> {
  searchBox().value = text
  searchBox().dispatchEvent(new Event('input'))
  await settle()
}
const resultTitles = () => [...document.querySelectorAll('.t-settings__result-title')].map((el) => el.textContent)
const escape = () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }))

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
  document.body.style.overflow = ''
  vi.restoreAllMocks()
})

describe('TSettingsDialog settings search', () => {
  it('shows the search box with an index, and the settings found in place of the sections', async () => {
    mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: false }))
    await settle()
    expect(searchBox()).not.toBeNull()
    expect(q('[data-section-id="usage"]')).not.toBeNull()

    await type('额度')
    expect(q('[data-section-id="usage"]')).toBeNull()
    expect(q('[data-settings-results]')?.getAttribute('aria-label')).toBe(en.settings.results)
    expect(resultTitles()).toEqual(['Weekly usage', 'Session usage'])
    expect(q('.t-settings__result-path')?.textContent).toBe('Usage › Limits')

    await type('quota')
    expect(resultTitles()).toEqual(['Weekly usage', 'Session usage'])
    await type('weekly')
    expect([...document.querySelectorAll('.t-settings__hit')].map((el) => el.textContent)).toEqual(['Weekly'])
    await type('zzz')
    expect(q('.t-settings__nav-empty')?.textContent).toBe(en.settings.noResults)
  })

  it('choosing a result opens its section, waits for the row, opens its group, scrolls to it and marks it', async () => {
    const scrolled = vi.fn()
    Element.prototype.scrollIntoView = scrolled
    mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: false }))
    await settle()
    await type('quota')
    q<HTMLButtonElement>('[data-settings-result="usage/weekly"]')!.click()
    await settle()
    expect(q('.loading')).not.toBeNull()
    expect(q('[data-setting-revealed]')).toBeNull()

    await wait(250)
    await settle()
    const row = q('[data-setting-anchor="weekly"]')!
    expect(row).not.toBeNull()
    expect(q('[data-setting-anchor="limits"] [data-collapsible-toggle]')?.getAttribute('aria-expanded')).toBe('true')
    expect(row.hasAttribute('data-setting-revealed')).toBe(true)
    expect(scrolled).toHaveBeenCalled()
    expect(document.activeElement).toBe(row)
    expect(q('[data-settings-result="usage/weekly"]')?.getAttribute('aria-current')).toBe('true')
    /* The results stay for the next one. */
    expect(resultTitles()).toEqual(['Weekly usage', 'Session usage'])
  }, 10_000)

  it('drops the mark after about three seconds', async () => {
    vi.useFakeTimers()
    try {
      Element.prototype.scrollIntoView = vi.fn()
      mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: false }))
      await settle()
      void dialogRef.value!.reveal({ section: 'account', anchor: 'name' })
      await vi.advanceTimersByTimeAsync(100)
      await settle()
      const row = q('[data-setting-anchor="name"]')!
      expect(row.hasAttribute('data-setting-revealed')).toBe(true)
      await vi.advanceTimersByTimeAsync(2900)
      expect(row.hasAttribute('data-setting-revealed')).toBe(true)
      await vi.advanceTimersByTimeAsync(200)
      expect(row.hasAttribute('data-setting-revealed')).toBe(false)
    } finally {
      vi.useRealTimers()
    }
  })

  it('leaves the page alone when the person acts while the row is still loading', async () => {
    const scrolled = vi.fn()
    Element.prototype.scrollIntoView = scrolled
    mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: false }))
    await settle()
    const outcome = dialogRef.value!.reveal({ section: 'usage', anchor: 'weekly', groups: ['limits'] })
    await wait(20)
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Tab', bubbles: true }))
    expect(await outcome).toBe('interrupted')
    await wait(200)
    await settle()
    expect(q('[data-setting-revealed]')).toBeNull()
    expect(scrolled).not.toHaveBeenCalled()
  })

  it('gives up after revealTimeout when the row never renders, and ignores an unknown section', async () => {
    mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: false, revealTimeout: 60 }))
    await settle()
    expect(await dialogRef.value!.reveal({ section: 'account', anchor: 'missing' })).toBe('timeout')
    expect(await dialogRef.value!.reveal({ section: 'nowhere', anchor: 'x' })).toBe('unknown-section')
  })

  it('Escape clears the search first, then closes', async () => {
    const open = ref(true)
    mount(() => ({ modelValue: open.value, 'onUpdate:modelValue': (v: boolean) => (open.value = v), sections, searchIndex: index, narrow: false }))
    await settle()
    await type('quota')
    escape()
    await settle()
    expect(searchBox().value).toBe('')
    expect(open.value).toBe(true)
    expect(q('[data-section-id="usage"]')).not.toBeNull()
    escape()
    await settle()
    expect(open.value).toBe(false)
  })

  it('on the sheet, choosing a result clears the search so the pane shows', async () => {
    Element.prototype.scrollIntoView = vi.fn()
    mount(() => ({ modelValue: true, sections, searchIndex: index, narrow: true }))
    await settle()
    await type('nickname')
    expect(q('.t-settings--searching')).not.toBeNull()
    q<HTMLButtonElement>('[data-settings-result="account/name"]')!.click()
    await settle()
    expect(q('.t-settings--searching')).toBeNull()
    await wait(30)
    await settle()
    expect(q('[data-setting-anchor="name"]')?.hasAttribute('data-setting-revealed')).toBe(true)
  })
})

describe('settings search from the command palette', () => {
  it('a palette row from the same index opens TChatApp settings at that row', async () => {
    Element.prototype.scrollIntoView = vi.fn()
    const chat = ref<{ openSettings: (target: unknown) => void } | null>(null)
    const paletteOpen = ref(true)
    const source = createSettingsCommandSource(index, {
      sections,
      category: 'Settings',
      onSelect: (entry) => chat.value!.openSettings(entry),
    })
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({
      render: () => [
        h(
          TChatApp,
          { ref: chat, sidebarStorageKey: null, autoApplyTheme: false, settingsSections: sections, settingsSearchIndex: index },
          { 'settings-account': slots.account, 'settings-usage': slots.usage },
        ),
        h(TCommandPalette, {
          modelValue: paletteOpen.value,
          'onUpdate:modelValue': (v: boolean) => (paletteOpen.value = v),
          actions: [],
          sources: [source],
        }),
      ],
    })
    app.mount(host)
    await settle()
    const input = q<HTMLInputElement>('.t-cmdk__input')!
    input.value = 'quota'
    input.dispatchEvent(new Event('input'))
    await wait(20)
    await settle()
    expect([...document.querySelectorAll('.t-cmdk__item-label')].map((el) => el.textContent)).toEqual(['Weekly usage', 'Session usage'])
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }))
    await settle()
    expect(paletteOpen.value).toBe(false)
    expect(q('.t-settings__item[aria-current="page"]')?.getAttribute('data-section-id')).toBe('usage')
    await wait(300)
    await settle()
    expect(q('[data-setting-anchor="weekly"]')?.hasAttribute('data-setting-revealed')).toBe(true)
  }, 10_000)
})
