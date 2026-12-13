/**
 * Small pieces content pages kept writing by hand, mounted for real:
 *
 * - `TDialog`'s `icon` and `#icon` before the title;
 * - a toolbar icon action's `badge` (a count or a dot on its corner, its words
 *   in the button's name), its value in the phone's "more" menu and the dot on
 *   the "more" button;
 * - a `clickable` `TTag` (a button that emits `click`) and a `readonly`
 *   `TChip` (nothing to press).
 */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, h, nextTick, type App } from 'vue'

const { default: TDialog } = await import('../../src/components/overlay/TDialog.vue')
const { default: TPageToolbar } = await import('../../src/components/layout/TPageToolbar.vue')
const { default: TTag } = await import('../../src/components/controls/TTag.vue')
const { default: TChip } = await import('../../src/components/controls/TChip.vue')
const { foldActions, hasActionBadge, actionBadgeText } = await import('../../src/components/layout/page-toolbar')

let app: App | null = null
let host: HTMLElement | null = null

function mount(render: () => unknown): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render })
  app.mount(host)
  return host
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve()
    await nextTick()
  }
}

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
})

describe('TDialog icon', () => {
  it('puts the icon before the title, hidden from screen readers', async () => {
    mount(() => h(TDialog, { modelValue: true, title: 'report.pdf', icon: 'lucide:file-text' }, () => h('p', 'body')))
    await settle()
    const icon = document.querySelector<HTMLElement>('[data-dialog-icon]')!
    expect(icon.getAttribute('aria-hidden')).toBe('true')
    expect(icon.nextElementSibling!.querySelector('.t-dialog__title')!.textContent).toBe('report.pdf')
  })

  it('takes a picture through #icon, and shows no box without either', async () => {
    mount(() => h(TDialog, { modelValue: true, title: 'App' }, { icon: () => h('img', { src: '/app.png', alt: '' }), default: () => 'x' }))
    await settle()
    expect(document.querySelector('[data-dialog-icon] img')).not.toBeNull()
    app!.unmount()
    document.body.innerHTML = ''
    mount(() => h(TDialog, { modelValue: true, title: 'Plain' }, () => 'x'))
    await settle()
    expect(document.querySelector('[data-dialog-icon]')).toBeNull()
  })
})

describe('toolbar action badge', () => {
  const inbox = { id: 'inbox', label: 'Inbox', icon: 'lucide:inbox', badge: 120, badgeLabel: '120 new' }
  const alerts = { id: 'alerts', label: 'Alerts', icon: 'lucide:bell', badge: true }
  const sort = { id: 'sort', label: 'Sort', icon: 'lucide:arrow-down-up', badge: 0 }

  it('shows a count (99+) or a dot, and nothing for 0', () => {
    expect([inbox, alerts, sort].map(hasActionBadge)).toEqual([true, true, false])
    expect(actionBadgeText(120)).toBe('99+')
    expect(actionBadgeText(7)).toBe('7')
  })

  it('draws the badge on the button and names it', async () => {
    const root = mount(() => h(TPageToolbar, { actions: [inbox, alerts, sort], narrow: false }))
    await settle()
    const button = (id: string) => root.querySelector<HTMLElement>(`[data-toolbar-action="${id}"]`)!
    expect(button('inbox').getAttribute('aria-label')).toBe('Inbox, 120 new')
    expect(button('inbox').querySelector('[data-toolbar-badge]')!.textContent).toBe('99+')
    expect(button('alerts').querySelector('[data-toolbar-badge]')!.classList.contains('is-dot')).toBe(true)
    expect(button('sort').querySelector('[data-toolbar-badge]')).toBeNull()
  })

  it('folds the count into the menu row and dots the "more" button on a phone', async () => {
    expect(foldActions([inbox, sort], '✓').map((item) => item.value)).toEqual(['99+', undefined])
    const root = mount(() => h(TPageToolbar, { actions: [inbox, sort], narrow: true }))
    await settle()
    expect(root.querySelector('[data-toolbar-more] [data-toolbar-badge]')).not.toBeNull()
  })
})

describe('TTag clickable, TChip readonly', () => {
  it('makes a tag a button that emits click', () => {
    let clicks = 0
    const root = mount(() => h(TTag, { clickable: true, tone: 'danger', onClick: () => (clicks += 1) }, () => 'Failed'))
    const tag = root.querySelector<HTMLButtonElement>('.t-tag')!
    expect(tag.tagName).toBe('BUTTON')
    expect(tag.type).toBe('button')
    tag.click()
    expect(clicks).toBe(1)
  })

  it('keeps a plain tag a span', () => {
    const root = mount(() => h(TTag, null, () => 'Online'))
    expect(root.querySelector('.t-tag')!.tagName).toBe('SPAN')
  })

  it('makes a read-only chip with nothing to press, its remove button still there', async () => {
    let closed = 0
    const root = mount(() => h(TChip, { readonly: true, closable: true, label: 'PDF', count: 3, onClose: () => (closed += 1) }))
    expect(root.querySelector('[data-chip-readonly]')!.textContent).toContain('PDF')
    expect(root.querySelector('.t-chip__main')!.tagName).toBe('SPAN')
    expect(root.querySelector('[aria-pressed]')).toBeNull()
    root.querySelector<HTMLButtonElement>('[data-chip-close]')!.click()
    expect(closed).toBe(1)
  })
})

const { default: TCount } = await import('../../src/components/controls/TCount.vue')

describe('TCount', () => {
  it('shows the number, 0 included, max+ above max, and its words for a screen reader', () => {
    const root = mount(() => [h(TCount, { value: 0 }), h(TCount, { value: 1500, max: 999, label: '1500 files' })])
    const counts = Array.from(root.querySelectorAll('[data-count]'))
    expect(counts[0]!.textContent).toBe('0')
    expect(counts[1]!.querySelector('[aria-hidden]')!.textContent).toBe('999+')
    expect(counts[1]!.querySelector('.sr-only')!.textContent).toBe('1500 files')
  })
})

const { default: TDivider } = await import('../../src/components/controls/TDivider.vue')
const { default: TCard } = await import('../../src/components/layout/TCard.vue')
const { default: TContentPage } = await import('../../src/components/layout/TContentPage.vue')
const { useContentNarrow, BREAKPOINTS } = await import('../../src/headless/content-narrow')
const { defineComponent } = await import('vue')

describe('TDivider', () => {
  it('is a separator named by its words, as a line or a wave', () => {
    const root = mount(() => [h(TDivider), h(TDivider, { label: 'Earlier', variant: 'wave', align: 'start' })])
    const [plain, wave] = Array.from(root.querySelectorAll<HTMLElement>('[data-divider]'))
    expect(plain!.getAttribute('role')).toBe('separator')
    expect(plain!.classList.contains('has-label')).toBe(false)
    expect(wave!.getAttribute('aria-label')).toBe('Earlier')
    expect(wave!.className).toContain('t-divider--wave')
    expect(wave!.className).toContain('t-divider--start')
    expect(wave!.querySelector('.t-divider__label')!.textContent).toBe('Earlier')
  })
})

describe('TCard tagTone', () => {
  it('draws a toned tag as a TTag, a plain one as the grey word', () => {
    const root = mount(() => [h(TCard, { title: 'Deploy', tag: 'Failed', tagTone: 'danger' }), h(TCard, { title: 'Draft', tag: 'Draft' })])
    const tags = Array.from(root.querySelectorAll<HTMLElement>('[data-card-tag]'))
    expect(tags[0]!.classList.contains('t-tag--danger')).toBe(true)
    expect(tags[1]!.classList.contains('t-card__tag')).toBe(true)
  })
})

describe('useContentNarrow', () => {
  const Probe = defineComponent({
    setup() {
      const narrow = useContentNarrow()
      return () => h('i', { 'data-probe': String(narrow.value) })
    },
  })

  it('follows the content page it sits in', () => {
    const root = mount(() => [h(TContentPage, { narrow: true }, () => h(Probe)), h(TContentPage, { narrow: false }, () => h(Probe))])
    expect(Array.from(root.querySelectorAll('[data-probe]')).map((el) => el.getAttribute('data-probe'))).toEqual(['true', 'false'])
  })

  it('falls back to the window outside one, by a named width', () => {
    expect(BREAKPOINTS).toEqual({ phone: 480, narrow: 768, wide: 1040 })
    const root = mount(() => h(Probe))
    expect(root.querySelector('[data-probe]')!.getAttribute('data-probe')).toBe(String(window.innerWidth < 768))
  })
})
