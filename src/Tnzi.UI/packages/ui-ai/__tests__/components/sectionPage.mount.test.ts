/**
 * The pieces of a page made of sections and its settings, mounted for real:
 *
 * - `TSectionPage`: the rail lists the sections in groups with headings, icons
 *   and badges, marks the open one, emits `update:modelValue` on a pick, shows
 *   the open section's slot; narrow, the rail is gone and the open section's
 *   `TContentPage` leads its toolbar with the section menu (a detail's back
 *   button replaces it), whose menu lists the groups and picks a section;
 * - `TSidebarNav`: a collapsed group sums up its items' badges on its heading
 *   (counts added up, a dot for a word, the most urgent tone), an open one shows
 *   none, and the collapsed groups are remembered under `storageKey`;
 * - `TStatusTag`: each status's tone, dot and words, the page's own word, the
 *   dot alone with its words for a screen reader;
 * - `TNotice`: `danger` and `error` are one tone, announced; `#actions`;
 * - `TSettingGroup`'s `tip` and `#end`, `TSettingRow`'s `tipWidth`;
 * - `TSettingsDialog`'s group headings and the open section's tip.
 */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue'

const { default: TSectionPage } = await import('../../src/components/layout/TSectionPage.vue')
const { default: TContentPage } = await import('../../src/components/layout/TContentPage.vue')
const { default: TSidebarNav } = await import('../../src/components/layout/TSidebarNav.vue')
const { default: TStatusTag } = await import('../../src/components/controls/TStatusTag.vue')
const { default: TNotice } = await import('../../src/components/controls/TNotice.vue')
const { default: TSettingGroup } = await import('../../src/components/layout/TSettingGroup.vue')
const { default: TSettingRow } = await import('../../src/components/layout/TSettingRow.vue')
const { default: TSettingsDialog } = await import('../../src/components/overlay/TSettingsDialog.vue')
const { STATUS_KINDS } = await import('../../src/components/controls/status')

let app: App | null = null
let host: HTMLElement | null = null

function mount(root: Component): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(root)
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
  localStorage.clear()
  document.body.innerHTML = ''
})

const all = (root: ParentNode, selector: string) => Array.from(root.querySelectorAll<HTMLElement>(selector))

const sections = [
  { id: 'activity', label: 'Activity', icon: 'lucide:activity' },
  { id: 'pending', label: 'Pending', icon: 'lucide:inbox', badge: 3, badgeTone: 'warning' as const, badgeLabel: '3 waiting' },
  { id: 'database', label: 'Database', icon: 'lucide:database', group: 'data' },
  { id: 'storage', label: 'Storage', icon: 'lucide:hard-drive', group: 'data', badge: 'New' },
  { id: 'general', label: 'General', icon: 'lucide:settings', group: 'setup' },
]
const groupLabels = { data: 'Data', setup: 'Setup' }

function sectionPage(narrow: boolean, active = ref('activity'), detail = ref(false), reselected: string[] = [], railHeader = false) {
  return defineComponent({
    setup() {
      return () =>
        h(
          TSectionPage,
          {
            sections,
            groupLabels,
            label: 'Project',
            narrow,
            modelValue: active.value,
            'onUpdate:modelValue': (id: string) => (active.value = id),
            onReselect: (id: string) => {
              reselected.push(id)
              detail.value = false
            },
          },
          {
            ...(railHeader
              ? { 'rail-header': ({ narrow }: { narrow: boolean }) => h('div', { class: 'project-name', 'data-narrow': String(narrow) }, 'Tnzi.NET') }
              : {}),
            default: ({ section }: { section: { id: string; label: string } }) =>
              h(
                TContentPage,
                { backLabel: detail.value ? section.label : undefined },
                { end: () => h('button', { class: 'own-action' }, 'New'), default: () => h('p', { class: 'body' }, `Body of ${section.id}`) },
              ),
          },
        )
    },
  })
}

describe('TSectionPage, wide', () => {
  it('lists the sections in their groups, with headings, badges and the open one marked', async () => {
    const root = mount(sectionPage(false))
    await settle()
    const titles = all(root, '[data-section-group-title]').map((el) => el.textContent?.trim())
    expect(titles).toEqual(['Data', 'Setup'])
    const items = all(root, '[data-section-id]')
    expect(items.map((el) => el.dataset.sectionId)).toEqual(['activity', 'pending', 'database', 'storage', 'general'])
    expect(items[0]!.getAttribute('aria-current')).toBe('page')
    const badges = all(root, '[data-section-badge]')
    expect(badges.map((el) => el.textContent?.trim())).toEqual(['33 waiting', 'New'])
    expect(badges[0]!.dataset.badgeTone).toBe('warning')
    expect(root.querySelector('nav')!.getAttribute('aria-label')).toBe('Project')
    expect(root.querySelector('.body')!.textContent).toBe('Body of activity')
    expect(root.querySelector('[data-section-switcher]')).toBeNull()
  })

  it('picks a section and shows its content', async () => {
    const active = ref('activity')
    const root = mount(sectionPage(false, active))
    await settle()
    root.querySelector<HTMLButtonElement>('[data-section-id="database"]')!.click()
    await settle()
    expect(active.value).toBe('database')
    expect(root.querySelector('.body')!.textContent).toBe('Body of database')
    expect(root.querySelector('[data-section-pane]')!.getAttribute('aria-label')).toBe('Database')
  })

  it('reports a pick of the open section as reselect, so a record page can go back to its list', async () => {
    const active = ref('database')
    const detail = ref(true)
    const reselected: string[] = []
    const root = mount(sectionPage(false, active, detail, reselected))
    await settle()
    expect(root.querySelector('[data-content-page-back], .t-content-page__back')).not.toBeNull()
    root.querySelector<HTMLButtonElement>('[data-section-id="database"]')!.click()
    await settle()
    expect(reselected).toEqual(['database'])
    expect(active.value).toBe('database')
    expect(detail.value).toBe(false)
    root.querySelector<HTMLButtonElement>('[data-section-id="general"]')!.click()
    await settle()
    expect(reselected).toEqual(['database'])
    expect(active.value).toBe('general')
  })

  it('draws the rail header in the rail only, told it is not narrow', async () => {
    const root = mount(sectionPage(false, ref('activity'), ref(false), [], true))
    await settle()
    expect(root.querySelector('[data-section-narrow-header]')).toBeNull()
    const names = root.querySelectorAll('.t-section-page__rail .project-name')
    expect(names).toHaveLength(1)
    expect(names[0]!.getAttribute('data-narrow')).toBe('false')
  })

  it('opens the first section for an id it does not know', async () => {
    const root = mount(sectionPage(false, ref('gone')))
    await settle()
    expect(root.querySelector('.body')!.textContent).toBe('Body of activity')
  })
})

describe('TSectionPage, narrow', () => {
  it('folds the list into a menu that leads the section toolbar, before its own controls', async () => {
    const active = ref('activity')
    const root = mount(sectionPage(true, active))
    await settle()
    expect(root.querySelector('.t-section-page__rail')).toBeNull()
    const toolbar = root.querySelector('.t-content-page__toolbar')!
    const switcher = toolbar.querySelector('[data-section-switcher]')!
    expect(switcher).not.toBeNull()
    expect(toolbar.firstElementChild!.contains(switcher)).toBe(true)
    const button = switcher.querySelector<HTMLButtonElement>('.t-section-switcher__button')!
    expect(button.textContent).toContain('Activity')
    expect(button.getAttribute('aria-label')).toBe('Project: Activity')
    // Another section has a badge: a dot on the button says so.
    expect(button.querySelector('.t-section-switcher__dot--warning')).not.toBeNull()

    button.click()
    await settle()
    const menu = document.body
    expect(all(menu, '.t-section-switcher__group').map((el) => el.textContent)).toEqual(['Data', 'Setup'])
    const entries = all(menu, '[role="menuitem"][data-section-id]')
    expect(entries.map((el) => el.dataset.sectionId)).toEqual(['activity', 'pending', 'database', 'storage', 'general'])
    entries[4]!.click()
    await settle()
    expect(active.value).toBe('general')
    expect(root.querySelector('.body')!.textContent).toBe('Body of general')
  })

  it('keeps the rail header at the head of the open section, above its toolbar', async () => {
    const root = mount(sectionPage(true, ref('activity'), ref(false), [], true))
    await settle()
    const header = root.querySelector('[data-section-narrow-header]')!
    expect(header).not.toBeNull()
    expect(header.textContent).toBe('Tnzi.NET')
    expect(header.querySelector('.project-name')!.getAttribute('data-narrow')).toBe('true')
    const pane = root.querySelector('[data-section-pane]')!
    expect(pane.firstElementChild).toBe(header)
    expect(header.compareDocumentPosition(pane.querySelector('[data-section-switcher]')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(root.querySelectorAll('.project-name')).toHaveLength(1)
  })

  it('has no narrow header without a rail header', async () => {
    const root = mount(sectionPage(true))
    await settle()
    expect(root.querySelector('[data-section-narrow-header]')).toBeNull()
  })

  it('reports the open section picked again from the menu as reselect', async () => {
    const active = ref('activity')
    const reselected: string[] = []
    const root = mount(sectionPage(true, active, ref(false), reselected))
    await settle()
    root.querySelector<HTMLButtonElement>('.t-section-switcher__button')!.click()
    await settle()
    all(document.body, '[role="menuitem"][data-section-id="activity"]')[0]!.click()
    await settle()
    expect(reselected).toEqual(['activity'])
    expect(active.value).toBe('activity')
  })

  it('shows a detail page\'s back button instead of the menu', async () => {
    const root = mount(sectionPage(true, ref('activity'), ref(true)))
    await settle()
    expect(root.querySelector('[data-section-switcher]')).toBeNull()
    expect(root.querySelector('[data-content-page-back]')).not.toBeNull()
  })
})

describe('TSidebarNav group summary', () => {
  const groups = [
    {
      id: 'apps',
      label: 'Apps',
      collapsible: true,
      defaultCollapsed: true,
      items: [
        { id: 'mail', label: 'Mail', badge: 4 },
        { id: 'news', label: 'News', badge: 2, badgeTone: 'warning' as const },
        { id: 'books', label: 'Books', badge: 1, badgeTone: 'danger' as const },
        { id: 'notes', label: 'Notes' },
      ],
    },
    { id: 'words', label: 'Words', collapsible: true, defaultCollapsed: true, items: [{ id: 'a', label: 'A', badge: 'New' }, { id: 'b', label: 'B', badge: 1 }] },
    { id: 'quiet', label: 'Quiet', collapsible: true, defaultCollapsed: true, items: [{ id: 'c', label: 'C' }] },
  ]

  function nav(storageKey: string | null = null) {
    return () => h(TSidebarNav, { groups, storageKey })
  }

  it('sums the counts up in the most urgent tone while collapsed, and names it to a screen reader', async () => {
    const root = mount(nav())
    await settle()
    const heads = all(root, '.t-sidebar-nav__head-label')
    const badge = heads[0]!.querySelector<HTMLElement>('[data-group-badge]')!
    expect(badge.textContent).toBe('7')
    expect(badge.dataset.badgeTone).toBe('danger')
    expect(heads[0]!.getAttribute('aria-label')).toBe('Expand Apps, 7 inside')
  })

  it('is a dot when a badge is a word, and nothing for a group without badges', async () => {
    const root = mount(nav())
    await settle()
    const heads = all(root, '.t-sidebar-nav__head-label')
    const dot = heads[1]!.querySelector<HTMLElement>('[data-group-badge]')!
    expect(dot.classList.contains('t-sidebar-nav__group-badge--dot')).toBe(true)
    expect(dot.textContent).toBe('')
    expect(dot.dataset.badgeTone).toBeUndefined()
    expect(heads[1]!.getAttribute('aria-label')).toBe('Expand Words, something new inside')
    expect(heads[2]!.querySelector('[data-group-badge]')).toBeNull()
  })

  it('shows no summary while open', async () => {
    const root = mount(nav())
    await settle()
    const head = all(root, '.t-sidebar-nav__head-label')[0]!
    head.click()
    await settle()
    expect(head.querySelector('[data-group-badge]')).toBeNull()
    expect(head.getAttribute('aria-label')).toBe('Collapse Apps')
  })

  it('remembers the collapsed groups by id under its storage key', async () => {
    let root = mount(nav('nav-test'))
    await settle()
    all(root, '.t-sidebar-nav__head-label')[0]!.click()
    await settle()
    expect(JSON.parse(localStorage.getItem('nav-test')!)).toEqual({ apps: false })
    app!.unmount()
    host!.remove()
    root = mount(nav('nav-test'))
    await settle()
    const head = all(root, '.t-sidebar-nav__head-label')[0]!
    expect(head.getAttribute('aria-expanded')).toBe('true')
  })

  it('keeps nothing without a key', async () => {
    const root = mount(nav())
    await settle()
    all(root, '.t-sidebar-nav__head-label')[0]!.click()
    await settle()
    expect(localStorage.length).toBe(0)
  })
})

describe('TStatusTag', () => {
  it('gives each status its tone, a dot and its words', async () => {
    const root = mount(() => h('div', STATUS_KINDS.map((status) => h(TStatusTag, { status }))))
    await settle()
    const tags = all(root, '.t-status-tag')
    expect(tags.map((el) => [el.dataset.status, [...el.classList].find((c) => /^t-tag--(?!dot)/.test(c)), el.textContent?.trim()])).toEqual([
      ['pending', 't-tag--neutral', 'Waiting'],
      ['running', 't-tag--info', 'In progress'],
      ['success', 't-tag--success', 'Done'],
      ['attention', 't-tag--warning', 'Needs you'],
      ['failed', 't-tag--danger', 'Failed'],
      ['ended', 't-tag--neutral', 'Ended'],
    ])
    expect(tags.every((el) => el.querySelector('.t-tag__dot'))).toBe(true)
    expect(tags[1]!.classList.contains('t-status-tag--running')).toBe(true)
  })

  it('takes the page\'s own word and keeps the status\'s colour', async () => {
    const root = mount(() => h('div', [h(TStatusTag, { status: 'running', label: 'Building' }), h(TStatusTag, { status: 'success' }, () => 'Merged')]))
    await settle()
    const tags = all(root, '.t-status-tag')
    expect(tags.map((el) => el.textContent?.trim())).toEqual(['Building', 'Merged'])
    expect(tags[0]!.classList.contains('t-tag--info')).toBe(true)
  })

  it('as a dot alone, carries its words for a screen reader', async () => {
    const root = mount(() => h(TStatusTag, { status: 'failed', dotOnly: true }))
    await settle()
    const tag = root.querySelector<HTMLElement>('.t-status-tag')!
    expect(tag.getAttribute('role')).toBe('img')
    expect(tag.getAttribute('aria-label')).toBe('Failed')
    expect(tag.classList.contains('t-status-tag--danger')).toBe(true)
  })
})

describe('TNotice', () => {
  it('treats danger and error as one tone, announced', async () => {
    const root = mount(() => h('div', [h(TNotice, { tone: 'danger' }, () => 'A'), h(TNotice, { tone: 'error' }, () => 'B')]))
    await settle()
    const notices = all(root, '.t-notice')
    expect(notices.map((el) => [el.dataset.tone, el.getAttribute('role')])).toEqual([
      ['danger', 'alert'],
      ['danger', 'alert'],
    ])
  })

  it('puts #actions at its end', async () => {
    const root = mount(() => h(TNotice, { tone: 'info' }, { default: () => 'Allow notifications?', actions: () => h('button', 'Allow') }))
    await settle()
    const notice = root.querySelector('.t-notice')!
    expect(notice.classList.contains('t-notice--actions')).toBe(true)
    expect(notice.querySelector('.t-notice__actions button')!.textContent).toBe('Allow')
    expect(notice.getAttribute('role')).toBeNull()
  })
})

describe('setting pieces', () => {
  it('TSettingGroup puts its tip beside the heading and #end at the line\'s end', async () => {
    const root = mount(() =>
      h(TSettingGroup, { title: 'Usage', tip: 'Counted per day.', tipWidth: 'md' }, { end: () => h('button', { class: 'range' }, '7 days'), default: () => h('p', 'rows') }),
    )
    await settle()
    const head = root.querySelector('.t-setting-group__head')!
    expect(head.querySelector('h3')!.textContent?.trim()).toBe('Usage')
    expect(head.querySelector('h3 [data-info-tip-button]')).toBeNull()
    expect(head.querySelector('[data-setting-group-tip] [data-info-tip-button]')).not.toBeNull()
    expect(head.querySelector('[data-setting-group-end] .range')).not.toBeNull()
  })

  it('TSettingGroup with only #end still draws the line', async () => {
    const root = mount(() => h(TSettingGroup, null, { end: () => h('button', { class: 'range' }, 'x') }))
    await settle()
    expect(root.querySelector('.t-setting-group__head .range')).not.toBeNull()
    expect(root.querySelector('h3')).toBeNull()
  })

  it('TSettingRow passes tipWidth to its tip\'s panel', async () => {
    const root = mount(() => h(TSettingRow, { label: 'Region', tip: 'Where the data lives.', tipWidth: 360 }))
    await settle()
    root.querySelector<HTMLButtonElement>('[data-info-tip-button]')!.click()
    await settle()
    const panel = document.querySelector<HTMLElement>('[data-popover]')!
    expect(panel.style.width || panel.style.getPropertyValue('--t-popover-width')).toContain('360')
  })
})

describe('TSettingsDialog headings and section tip', () => {
  it('titles the groups it has a label for and heads the pane with the open section, its tip beside the heading', async () => {
    const open = ref(true)
    const active = ref('db')
    mount(() =>
      h(
        TSettingsDialog,
        {
          modelValue: open.value,
          narrow: false,
          activeSection: active.value,
          'onUpdate:activeSection': (id: string) => (active.value = id),
          groupLabels: { data: 'Data' },
          sections: [
            { id: 'general', label: 'General' },
            { id: 'db', label: 'Database', group: 'data', tip: 'The session\'s own copy.' },
            { id: 'files', label: 'Files', group: 'data' },
            { id: 'skills', label: 'Skills', group: 'agent' },
          ],
        },
        { default: () => h('p', 'pane') },
      ),
    )
    await settle()
    expect(all(document, '[data-section-group-title]').map((el) => el.textContent?.trim())).toEqual(['Data'])
    const pane = document.querySelector('[data-settings-pane]')!
    const head = pane.querySelector('[data-settings-pane-head]')!
    expect(head.querySelector('h2')!.textContent).toBe('Database')
    expect(pane.getAttribute('aria-labelledby')).toBe(head.querySelector('h2')!.id)
    const tips = all(document, '[data-section-tip]')
    expect(tips.length).toBe(1)
    expect(head.contains(tips[0]!)).toBe(true)
    expect(document.querySelector('.t-settings__nav [data-section-tip]')).toBeNull()
    expect(tips[0]!.querySelector('[data-info-tip-button]')!.getAttribute('aria-label')).toBe('Database')
    document.querySelector<HTMLButtonElement>('[data-section-id="files"]')!.click()
    await settle()
    // Every pane is headed once any section has a tip; a section without one has no ⓘ.
    expect(pane.querySelector('[data-settings-pane-head] h2')!.textContent).toBe('Files')
    expect(all(document, '[data-section-tip]').length).toBe(0)
  })

  it('heads no pane when no section has a tip, unless paneHeading asks', async () => {
    const sections = [{ id: 'general', label: 'General' }, { id: 'files', label: 'Files' }]
    const heading = ref<boolean | undefined>(undefined)
    mount(() => h(TSettingsDialog, { modelValue: true, narrow: false, sections, paneHeading: heading.value }, { default: () => h('p', 'pane') }))
    await settle()
    const pane = document.querySelector('[data-settings-pane]')!
    expect(pane.querySelector('[data-settings-pane-head]')).toBeNull()
    expect(pane.getAttribute('aria-label')).toBe('General')
    heading.value = true
    await settle()
    expect(pane.querySelector('[data-settings-pane-head] h2')!.textContent).toBe('General')
  })
})
