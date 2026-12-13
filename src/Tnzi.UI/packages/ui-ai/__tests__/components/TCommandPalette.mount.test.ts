/**
 * `TCommandPalette` as a page uses it: sources that answer later, sections by
 * category, shortcuts as key caps, the highlighted row kept in view, several
 * words and keywords, what shows before anything is typed, and the hotkey.
 */
import { afterEach, beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest'
import { createApp, h, nextTick, ref, type App } from 'vue'
import type { CommandAction, CommandSource } from '../../src/headless/useCommandPalette'

const { default: TCommandPalette } = await import('../../src/components/overlay/TCommandPalette.vue')

let app: App | null = null
let host: HTMLElement | null = null

function mount(props: Record<string, unknown>): void {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render: () => h(TCommandPalette, props) })
  app.mount(host)
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

const input = () => document.querySelector<HTMLInputElement>('.t-cmdk__input')!
const labels = () => [...document.querySelectorAll('.t-cmdk__item-label')].map((el) => el.textContent)
const sectionTitles = () => [...document.querySelectorAll('[data-cmdk-section]')].map((el) => el.textContent)
async function type(text: string): Promise<void> {
  input().value = text
  input().dispatchEvent(new Event('input'))
  await settle()
}
const key = (init: KeyboardEventInit) => window.dispatchEvent(new KeyboardEvent('keydown', { bubbles: true, cancelable: true, ...init }))

const action = (id: string, label: string, extra: Partial<CommandAction> = {}): CommandAction => ({ id, label, run: vi.fn(), ...extra })

beforeEach(() => {
  localStorage.clear()
  Object.defineProperty(navigator, 'platform', { value: 'Win32', configurable: true })
})

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('TCommandPalette', () => {
  it('asks an async source after the debounce, shows it loading, then its results under its category', async () => {
    vi.useFakeTimers()
    let answer!: (list: CommandAction[]) => void
    const search = vi.fn((_q: string, _signal: AbortSignal) => new Promise<CommandAction[]>((resolve) => (answer = resolve)))
    const source: CommandSource = { id: 'threads', category: 'Chats', search, debounce: 100 }
    const onQuery = vi.fn()
    mount({ modelValue: true, actions: [action('new', 'New chat')], sources: [source], 'onUpdate:query': onQuery })
    await settle()

    await type('pla')
    expect(onQuery).toHaveBeenLastCalledWith('pla')
    expect(search).not.toHaveBeenCalled()
    expect(document.querySelector('[data-cmdk-loading]')).not.toBeNull()

    vi.advanceTimersByTime(100)
    await settle()
    expect(search).toHaveBeenCalledTimes(1)
    expect(search.mock.calls[0]![0]).toBe('pla')

    answer([action('t1', 'Plan the trip')])
    await settle()
    expect(document.querySelector('[data-cmdk-loading]')).toBeNull()
    expect(sectionTitles()).toEqual(['Chats'])
    expect(labels()).toEqual(['Plan the trip'])
  })

  it('aborts a search the next keystroke replaces, and says when a source fails', async () => {
    vi.useFakeTimers()
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    const signals: AbortSignal[] = []
    const ok: CommandSource = { id: 'ok', search: (_q, signal) => { signals.push(signal); return new Promise(() => {}) }, debounce: 0 }
    const broken: CommandSource = { id: 'Files', search: () => Promise.reject(new Error('down')), debounce: 0 }
    mount({ modelValue: true, actions: [], sources: [ok, broken] })
    await settle()

    await type('a')
    vi.advanceTimersByTime(0)
    await settle()
    await type('ab')
    vi.advanceTimersByTime(0)
    await settle()
    expect(signals).toHaveLength(2)
    expect(signals[0]!.aborted).toBe(true)
    expect(signals[1]!.aborted).toBe(false)
    expect(document.querySelector('.t-cmdk__note')?.textContent).toContain('Files')
  })

  it('heads sections by category, in categoryOrder first, unheaded ones on top', async () => {
    mount({
      modelValue: true,
      categoryOrder: ['Navigate', 'Settings'],
      actions: [
        action('theme', 'Theme', { category: 'Settings' }),
        action('help', 'Help'),
        action('misc', 'Misc', { category: 'Other' }),
        action('home', 'Home', { category: 'Navigate' }),
      ],
    })
    await settle()
    expect(sectionTitles()).toEqual(['Navigate', 'Settings', 'Other'])
    expect(labels()).toEqual(['Help', 'Home', 'Theme', 'Misc'])
    const groups = document.querySelectorAll('[role="group"]')
    expect(groups.length).toBe(4)
  })

  it('draws a shortcut as key caps for this platform', async () => {
    mount({ modelValue: true, actions: [action('new', 'New chat', { shortcut: ['mod', 'shift', 'o'] }), action('x', 'Plain')] })
    await settle()
    const kbd = document.querySelectorAll('[data-cmdk-kbd]')
    expect(kbd.length).toBe(1)
    expect(kbd[0]!.textContent).toContain('Ctrl')
    expect(kbd[0]!.textContent?.toUpperCase()).toContain('O')
  })

  it('scrolls the highlighted row into view as the arrows move it', async () => {
    const scrolled: string[] = []
    const spy = vi.fn(function (this: HTMLElement) { scrolled.push(this.getAttribute('data-cmdk-index') ?? '') })
    const original = HTMLElement.prototype.scrollIntoView
    HTMLElement.prototype.scrollIntoView = spy as unknown as HTMLElement['scrollIntoView']
    onTestFinished(() => { HTMLElement.prototype.scrollIntoView = original })
    mount({ modelValue: true, actions: [action('a', 'Alpha'), action('b', 'Beta'), action('c', 'Gamma')] })
    await settle()
    key({ key: 'ArrowDown' })
    await settle()
    key({ key: 'ArrowDown' })
    await settle()
    expect(scrolled).toEqual(['1', '2'])
    expect(spy).toHaveBeenLastCalledWith({ block: 'nearest' })
    expect(input().getAttribute('aria-activedescendant')).toBe(document.querySelector('[data-cmdk-index="2"]')!.id)
  })

  it('matches each word on its own, also in keywords, and takes a matcher of the page', async () => {
    mount({
      modelValue: true,
      actions: [
        action('s', 'Open settings', { keywords: ['shezhi'] }),
        action('n', 'New chat'),
        action('o', 'Open chat'),
      ],
    })
    await settle()
    await type('chat open')
    expect(labels()).toEqual(['Open chat'])
    await type('shezhi')
    expect(labels()).toEqual(['Open settings'])

    app?.unmount()
    document.body.innerHTML = ''
    mount({
      modelValue: true,
      actions: [action('a', 'Alpha'), action('b', 'Beta')],
      matcher: (a: CommandAction, q: string) => (a.id === q ? 1 : 0),
    })
    await settle()
    await type('b')
    expect(labels()).toEqual(['Beta'])
  })

  it('shows recently used first and then emptyActions before anything is typed', async () => {
    const actions = [action('a', 'Alpha'), action('b', 'Beta'), action('c', 'Gamma')]
    const open = ref(true)
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({
      render: () => h(TCommandPalette, {
        modelValue: open.value,
        'onUpdate:modelValue': (v: boolean) => (open.value = v),
        actions,
        emptyActions: [actions[0]!, actions[1]!],
        recentStorageKey: 'test-recent',
      }),
    })
    app.mount(host)
    await settle()
    expect(sectionTitles()).toEqual([])
    expect(labels()).toEqual(['Alpha', 'Beta'])

    key({ key: 'ArrowDown' })
    key({ key: 'Enter' })
    await settle()
    expect(actions[1]!.run).toHaveBeenCalled()
    expect(open.value).toBe(false)

    open.value = true
    await settle()
    expect(sectionTitles()).toEqual(['Recent'])
    expect(labels()).toEqual(['Beta', 'Alpha'])
  })

  it('opens on its hotkey with exact modifiers, and lets hotkeyFilter pass the key on', async () => {
    const open = ref(false)
    let allow = true
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({
      render: () => h(TCommandPalette, {
        modelValue: open.value,
        'onUpdate:modelValue': (v: boolean) => (open.value = v),
        actions: [action('a', 'Alpha')],
        hotkeyFilter: () => allow,
      }),
    })
    app.mount(host)
    await settle()

    key({ key: 'k', metaKey: true })
    key({ key: 'K', ctrlKey: true, shiftKey: true })
    await settle()
    expect(open.value).toBe(false)

    allow = false
    key({ key: 'k', ctrlKey: true })
    await settle()
    expect(open.value).toBe(false)

    allow = true
    key({ key: 'k', ctrlKey: true })
    await settle()
    expect(open.value).toBe(true)

    allow = false
    key({ key: 'k', ctrlKey: true })
    await settle()
    expect(open.value).toBe(false)
  })

  it('leads with the pinned group, holds its rows still under a poll, and Alt+1 opens the first', async () => {
    const pinned = ref({ label: 'Needs you', actions: [action('s1', 'Fix login', { icon: 'lucide:clock' }), action('s2', 'Ship docs', { icon: 'lucide:clock' })] })
    const actions = ref([action('c1', 'Chat about lunch')])
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({ render: () => h(TCommandPalette, { modelValue: true, actions: actions.value, pinned: pinned.value }) })
    app.mount(host)
    await settle()
    expect(sectionTitles()).toEqual(['Needs you'])
    expect(labels()).toEqual(['Fix login', 'Ship docs', 'Chat about lunch'])
    const numbered = [...document.querySelectorAll('[data-cmdk-number]')].map((el) => el.getAttribute('data-cmdk-number'))
    expect(numbered).toEqual(['1', '2'])
    expect(document.querySelector('[data-cmdk-number-keys]')!.textContent).toContain('1')

    /* Another session changed state and moved to the top: the rows stay, its icon changes. */
    pinned.value = { label: 'Needs you', actions: [action('s2', 'Ship docs', { icon: 'lucide:check' }), action('s1', 'Fix login', { icon: 'lucide:clock' })] }
    await settle()
    expect(labels()).toEqual(['Fix login', 'Ship docs', 'Chat about lunch'])
    const first = pinned.value.actions[1]!.run
    const second = pinned.value.actions[0]!.run

    key({ key: '¡', code: 'Digit1', altKey: true })
    await settle()
    expect(first).toHaveBeenCalledOnce()
    expect(second).not.toHaveBeenCalled()
  })

  it('in a desktop client the pinned rows open with Ctrl+number, and Alt+number does nothing', async () => {
    const run = vi.fn()
    mount({ modelValue: true, actions: [], desktopClient: true, pinned: { label: 'Needs you', actions: [action('s1', 'One', { run })] } })
    await settle()
    key({ key: '1', code: 'Digit1', altKey: true })
    await settle()
    expect(run).not.toHaveBeenCalled()
    key({ key: '1', code: 'Digit1', ctrlKey: true })
    await settle()
    expect(run).toHaveBeenCalledOnce()
  })

  it('marks the words found in the label and the description', async () => {
    mount({ modelValue: true, actions: [action('g', 'Git status', { description: 'Show the git tree' })] })
    await settle()
    await type('git')
    const marks = [...document.querySelectorAll('mark.t-cmdk__hit')].map((el) => el.textContent)
    expect(marks).toEqual(['Git', 'git'])
    expect(labels()).toEqual(['Git status'])
  })

  it('offers a create row last; with no match only an explicit pick runs it, with the typed words', async () => {
    const create = vi.fn()
    const open = vi.fn()
    mount({
      modelValue: true,
      actions: [action('x', 'Fix login page', { run: open })],
      createFromQuery: (q: string) => ({ label: `New session: ${q}`, icon: 'lucide:plus', run: create }),
    })
    await settle()
    expect(document.querySelector('[data-cmdk-create]')).toBeNull()

    await type('修登录页')
    expect(labels()).toEqual(['New session: 修登录页'])
    expect(document.querySelector('.t-cmdk__item--active')).toBeNull()
    key({ key: 'Enter' })
    await settle()
    expect(create).not.toHaveBeenCalled()
    key({ key: 'ArrowDown' })
    await settle()
    expect(document.querySelector('.t-cmdk__item--active')?.hasAttribute('data-cmdk-create')).toBe(true)
    key({ key: 'Enter' })
    await settle()
    expect(create).toHaveBeenCalledWith('修登录页')
  })

  it('with a matching row, Enter opens it rather than creating', async () => {
    const create = vi.fn()
    const open = vi.fn()
    mount({
      modelValue: true,
      actions: [action('x', 'Fix login page', { run: open })],
      createFromQuery: (q: string) => ({ label: `New session: ${q}`, run: create }),
    })
    await settle()
    await type('Fix login page')
    expect(labels()).toEqual(['Fix login page', 'New session: Fix login page'])
    key({ key: 'Enter' })
    await settle()
    expect(open).toHaveBeenCalledOnce()
    expect(create).not.toHaveBeenCalled()
  })

  it('draws a muted action faded, and matches and ranks it as any other', async () => {
    mount({ modelValue: true, actions: [action('a', 'dist/app.js', { muted: true }), action('b', 'src/app.ts')] })
    await settle()
    await type('app')
    expect(labels()).toEqual(['dist/app.js', 'src/app.ts'])
    const rows = [...document.querySelectorAll('.t-cmdk__item')]
    expect(rows.map((r) => r.classList.contains('t-cmdk__item--muted'))).toEqual([true, false])
    expect(rows[0]!.hasAttribute('data-cmdk-muted')).toBe(true)
  })

  it('two palettes on one page, each on its own hotkey: one open at a time, keys act on the open one', async () => {
    const commandsOpen = ref(false)
    const filesOpen = ref(false)
    const runCommand = vi.fn()
    const runFile = vi.fn()
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp({
      render: () => [
        h(TCommandPalette, {
          modelValue: commandsOpen.value,
          'onUpdate:modelValue': (v: boolean) => (commandsOpen.value = v),
          actions: [action('c', 'Command', { run: runCommand })],
        }),
        h(TCommandPalette, {
          modelValue: filesOpen.value,
          'onUpdate:modelValue': (v: boolean) => (filesOpen.value = v),
          actions: [action('f', 'file.ts', { run: runFile })],
          hotkey: ['mod', 'p'],
        }),
      ],
    })
    app.mount(host)
    await settle()

    key({ key: 'p', code: 'KeyP', ctrlKey: true })
    await settle()
    expect([commandsOpen.value, filesOpen.value]).toEqual([false, true])
    expect(labels()).toEqual(['file.ts'])

    key({ key: 'k', code: 'KeyK', ctrlKey: true })
    await settle()
    expect([commandsOpen.value, filesOpen.value]).toEqual([true, false])
    /* The files palette fades out first. */
    await new Promise((resolve) => setTimeout(resolve, 50))
    await settle()
    expect(labels()).toEqual(['Command'])
    expect(document.querySelectorAll('.t-cmdk').length).toBe(1)
    expect(document.activeElement).toBe(input())

    key({ key: 'Enter' })
    await settle()
    expect(runCommand).toHaveBeenCalledOnce()
    expect(runFile).not.toHaveBeenCalled()
    expect([commandsOpen.value, filesOpen.value]).toEqual([false, false])

    key({ key: 'p', code: 'KeyP', ctrlKey: true })
    await settle()
    expect(filesOpen.value).toBe(true)
    key({ key: 'p', code: 'KeyP', ctrlKey: true })
    await settle()
    expect([commandsOpen.value, filesOpen.value]).toEqual([false, false])
  })

  describe('scopes', () => {
    const inputKey = (init: KeyboardEventInit): boolean =>
      input().dispatchEvent(new KeyboardEvent('keydown', { bubbles: true, cancelable: true, ...init }))
    const scopeRows = () => [...document.querySelectorAll('[data-cmdk-scope]')].map((el) => el.textContent?.trim())
    const chips = () => [...document.querySelectorAll('[data-cmdk-chip]')].map((el) => el.querySelector('.t-cmdk__chip-label')?.textContent)
    const scopedActions = (): CommandAction[] => [
      action('c1', 'Alpha chat', { category: 'Chats', scopeIds: ['p1'] }),
      action('c2', 'Beta chat', { category: 'Chats', scopeIds: ['p2'] }),
      action('f1', 'alpha.md', { category: 'Files', scopeIds: ['p1'] }),
    ]
    const scopes = [{ id: 'p1', label: 'Project One' }, { id: 'p2', label: 'Project Two' }]

    it('Tab on an empty query lists the groups and scopes; arrows and Enter pick one as a chip that filters', async () => {
      mount({ modelValue: true, actions: scopedActions(), scopes })
      await settle()
      expect(inputKey({ key: 'Tab' })).toBe(false)
      await settle()
      expect(scopeRows()).toEqual(['Chats', 'Files', 'Project One', 'Project Two'])
      expect(document.querySelector('[data-cmdk-scope-list]')).not.toBeNull()
      expect(document.activeElement).toBe(input())

      inputKey({ key: 'ArrowDown' })
      inputKey({ key: 'ArrowDown' })
      inputKey({ key: 'Enter' })
      await settle()
      expect(chips()).toEqual(['Project One'])
      expect(document.querySelector('[data-cmdk-scope-list]')).toBeNull()
      expect(labels()).toEqual(['Alpha chat', 'alpha.md'])

      inputKey({ key: 'Tab' })
      await settle()
      expect(scopeRows()).toEqual(['Chats', 'Files', 'Project Two'])
      ;(document.querySelectorAll<HTMLElement>('[data-cmdk-scope]')[1])!.click()
      await settle()
      expect(chips()).toEqual(['Project One', 'Files'])
      expect(labels()).toEqual(['alpha.md'])
    })

    it('typing in the scope list filters it without touching the query', async () => {
      const onQuery = vi.fn()
      mount({ modelValue: true, actions: scopedActions(), scopes, 'onUpdate:query': onQuery })
      await settle()
      inputKey({ key: 'Tab' })
      await settle()
      await type('two')
      expect(scopeRows()).toEqual(['Project Two'])
      expect(onQuery).not.toHaveBeenCalled()
      inputKey({ key: 'Enter' })
      await settle()
      expect(input().value).toBe('')
      expect(labels()).toEqual(['Beta chat'])
    })

    it('Escape in the scope list goes back to the results without closing', async () => {
      const onOpen = vi.fn()
      mount({ modelValue: true, actions: scopedActions(), scopes, 'onUpdate:modelValue': onOpen })
      await settle()
      inputKey({ key: 'Tab' })
      await settle()
      inputKey({ key: 'Escape' })
      await settle()
      expect(document.querySelector('[data-cmdk-scope-list]')).toBeNull()
      expect(document.querySelector('.t-cmdk')).not.toBeNull()
      expect(onOpen).not.toHaveBeenCalledWith(false)
      expect(chips()).toEqual([])
    })

    it('with text in the query Tab is left alone', async () => {
      mount({ modelValue: true, actions: scopedActions(), scopes })
      await settle()
      await type('alpha')
      expect(inputKey({ key: 'Tab' })).toBe(true)
      await settle()
      expect(document.querySelector('[data-cmdk-scope-list]')).toBeNull()
    })

    it('Backspace on an empty query removes the last chip; the chip button removes its own', async () => {
      mount({ modelValue: true, actions: scopedActions(), scopes })
      await settle()
      for (const _ of [0, 1]) {
        inputKey({ key: 'Tab' })
        await settle()
        inputKey({ key: 'Enter' })
        await settle()
      }
      expect(chips()).toEqual(['Chats', 'Files'])
      /* Two groups: either one. */
      expect(labels()).toHaveLength(3)
      inputKey({ key: 'Backspace' })
      await settle()
      expect(chips()).toEqual(['Chats'])
      expect(labels()).toEqual(['Alpha chat', 'Beta chat'])
      expect(document.querySelector<HTMLElement>('[data-cmdk-chip-remove]')!.getAttribute('aria-label')).toBe('Remove Chats')
      document.querySelector<HTMLElement>('[data-cmdk-chip-remove]')!.click()
      await settle()
      expect(chips()).toEqual([])
      expect(labels()).toHaveLength(3)
      expect(document.activeElement).toBe(input())
    })

    it('drops the chips on close and opens without any', async () => {
      const open = ref(true)
      host = document.createElement('div')
      document.body.appendChild(host)
      app = createApp({
        render: () =>
          h(TCommandPalette, {
            modelValue: open.value,
            'onUpdate:modelValue': (v: boolean) => (open.value = v),
            actions: scopedActions(),
            scopes,
          }),
      })
      app.mount(host)
      await settle()
      inputKey({ key: 'Tab' })
      await settle()
      inputKey({ key: 'Enter' })
      await settle()
      expect(chips()).toEqual(['Chats'])
      open.value = false
      await settle()
      await new Promise((resolve) => setTimeout(resolve, 200))
      open.value = true
      await settle()
      expect(chips()).toEqual([])
      expect(labels()).toHaveLength(3)
    })
  })
})
