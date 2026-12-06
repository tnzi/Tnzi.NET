/**
 * The small pieces of a content page: TChip / TChipGroup, TDescriptions,
 * TStat, TLink, TKbd, TBreadcrumb, TFileChip, and their helpers.
 */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue'

const { default: TChip } = await import('../../src/components/controls/TChip.vue')
const { default: TChipGroup } = await import('../../src/components/controls/TChipGroup.vue')
const { default: TDescriptions } = await import('../../src/components/controls/TDescriptions.vue')
const { default: TStat } = await import('../../src/components/controls/TStat.vue')
const { default: TLink } = await import('../../src/components/controls/TLink.vue')
const { default: TKbd } = await import('../../src/components/controls/TKbd.vue')
const { default: TBreadcrumb } = await import('../../src/components/controls/TBreadcrumb.vue')
const { default: TFileChip } = await import('../../src/components/controls/TFileChip.vue')
const { default: TDateBadge } = await import('../../src/components/controls/TDateBadge.vue')
const { default: TDialogActions } = await import('../../src/components/overlay/TDialogActions.vue')
const { dateBadgeParts, toCalendarDate } = await import('../../src/components/controls/date-badge')
const { formatShortcut } = await import('../../src/components/controls/kbd')
const { formatFileSize } = await import('../../src/components/controls/file-size')

let app: App | null = null
let host: HTMLElement | null = null

function mount(root: Component): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(root)
  app.mount(host)
  return host
}

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
})

const all = (root: HTMLElement, selector: string) => Array.from(root.querySelectorAll<HTMLElement>(selector))

describe('TChip', () => {
  it('toggles its own checked model and says so with aria-pressed', async () => {
    const checked = ref(false)
    const root = mount(() => h(TChip, { label: 'Unread', checked: checked.value, 'onUpdate:checked': (v: boolean) => (checked.value = v) }))
    const main = root.querySelector<HTMLButtonElement>('.t-chip__main')!
    expect(main.getAttribute('aria-pressed')).toBe('false')
    main.click()
    await nextTick()
    expect(checked.value).toBe(true)
    expect(main.getAttribute('aria-pressed')).toBe('true')
    expect(root.querySelector('[data-chip]')!.classList.contains('is-checked')).toBe(true)
  })

  it('removes with its button and with Backspace, named after its label', async () => {
    let closed = 0
    const root = mount(() => h(TChip, { label: 'PDF', icon: 'lucide:file', count: 3, closable: true, onClose: () => (closed += 1) }))
    const close = root.querySelector<HTMLButtonElement>('[data-chip-close]')!
    expect(close.getAttribute('aria-label')).toBe('Remove PDF')
    close.click()
    root.querySelector('.t-chip__main')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Backspace', bubbles: true }))
    await nextTick()
    expect(closed).toBe(2)
    expect(root.querySelector('.t-chip__count')!.textContent).toBe('3')
  })

  it('takes a tier and does nothing when disabled', async () => {
    const checked = ref(false)
    const root = mount(() => h(TChip, { label: 'A', size: 'lg', disabled: true, checked: checked.value, 'onUpdate:checked': (v: boolean) => (checked.value = v) }))
    expect(root.querySelector('[data-chip]')!.getAttribute('data-size')).toBe('lg')
    root.querySelector<HTMLButtonElement>('.t-chip__main')!.click()
    await nextTick()
    expect(checked.value).toBe(false)
  })
})

describe('TChipGroup', () => {
  const chips = () => ['all', 'docs', 'images'].map((value) => h(TChip, { value, label: value }))

  it('single choice: radios, a second press clears unless required', async () => {
    const model = ref<string | null>('all')
    const required = ref(false)
    const root = mount(() =>
      h(TChipGroup, { label: 'Kind', size: 'tiny', required: required.value, modelValue: model.value, 'onUpdate:modelValue': (v: string | null) => (model.value = v) }, chips),
    )
    const group = root.querySelector('[data-chip-group]')!
    expect(group.getAttribute('role')).toBe('radiogroup')
    expect(group.getAttribute('aria-label')).toBe('Kind')
    const mains = all(root, '.t-chip__main')
    expect(mains[0]!.getAttribute('role')).toBe('radio')
    expect(mains[0]!.getAttribute('aria-checked')).toBe('true')
    expect(all(root, '[data-chip]').every((c) => c.getAttribute('data-size') === 'tiny')).toBe(true)
    mains[1]!.click()
    await nextTick()
    expect(model.value).toBe('docs')
    mains[1]!.click()
    await nextTick()
    expect(model.value).toBeNull()
    required.value = true
    model.value = 'images'
    await nextTick()
    mains[2]!.click()
    await nextTick()
    expect(model.value).toBe('images')
  })

  it('single choice: one tab stop, the checked chip, and arrow keys move and choose', async () => {
    const model = ref<string | null>('docs')
    const root = mount(() =>
      h(TChipGroup, { label: 'Kind', modelValue: model.value, 'onUpdate:modelValue': (v: string | null) => (model.value = v) }, chips),
    )
    const mains = () => all(root, '.t-chip__main')
    await nextTick()
    expect(mains().map((m) => m.tabIndex)).toEqual([-1, 0, -1])
    mains()[1]!.focus()
    mains()[1]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await nextTick()
    expect(model.value).toBe('images')
    expect(document.activeElement).toBe(mains()[2])
    expect(mains().map((m) => m.tabIndex)).toEqual([-1, -1, 0])
    mains()[2]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await nextTick()
    expect(model.value).toBe('all')
    mains()[0]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true }))
    await nextTick()
    expect(model.value).toBe('images')
  })

  it('single choice with nothing checked: the first chip that can be pressed is the tab stop', async () => {
    const root = mount(() =>
      h(TChipGroup, { label: 'Kind', modelValue: null }, () => [
        h(TChip, { value: 'a', label: 'a', disabled: true }),
        h(TChip, { value: 'b', label: 'b' }),
        h(TChip, { value: 'c', label: 'c' }),
      ]),
    )
    await nextTick()
    expect(all(root, '.t-chip__main').map((m) => m.tabIndex)).toEqual([-1, 0, -1])
  })

  it('single choice: arrow keys skip a disabled chip', async () => {
    const model = ref<string | null>('a')
    const root = mount(() =>
      h(TChipGroup, { label: 'Kind', modelValue: model.value, 'onUpdate:modelValue': (v: string | null) => (model.value = v) }, () => [
        h(TChip, { value: 'a', label: 'a' }),
        h(TChip, { value: 'b', label: 'b', disabled: true }),
        h(TChip, { value: 'c', label: 'c' }),
      ]),
    )
    all(root, '.t-chip__main')[0]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await nextTick()
    expect(model.value).toBe('c')
  })

  it('multiple choice: every chip stays its own tab stop', () => {
    const root = mount(() => h(TChipGroup, { label: 'Kind', multiple: true, modelValue: [] }, chips))
    expect(all(root, '.t-chip__main').map((m) => m.tabIndex)).toEqual([0, 0, 0])
  })

  it('multiple choice: a group of pressed buttons, the model a list', async () => {
    const model = ref<readonly string[]>(['docs'])
    const root = mount(() =>
      h(TChipGroup, { label: 'Kind', multiple: true, modelValue: model.value, 'onUpdate:modelValue': (v: readonly string[]) => (model.value = v) }, chips),
    )
    expect(root.querySelector('[data-chip-group]')!.getAttribute('role')).toBe('group')
    const mains = all(root, '.t-chip__main')
    expect(mains[1]!.getAttribute('aria-pressed')).toBe('true')
    mains[2]!.click()
    await nextTick()
    expect(model.value).toEqual(['docs', 'images'])
    mains[1]!.click()
    await nextTick()
    expect(model.value).toEqual(['images'])
  })
})

describe('TDescriptions', () => {
  it('pairs labels and values, a dash for an empty one, a slot for its own', () => {
    const root = mount(() =>
      h(
        TDescriptions,
        { items: [{ label: 'Name', value: 'Report' }, { label: 'Owner', value: null }, { label: 'Id', value: 'a1', mono: true, key: 'id' }], columns: 2, size: 'md' },
        { value: ({ item }: { item: { label: string; value?: unknown } }) => (item.label === 'Name' ? h('b', 'custom') : String(item.value ?? '-')) },
      ),
    )
    const dl = root.querySelector('dl')!
    expect(dl.getAttribute('data-size')).toBe('md')
    expect(all(root, 'dt').map((d) => d.textContent?.trim())).toEqual(['Name', 'Owner', 'Id'])
    expect(root.querySelector('dd b')!.textContent).toBe('custom')
    expect(all(root, 'dd')[1]!.textContent?.trim()).toBe('-')
  })

  it('shows a dash for an empty value without a slot', () => {
    const root = mount(() => h(TDescriptions, { items: [{ label: 'Size', value: '' }, { label: 'Kind', value: 'PDF' }], layout: 'vertical' }))
    expect(all(root, 'dd').map((d) => d.textContent?.trim())).toEqual(['-', 'PDF'])
  })
})

describe('TStat', () => {
  it('is a block of label, number, unit, trend and sub line', () => {
    const root = mount(() => h(TStat, { label: 'Revenue', value: '12,400', unit: 'CAD', sub: 'This month', trend: { direction: 'up', text: '+8%' } }))
    const stat = root.querySelector('[data-stat]')!
    expect(stat.tagName).toBe('DIV')
    expect(stat.textContent).toContain('Revenue')
    expect(stat.textContent).toContain('12,400')
    expect(stat.textContent).toContain('CAD')
    expect(stat.textContent).toContain('+8%')
    expect(stat.textContent).toContain('This month')
    expect(stat.querySelector('.is-success, [class*="success"]')).not.toBeNull()
  })

  it('a clickable one is a button that emits select; an href one is a link', async () => {
    let selected = 0
    const root = mount(() =>
      h('div', [
        h(TStat, { label: 'Open', value: 4, clickable: true, size: 'lg', onSelect: () => (selected += 1) }),
        h(TStat, { label: 'Done', value: 9, href: '/done', trend: { direction: 'down', text: '-2', tone: 'success' } }),
      ]),
    )
    const [button, link] = all(root, '[data-stat]')
    expect(button!.tagName).toBe('BUTTON')
    expect(button!.getAttribute('data-size')).toBe('lg')
    button!.click()
    await nextTick()
    expect(selected).toBe(1)
    expect(link!.tagName).toBe('A')
    expect(link!.getAttribute('href')).toBe('/done')
    expect(link!.querySelector('[class*="success"]')).not.toBeNull()
  })
})

describe('TStat tone', () => {
  it('colours the number only, and nothing when unset', () => {
    const root = mount(() =>
      h('div', [
        h(TStat, { label: 'Income', value: '+1,200', tone: 'success' }),
        h(TStat, { label: 'Balance', value: '-40', tone: 'danger' }),
        h(TStat, { label: 'Due', value: '3', tone: 'warning' }),
        h(TStat, { label: 'Zero', value: '0', tone: 'neutral' }),
        h(TStat, { label: 'Plain', value: '7' }),
      ]),
    )
    const values = all(root, '.t-stat__value').map((v) => [...v.classList].filter((c) => c.startsWith('t-stat__value--')))
    expect(values).toEqual([['t-stat__value--success'], ['t-stat__value--danger'], ['t-stat__value--warning'], ['t-stat__value--neutral'], []])
    expect(all(root, '.t-stat__label').some((l) => l.className.includes('--'))).toBe(false)
  })
})

describe('TDialogActions attributes', () => {
  it('puts confirmAttrs and cancelAttrs on the buttons, keeping their own', async () => {
    let confirmed = 0
    let tracked = 0
    const root = mount(() =>
      h(TDialogActions, {
        confirmText: 'Save',
        confirmAttrs: { 'data-testid': 'save', onClick: () => (tracked += 1) },
        cancelAttrs: { 'data-testid': 'cancel', 'aria-describedby': 'why' },
        onConfirm: () => (confirmed += 1),
      }),
    )
    const save = root.querySelector<HTMLButtonElement>('[data-testid="save"]')!
    const cancel = root.querySelector<HTMLButtonElement>('[data-testid="cancel"]')!
    expect(save.hasAttribute('data-dialog-confirm')).toBe(true)
    expect(save.textContent?.trim()).toBe('Save')
    expect(cancel.hasAttribute('data-dialog-cancel')).toBe(true)
    expect(cancel.getAttribute('aria-describedby')).toBe('why')
    save.click()
    await nextTick()
    expect(confirmed).toBe(1)
    expect(tracked).toBe(1)
  })
})

describe('TDateBadge', () => {
  it('reads a date-only string as that calendar day, wherever the reader is', () => {
    const date = toCalendarDate('2026-11-03')!
    expect([date.getFullYear(), date.getMonth(), date.getDate()]).toEqual([2026, 10, 3])
    expect(toCalendarDate('not a date')).toBeNull()
    expect(toCalendarDate(new Date(Number.NaN))).toBeNull()
  })

  it('has the month, the day, the weekday and the whole date, in the language asked for', () => {
    expect(dateBadgeParts('2026-11-03', 'en-US')).toEqual({
      month: 'Nov',
      day: '3',
      weekday: 'Tue',
      full: 'Tuesday, November 3, 2026',
      iso: '2026-11-03',
    })
    const zh = dateBadgeParts('2026-11-03', 'zh-CN')!
    expect(zh.month).toBe('11月')
    expect(zh.weekday).toBe('周二')
  })

  it('is a time element named by the whole date, with a weekday line when asked, a tone and a tier', () => {
    const root = mount(() =>
      h('div', [
        h(TDateBadge, { date: '2026-11-03', locale: 'en-US', size: 'lg', tone: 'danger', weekday: true }),
        h(TDateBadge, { date: new Date(2026, 0, 9), locale: 'en-US' }),
        h(TDateBadge, { date: 'nonsense' }),
      ]),
    )
    const badges = all(root, '[data-date-badge]')
    expect(badges).toHaveLength(2)
    const [first, second] = badges
    expect(first!.tagName).toBe('TIME')
    expect(first!.getAttribute('datetime')).toBe('2026-11-03')
    expect(first!.getAttribute('aria-label')).toBe('Tuesday, November 3, 2026')
    expect(first!.getAttribute('data-size')).toBe('lg')
    expect(first!.classList.contains('t-date-badge--danger')).toBe(true)
    expect(first!.querySelector('.t-date-badge__month')!.textContent).toBe('Nov')
    expect(first!.querySelector('.t-date-badge__day')!.textContent).toBe('3')
    expect(first!.querySelector('.t-date-badge__weekday')!.textContent).toBe('Tue')
    expect(second!.querySelector('.t-date-badge__weekday')).toBeNull()
    expect(second!.classList.contains('t-date-badge--neutral')).toBe(true)
  })
})

describe('TLink', () => {
  it('is an anchor; external opens a new tab safely; a tier sets its type', () => {
    const root = mount(() =>
      h('p', [h(TLink, { href: '/a' }, () => 'Inside'), h(TLink, { href: 'https://x.test', external: true, tone: 'danger', size: 'sm' }, () => 'Out')]),
    )
    const [inside, out] = all(root, '[data-link]')
    expect(inside!.tagName).toBe('A')
    expect(inside!.getAttribute('href')).toBe('/a')
    expect(inside!.getAttribute('target')).toBeNull()
    expect(inside!.classList.contains('t-sized')).toBe(false)
    expect(out!.getAttribute('target')).toBe('_blank')
    expect(out!.getAttribute('rel')).toBe('noopener noreferrer')
    expect(out!.classList.contains('t-link--danger')).toBe(true)
    expect(out!.getAttribute('data-size')).toBe('sm')
  })

  it('without a router, a string `to` is the href', () => {
    const root = mount(() => h(TLink, { to: '/files' }, () => 'Files'))
    expect(root.querySelector('a')!.getAttribute('href')).toBe('/files')
  })

  it('with a router, `to` goes through RouterLink', () => {
    const FakeRouterLink = defineComponent({
      props: { to: { type: [String, Object], required: true } },
      setup: (props, { slots }) => () => h('a', { href: `#router:${String(props.to)}`, 'data-router': '' }, slots.default?.()),
    })
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp(() => h(TLink, { to: '/files' }, () => 'Files'))
    app.component('RouterLink', FakeRouterLink)
    app.mount(host)
    const a = host.querySelector('a')!
    expect(a.hasAttribute('data-router')).toBe(true)
    expect(a.getAttribute('href')).toBe('#router:/files')
  })
})

describe('TKbd', () => {
  it('formats a shortcut for a Mac and for the rest', () => {
    expect(formatShortcut('Mod+Shift+K', true)).toEqual({ caps: ['⌘', '⇧', 'K'], spoken: 'Command Shift K' })
    expect(formatShortcut('Mod+Shift+K', false)).toEqual({ caps: ['Ctrl', 'Shift', 'K'], spoken: 'Control Shift K' })
    expect(formatShortcut(['Alt', 'enter'], true).caps).toEqual(['⌥', '↵'])
    expect(formatShortcut(' Esc ', false)).toEqual({ caps: ['Esc'], spoken: 'Escape' })
    expect(formatShortcut('F5', false).caps).toEqual(['F5'])
  })

  it('draws one cap per key and reads as words', () => {
    const root = mount(() => h(TKbd, { keys: 'Mod+K', mac: false, size: 'tiny' }))
    const kbd = root.querySelector('[data-kbd]')!
    expect(kbd.getAttribute('data-size')).toBe('tiny')
    expect(kbd.getAttribute('aria-label')).toBe('Control K')
    expect(all(root, 'kbd kbd, [data-kbd] kbd').map((k) => k.textContent)).toEqual(['Ctrl', 'K'])
  })
})

describe('TBreadcrumb', () => {
  const path = ['Files', 'Projects', '2026', 'Q4', 'Reports'].map((label) => ({ label, key: label }))

  it('every item but the last is a target; the last is the current page', async () => {
    const seen: Array<[string, number]> = []
    const root = mount(() =>
      h(TBreadcrumb, { items: path.slice(0, 3), onNavigate: (item: { label: string }, index: number) => seen.push([item.label, index]) }),
    )
    expect(root.querySelector('nav')!.getAttribute('aria-label')).toBe('Breadcrumb')
    const links = all(root, '[data-breadcrumb-link]')
    expect(links.map((l) => l.textContent?.trim())).toEqual(['Files', 'Projects'])
    expect(links[0]!.tagName).toBe('BUTTON')
    expect(root.querySelector('[aria-current="page"]')!.textContent?.trim()).toBe('2026')
    links[1]!.click()
    await nextTick()
    expect(seen).toEqual([['Projects', 1]])
  })

  it('an item with an href is a link', () => {
    const root = mount(() => h(TBreadcrumb, { items: [{ label: 'Home', href: '/' }, { label: 'Here' }] }))
    const link = root.querySelector('[data-breadcrumb-link]')!
    expect(link.tagName).toBe('A')
    expect(link.getAttribute('href')).toBe('/')
  })

  it('folds the middle of a long path into a menu', async () => {
    const seen: number[] = []
    const root = mount(() => h(TBreadcrumb, { items: path, maxItems: 4, onNavigate: (_: unknown, index: number) => seen.push(index) }))
    expect(all(root, '[data-breadcrumb-link]').map((l) => l.textContent?.trim())).toEqual(['Files', 'Q4'])
    expect(root.querySelector('[aria-current="page"]')!.textContent?.trim()).toBe('Reports')
    const more = root.querySelector<HTMLButtonElement>('[data-breadcrumb-more]')!
    expect(more.getAttribute('aria-label')).toBe('Show the whole path')
    more.click()
    await nextTick()
    await nextTick()
    const folded = all(document.body, '[data-breadcrumb-folded]')
    expect(folded.map((f) => f.textContent?.trim())).toEqual(['Projects', '2026'])
    folded[1]!.click()
    await nextTick()
    expect(seen).toEqual([2])
  })
})

describe('formatFileSize', () => {
  it('reads bytes in decimal units', () => {
    expect(formatFileSize(980, 'en')).toBe('980 B')
    expect(formatFileSize(12_345, 'en')).toBe('12 KB')
    expect(formatFileSize(3_400_000, 'en')).toBe('3.4 MB')
    expect(formatFileSize(1_000_000, 'en')).toBe('1 MB')
    expect(formatFileSize(1.2e9, 'en')).toBe('1.2 GB')
    expect(formatFileSize(null)).toBe('')
    expect(formatFileSize(-1)).toBe('')
    expect(formatFileSize(Number.NaN)).toBe('')
  })
})

describe('TFileChip', () => {
  it('shows an icon, the name with its extension kept, and the size', () => {
    const root = mount(() => h(TFileChip, { name: 'quarterly-report-final.pdf', bytes: 2_400_000, size: 'md' }))
    const chip = root.querySelector('[data-file-chip]')!
    expect(chip.getAttribute('data-size')).toBe('md')
    expect(root.querySelector('.t-file-chip__end')!.textContent).toBe('.pdf')
    expect(root.querySelector('.t-file-chip__start')!.textContent).toBe('quarterly-report-final')
    expect(root.querySelector('.t-file-chip__meta')!.textContent).toBe('2.4 MB')
    expect(root.querySelector('.t-file-chip__main')!.tagName).toBe('SPAN')
    expect(root.querySelector('[role="progressbar"]')).toBeNull()
  })

  it('while uploading, a percentage and a progress bar', () => {
    const root = mount(() => h(TFileChip, { name: 'photo.png', bytes: 1000, status: 'uploading', progress: 42.4 }))
    expect(root.querySelector('.t-file-chip__meta')!.textContent).toBe('Uploading 42%')
    const bar = root.querySelector('[role="progressbar"]')!
    expect(bar.getAttribute('aria-valuenow')).toBe('42')
    expect(root.querySelector<HTMLElement>('.t-file-chip__fill')!.style.width).toBe('42%')
  })

  it('a download clamps its progress; a failure says so', () => {
    const root = mount(() =>
      h('div', [
        h(TFileChip, { name: 'a.zip', status: 'downloading', progress: 140 }),
        h(TFileChip, { name: 'b.zip', status: 'error' }),
        h(TFileChip, { name: 'c.zip', status: 'error', error: 'Too large' }),
      ]),
    )
    const metas = all(root, '.t-file-chip__meta').map((m) => m.textContent)
    expect(metas).toEqual(['Downloading 100%', 'Failed', 'Too large'])
    expect(all(root, '[data-file-chip]')[1]!.classList.contains('is-error')).toBe(true)
  })

  it('removes with its button, opens when clickable, links when it has an href', async () => {
    let removed = 0
    let opened = 0
    const root = mount(() =>
      h('div', [
        h(TFileChip, { name: 'a.txt', removable: true, clickable: true, onRemove: () => (removed += 1), onOpen: () => (opened += 1) }),
        h(TFileChip, { name: 'b.txt', href: '/files/b.txt', download: 'b.txt' }),
      ]),
    )
    const remove = root.querySelector<HTMLButtonElement>('[data-file-chip-remove]')!
    expect(remove.getAttribute('aria-label')).toBe('Remove a.txt')
    remove.click()
    const mains = all(root, '.t-file-chip__main')
    expect(mains[0]!.tagName).toBe('BUTTON')
    mains[0]!.click()
    await nextTick()
    expect(removed).toBe(1)
    expect(opened).toBe(1)
    expect(mains[1]!.tagName).toBe('A')
    expect(mains[1]!.getAttribute('href')).toBe('/files/b.txt')
    expect(mains[1]!.getAttribute('download')).toBe('b.txt')
  })
})
