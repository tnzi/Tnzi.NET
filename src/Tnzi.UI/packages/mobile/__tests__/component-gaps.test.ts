/**
 * Gaps found building a phone app on the package: badge tones, the segmented
 * control's pressed state and hint dot, chips with a colour mark, swatch and
 * date-time pickers, swipe actions in package colours, a page changing its
 * own query in place, lazy first pages, a sortable list in a sheet, and the
 * shadow, scrim, toggle and composer tokens.
 */
import { readFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, provide, shallowReactive } from 'vue'
import { mount } from '@vue/test-utils'
import TMobileListItem from '../src/components/list/TMobileListItem.vue'
import TMobileSegmented from '../src/components/form/TMobileSegmented.vue'
import TMobileChips from '../src/components/form/TMobileChips.vue'
import TMobileSwatchPicker from '../src/components/form/TMobileSwatchPicker.vue'
import TMobileDateTimeRow from '../src/components/form/TMobileDateTimeRow.vue'
import TMobileSwipeAction from '../src/components/list/TMobileSwipeAction.vue'
import TMobileSheet from '../src/components/overlay/TMobileSheet.vue'
import { MOBILE_COMPONENTS } from '../src/components/register'
import { asyncPage } from '../src/engine/routes'
import { lendPageFrameToSorting } from '../src/engine/sortable-frame'
import { holdSheetOpen } from '../src/engine/shell'
import { formatDatePill, formatTimePill, joinDateTime, localDateString, splitDateTime } from '../src/headless/date-time'
import { patchQuery, urlWithQuery, useMobilePageQuery } from '../src/headless/page-query'
import { MOBILE_VIEW_KEY, type MobileViewContext } from '../src/headless/mobile-shell'
import { provideMobileRoute, type MobileRouteInfo } from '../src/headless/mobile-routes'
import { createMobileStacks, type MobileStack } from '../src/headless/mobile-stacks'
import { createViewTitles } from '../src/headless/view-titles'
import { MOBILE_THEME_TOKENS } from '../src/theme/tokens'
import { MOBILE_CATEGORY_COLORS, MOBILE_ON_COLOR, MOBILE_SCRIM, MOBILE_SHADOWS, mobileOnCategoryColor, mobileShadow } from '../src/theme/variables'

const srcDir = join(resolve(dirname(fileURLToPath(import.meta.url)), '../src'))
const readSrc = (path: string) => readFileSync(join(srcDir, path), 'utf8')

/** An engine component as a plain element carrying its props as data attributes and its slots. */
const engine = (name: string, tag = 'div') => defineComponent({
  name,
  inheritAttrs: false,
  props: { color: String, badge: [String, Number], badgeColor: String, title: String, disabled: Boolean },
  setup: (props, { slots, attrs }) => () => h(tag, {
    ...attrs,
    'data-engine': name,
    'data-color': props.color,
    'data-badge-color': props.badgeColor,
    'data-badge': props.badge,
  }, [props.title, ...Object.values(slots).flatMap(s => s?.() ?? [])]),
})

describe('TMobileListItem badgeTone', () => {
  const stubs = { 'f7-list-item': engine('f7-list-item', 'li') }

  it('marks the row with the tone and drops the engine colour', () => {
    const w = mount(TMobileListItem, { props: { title: 'Inbox', badge: 3, badgeTone: 'danger', badgeColor: 'blue' }, global: { stubs } })
    const row = w.find('[data-engine="f7-list-item"]')
    expect(row.classes()).toContain('tnzi-mobile-list-item--badge-danger')
    expect(row.attributes('data-badge-color')).toBeUndefined()
  })

  it('without a tone the engine colour still applies', () => {
    const w = mount(TMobileListItem, { props: { title: 'Inbox', badge: 3, badgeColor: 'blue' }, global: { stubs } })
    expect(w.find('[data-engine="f7-list-item"]').attributes('data-badge-color')).toBe('blue')
  })

  it('every tone has its colours in the engine stylesheet', () => {
    const css = readSrc('engine/components.css')
    for (const tone of ['accent', 'danger', 'neutral']) {
      expect(css).toContain(`.tnzi-mobile-list-item--badge-${tone}`)
      expect(css).toContain(`--tnzi-mobile-badge-${tone}-bg`)
    }
  })
})

describe('TMobileSegmented', () => {
  const stubs = { 'f7-segmented': engine('f7-segmented'), 'f7-button': engine('f7-button', 'button') }
  const options = [{ label: 'Open', value: 'open', dot: true }, { label: 'Done', value: 'done' }, { label: 'Old', value: 'old', disabled: true }]

  it('is a named group of pressed buttons, with a dot on the options asking for one', () => {
    const w = mount(TMobileSegmented, { props: { options, modelValue: 'done', label: 'Status' }, global: { stubs } })
    const group = w.find('[role="group"]')
    expect(group.attributes('aria-label')).toBe('Status')
    const buttons = w.findAll('.tnzi-mobile-segmented__option')
    expect(buttons.map(b => b.attributes('aria-pressed'))).toEqual(['false', 'true', 'false'])
    expect(buttons[2]!.attributes('aria-disabled')).toBe('true')
    expect(buttons[0]!.find('.tnzi-mobile-segmented__dot').exists()).toBe(true)
    expect(buttons[1]!.find('.tnzi-mobile-segmented__dot').exists()).toBe(false)
  })

  it("draws an option's icon before its label, hidden from screen readers, and an option without one as before", () => {
    const w = mount(TMobileSegmented, {
      props: { options: [{ label: 'List', value: 'list', icon: 'lucide:list', dot: true }, { label: 'Board', value: 'board' }], modelValue: 'list' },
      global: { stubs },
    })
    const [withIcon, plain] = w.findAll('.tnzi-mobile-segmented__option')
    const content = withIcon!.find('.tnzi-mobile-segmented__content')
    expect(content.exists()).toBe(true)
    const parts = content.element.children
    expect(parts[0]!.classList.contains('tnzi-mobile-segmented__icon')).toBe(true)
    expect(parts[0]!.getAttribute('aria-hidden')).toBe('true')
    expect(parts[1]!.classList.contains('tnzi-mobile-segmented__label')).toBe(true)
    expect(parts[1]!.textContent).toBe('List')
    // The dot stays the option's own, outside the icon and label.
    expect(withIcon!.find(':scope > .tnzi-mobile-segmented__dot').exists()).toBe(true)
    // No icon: the label is the option's text, with no wrapper (unchanged markup).
    expect(plain!.find('.tnzi-mobile-segmented__content').exists()).toBe(false)
    expect(plain!.find('.tnzi-mobile-segmented__icon').exists()).toBe(false)
    expect(plain!.text()).toBe('Board')
  })

  it('sizes and spaces the icon through its two variables, and lets the label truncate beside it', () => {
    const sfc = readSrc('components/form/TMobileSegmented.vue')
    expect(sfc).toMatch(/gap:\s*var\(--tnzi-mobile-segmented-icon-gap, 5px\)/)
    expect(sfc).toMatch(/width:\s*var\(--tnzi-mobile-segmented-icon-size, 16px\)/)
    expect(sfc).toMatch(/\.tnzi-mobile-segmented__label\s*\{[^}]*text-overflow:\s*ellipsis/)
    expect(sfc).toMatch(/\.tnzi-mobile-segmented__icon\s*\{[^}]*flex-shrink:\s*0/)
  })
})

describe('TMobileChips marks', () => {
  const options = [
    { label: 'Food', value: 'food', color: 'green' },
    { label: 'Rent', value: 'rent', color: '#123456' },
    { label: 'Other', value: 'other' },
  ]

  it('draws a category colour or any CSS colour before the label', () => {
    const w = mount(TMobileChips, { props: { options, modelValue: 'food' } })
    const marks = w.findAll('.tnzi-mobile-chip__mark')
    expect(marks).toHaveLength(2)
    expect(marks[0]!.attributes('style')).toContain('var(--tnzi-mobile-color-green)')
    expect(marks[1]!.attributes('style')).toContain('#123456')
  })

  it('the leading slot replaces the mark and knows whether the chip is chosen', () => {
    const w = mount(TMobileChips, {
      props: { options, modelValue: 'rent' },
      slots: { leading: ({ option, chosen }: { option: { value: string }; chosen: boolean }) => h('i', { class: 'lead' }, `${option.value}:${chosen}`) },
    })
    expect(w.findAll('.lead').map(n => n.text())).toEqual(['food:false', 'rent:true', 'other:false'])
    expect(w.find('.tnzi-mobile-chip__mark').exists()).toBe(false)
  })
})

describe('TMobileSwatchPicker', () => {
  it('offers the category colours by default, as a radio group moved with the arrow keys', async () => {
    const w = mount(TMobileSwatchPicker, { props: { modelValue: 'blue', label: 'Colour' } })
    const group = w.find('[role="radiogroup"]')
    expect(group.attributes('aria-label')).toBe('Colour')
    const radios = w.findAll('[role="radio"]')
    expect(radios.length).toBeGreaterThanOrEqual(13)
    const chosen = radios.filter(r => r.attributes('aria-checked') === 'true')
    expect(chosen).toHaveLength(1)
    expect(chosen[0]!.attributes('tabindex')).toBe('0')
    await group.trigger('keydown', { key: 'ArrowRight' })
    const emitted = w.emitted('update:modelValue')
    expect(emitted?.at(-1)?.[0]).not.toBe('blue')
  })

  it('takes options of its own', async () => {
    const w = mount(TMobileSwatchPicker, { props: { modelValue: null, options: [{ value: 'a', label: 'A', color: '#f00' }, { value: 'b', label: 'B', color: '#0f0' }] } })
    const radios = w.findAll('[role="radio"]')
    expect(radios).toHaveLength(2)
    await radios[1]!.trigger('click')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual(['b'])
  })
})

describe('date-time values', () => {
  it('splits and joins local values, filling the part not chosen yet', () => {
    expect(splitDateTime('2026-12-05T14:30')).toEqual({ date: '2026-12-05', time: '14:30' })
    expect(splitDateTime('2026-12-05T14:30:15')).toEqual({ date: '2026-12-05', time: '14:30' })
    expect(splitDateTime('nonsense')).toEqual({ date: null, time: null })
    expect(splitDateTime(null)).toEqual({ date: null, time: null })
    expect(joinDateTime({ date: '2026-12-05', time: null }, '2026-01-01', '09:00')).toBe('2026-12-05T09:00')
    expect(joinDateTime({ date: null, time: '18:00' }, '2026-01-01', '09:00')).toBe('2026-01-01T18:00')
    expect(joinDateTime({ date: null, time: null }, '2026-01-01', '09:00')).toBeNull()
    expect(localDateString(new Date(2026, 0, 7))).toBe('2026-01-07')
  })

  it('shows the value in the language given', () => {
    expect(formatDatePill('2026-12-05', 'en-US')).toBe('Dec 5, 2026')
    expect(formatTimePill('14:30', 'en-US')).toMatch(/^2:30\sPM$/)
    expect(formatTimePill('14:30', 'zh-CN')).toBe('14:30')
  })
})

describe('TMobileDateTimeRow', () => {
  const stubs = { 'f7-list-item': engine('f7-list-item', 'li') }

  it('a datetime row has two pills; picking a date first fills the default time', async () => {
    const w = mount(TMobileDateTimeRow, { props: { title: 'Starts', type: 'datetime', modelValue: null, defaultTime: '08:15' }, global: { stubs } })
    const inputs = w.findAll('input')
    expect(inputs.map(i => i.attributes('type'))).toEqual(['date', 'time'])
    expect(w.findAll('.tnzi-mobile-datetime-row__pill--empty')).toHaveLength(2)
    await inputs[0]!.setValue('2026-12-24')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual(['2026-12-24T08:15'])
  })

  it('clearable empties the value', async () => {
    const w = mount(TMobileDateTimeRow, { props: { title: 'Due', type: 'date', modelValue: '2026-12-24', clearable: true }, global: { stubs } })
    expect(w.find('.tnzi-mobile-datetime-row__pill--empty').exists()).toBe(false)
    await w.find('.tnzi-mobile-datetime-row__clear').trigger('click')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual([null])
  })
})

describe('TMobileSwipeAction colours', () => {
  const stubs = { 'f7-swipeout-button': engine('f7-swipeout-button', 'a') }

  it('a colour the engine lacks becomes a tint of the package, grey a darker one for white text', () => {
    const gray = mount(TMobileSwipeAction, { props: { text: 'Mute', color: 'gray' }, global: { stubs } }).find('a')
    expect(gray.attributes('data-color')).toBeUndefined()
    expect(gray.classes()).toContain('tnzi-mobile-swipe-action--tinted')
    expect(gray.attributes('style')).toContain('var(--tnzi-mobile-swipe-gray)')
    const mint = mount(TMobileSwipeAction, { props: { text: 'Tag', color: 'mint' }, global: { stubs } }).find('a')
    expect(mint.attributes('style')).toContain('var(--tnzi-mobile-color-mint)')
  })

  it('an engine colour passes through', () => {
    const red = mount(TMobileSwipeAction, { props: { text: 'Delete', color: 'red' }, global: { stubs } }).find('a')
    expect(red.attributes('data-color')).toBe('red')
    expect(red.classes()).not.toContain('tnzi-mobile-swipe-action--tinted')
  })

  it('the swipe grey is declared for light and dark', () => {
    const css = readSrc('engine/design-variables.css')
    const light = css.slice(css.indexOf(':where(:root)'), css.indexOf(':where(.dark)'))
    const dark = css.slice(css.indexOf(':where(.dark)'))
    expect(light).toContain('--tnzi-mobile-swipe-gray:')
    expect(dark).toContain('--tnzi-mobile-swipe-gray:')
  })
})

describe('page query in place', () => {
  it('builds addresses and patches queries without touching the original', () => {
    expect(urlWithQuery('/orders?status=open#top', { status: 'done', page: '2' })).toBe('/orders?status=done&page=2#top')
    expect(urlWithQuery('/orders?status=open', {})).toBe('/orders')
    const before = { status: 'open', q: 'x' }
    expect(patchQuery(before, { status: 'done', q: null, page: 2 })).toEqual({ status: 'done', page: '2' })
    expect(before).toEqual({ status: 'open', q: 'x' })
  })

  function host(replaceUrl: MobileViewContext['replaceUrl']) {
    const info = shallowReactive<MobileRouteInfo>({ url: '/orders?status=open', path: '/orders', params: {}, query: { status: 'open' } })
    let api!: ReturnType<typeof useMobilePageQuery>
    const Page = defineComponent({ setup: () => { api = useMobilePageQuery(); return () => h('p', api.query.value.status) } })
    const Host = defineComponent({
      setup: () => {
        provide(MOBILE_VIEW_KEY, { isRoot: () => true, replaceUrl })
        provideMobileRoute(info)
        return () => h(Page)
      },
    })
    const w = mount(Host)
    return { w, info, api: () => api }
  }

  it('asks the view to swap the address, then the page reads the new query', async () => {
    const replaceUrl = vi.fn(() => true)
    const { w, info, api } = host(replaceUrl)
    expect(api().setQuery({ status: 'done' })).toBe(true)
    expect(replaceUrl).toHaveBeenCalledWith('/orders?status=open', '/orders?status=done')
    expect(info.url).toBe('/orders?status=done')
    await nextTick()
    expect(w.text()).toBe('done')
    expect(api().setQuery({ status: 'done' })).toBe(false)
    expect(replaceUrl).toHaveBeenCalledTimes(1)
  })

  it('changes nothing when the page is not on top', () => {
    const { info, api } = host(() => false)
    expect(api().setQuery({ status: 'done' })).toBe(false)
    expect(info.url).toBe('/orders?status=open')
  })

  it('the stacks swap the address of the page on top only, and announce it', () => {
    const h_ = ['/', '/orders?status=open']
    const updates: string[] = []
    const main: MobileStack = {
      currentUrl: () => h_[h_.length - 1],
      history: () => [...h_],
      navigate: () => {},
      back: () => {},
      updateUrl: (url) => { h_[h_.length - 1] = url; updates.push(url) },
    }
    const stacks = createMobileStacks({ routes: [{ path: '/', component: { render: () => null }, root: true }], main, presenter: { open: () => {}, close: () => {} } })
    const heard: string[] = []
    stacks.subscribe(url => heard.push(url))
    expect(stacks.updateCurrentUrl('/', '/?x=1')).toBe(false)
    expect(stacks.updateCurrentUrl('/orders?status=open', '/orders?status=done')).toBe(true)
    expect(updates).toEqual(['/orders?status=done'])
    expect(heard.at(-1)).toBe('/orders?status=done')
  })

  it('a title known for the old address carries over to the new one', () => {
    const titles = createViewTitles()
    titles.set('/orders?status=open', 'Orders')
    titles.set('/orders/7', 'Order 7')
    titles.rename('/orders?status=open', '/orders?status=done')
    titles.setHistory(['/orders?status=done', '/orders/7'])
    expect(titles.backTitleFor('/orders/7')).toBe('Orders')
  })
})

describe('lazy first page', () => {
  it('renders nothing when called as a component, loads when the router calls it', async () => {
    const page = { render: () => null }
    const load = vi.fn(() => Promise.resolve(page))
    const lazy = asyncPage(load)
    expect(lazy({}, {})).toBeNull()
    expect(load).not.toHaveBeenCalled()
    await expect(lazy()).resolves.toBe(page)
    const w = mount(defineComponent({ setup: () => () => h('div', [h(lazy as never)]) }))
    expect(w.text()).not.toContain('[object Promise]')
  })
})

describe('sortable list in a sheet', () => {
  it('the sheet body is a page while a drag handle is held, and not after', async () => {
    vi.useFakeTimers()
    const body = document.createElement('div')
    body.innerHTML = '<ul><li><div class="sortable-handler"></div><span class="text">x</span></li></ul>'
    document.body.appendChild(body)
    const dispose = lendPageFrameToSorting(body)
    body.querySelector('.text')!.dispatchEvent(new Event('mousedown', { bubbles: true }))
    expect(body.classList.contains('page')).toBe(false)
    body.querySelector('.sortable-handler')!.dispatchEvent(new Event('mousedown', { bubbles: true }))
    expect([...body.classList]).toEqual(['page', 'page-content'])
    document.dispatchEvent(new Event('mouseup'))
    expect(body.classList.contains('page')).toBe(true)
    vi.runAllTimers()
    expect(body.classList.length).toBe(0)
    dispose()
    body.remove()
    vi.useRealTimers()
  })

  it('the borrowed page class does not change the body, and the handle steps aside for open swipe actions', () => {
    const css = readSrc('engine/components.css')
    expect(css).toContain('.tnzi-mobile-sheet .tnzi-mobile-sheet__body.page')
    expect(css).toMatch(/:is\(\.swipeout-active, \.swipeout-opened\) > \.sortable-handler/)
  })
})

describe('shadows, scrim, toggle and composer tokens', () => {
  it('declares every shadow and the scrim in light and dark, and modals dim with the scrim', () => {
    const css = readSrc('engine/design-variables.css')
    const light = css.slice(css.indexOf(':where(:root)'), css.indexOf(':where(.dark)'))
    const dark = css.slice(css.indexOf(':where(.dark)'))
    for (const name of MOBILE_SHADOWS) {
      expect(light).toContain(`--tnzi-mobile-shadow-${name}:`)
      expect(dark).toContain(`--tnzi-mobile-shadow-${name}:`)
    }
    expect(light).toContain('--tnzi-mobile-scrim:')
    expect(mobileShadow('floating')).toBe('var(--tnzi-mobile-shadow-floating)')
    expect(MOBILE_SCRIM).toBe('var(--tnzi-mobile-scrim)')
    expect(readSrc('engine/components.css')).toMatch(/\.sheet-backdrop\) \{\n {2}background: var\(--tnzi-mobile-scrim/)
  })

  it('has theme tokens for the switch, the composer and the drawer scrim', () => {
    const names = MOBILE_THEME_TOKENS.map(t => t.name)
    for (const name of ['toggle-on-bg', 'toggle-off-bg', 'toggle-on-knob', 'toggle-off-knob', 'messagebar-input-bg', 'messagebar-input-text', 'messagebar-link', 'panel-scrim']) {
      expect(names).toContain(name)
    }
  })
})

describe('registration', () => {
  it('registers the new components', () => {
    expect(Object.keys(MOBILE_COMPONENTS)).toEqual(expect.arrayContaining(['TMobileSwatchPicker', 'TMobileDateTimeRow']))
  })
})

describe('a sheet held open while its cancel is disabled', () => {
  it('turns the swipe, backdrop, outside tap and Escape off, and gives back what they were', () => {
    const params: Record<string, unknown> = { swipeToClose: true, closeByBackdropClick: true, closeByOutsideClick: false, closeOnEscape: true }
    const el = Object.assign(document.createElement('div'), { f7Modal: { params } })
    holdSheetOpen(el, true)
    expect(params).toEqual({ swipeToClose: false, closeByBackdropClick: false, closeByOutsideClick: false, closeOnEscape: false })
    holdSheetOpen(el, true)
    holdSheetOpen(el, false)
    expect(params).toEqual({ swipeToClose: true, closeByBackdropClick: true, closeByOutsideClick: false, closeOnEscape: true })
    // A sheet the engine has not created yet is left alone.
    expect(() => holdSheetOpen(document.createElement('div'), true)).not.toThrow()
  })

  it('TMobileSheet greys its cancel out and holds the engine sheet while cancelDisabled', async () => {
    const SheetStub = defineComponent({ name: 'f7-sheet', setup: (_, { slots }) => () => h('div', { class: 'sheet-modal' }, slots.default?.()) })
    const LinkStub = defineComponent({
      name: 'f7-link',
      props: { disabled: Boolean },
      setup: (props, { slots }) => () => h('a', { 'data-disabled': props.disabled ? 'true' : undefined }, slots.default?.()),
    })
    const w = mount(TMobileSheet, { props: { cancelText: true, confirmText: 'Save' }, global: { stubs: { 'f7-sheet': SheetStub, 'f7-link': LinkStub } } })
    const params: Record<string, unknown> = { swipeToClose: true, closeByBackdropClick: true }
    ;(w.find('.sheet-modal').element as unknown as { f7Modal: unknown }).f7Modal = { params }
    await w.setProps({ cancelDisabled: true })
    expect(w.find('.tnzi-mobile-sheet-bar__cancel').attributes('data-disabled')).toBe('true')
    expect(params).toMatchObject({ swipeToClose: false, closeByBackdropClick: false })
    await w.setProps({ cancelDisabled: false })
    expect(params).toMatchObject({ swipeToClose: true, closeByBackdropClick: true })
  })
})

describe('colours on a coloured fill', () => {
  const css = readSrc('engine/design-variables.css')
  const light = css.slice(css.indexOf(':where(:root)'), css.indexOf(':where(.dark)'))
  const dark = css.slice(css.indexOf(':where(.dark)'))

  it('declares the generic one and one per category colour, in light and dark', () => {
    for (const part of [light, dark]) {
      expect(part).toContain('--tnzi-mobile-on-color: #fff;')
      for (const name of MOBILE_CATEGORY_COLORS) expect(part).toContain(`--tnzi-mobile-on-color-${name}:`)
    }
    expect(light).toContain('--tnzi-mobile-on-color-yellow: var(--tnzi-mobile-on-color-ink);')
    expect(light).toContain('--tnzi-mobile-on-color-blue: var(--tnzi-mobile-on-color);')
    expect(mobileOnCategoryColor('yellow')).toBe('var(--tnzi-mobile-on-color-yellow)')
    expect(mobileOnCategoryColor(0)).toBe('var(--tnzi-mobile-on-color-blue)')
    expect(MOBILE_ON_COLOR).toBe('var(--tnzi-mobile-on-color)')
  })

  it('the white or the ink chosen for each colour reads on it (3:1 or better)', () => {
    const luminance = (hex: string) => {
      const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255).map(c => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
      return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!
    }
    for (const part of [light, dark]) {
      for (const name of MOBILE_CATEGORY_COLORS) {
        const fill = new RegExp(`--tnzi-mobile-color-${name}: (#[0-9a-f]{6});`).exec(part)![1]!
        const ink = part.includes(`--tnzi-mobile-on-color-${name}: var(--tnzi-mobile-on-color-ink);`)
        const l = luminance(fill)
        // The ink is near-black (0.8 alpha); measured as black it errs on the safe side only slightly.
        const ratio = ink ? (l + 0.05) / 0.05 : 1.05 / (l + 0.05)
        expect(ratio, `${name} with ${ink ? 'ink' : 'white'}`).toBeGreaterThanOrEqual(3)
      }
    }
  })

  it('swatch checks and tinted swipe actions use them', () => {
    const swatches = mount(TMobileSwatchPicker, { props: { modelValue: 'yellow', label: 'Colour' } })
    expect(swatches.find('[aria-checked="true"] path').attributes('stroke')).toBe('var(--tnzi-mobile-on-color-yellow)')
    const stubs = { 'f7-swipeout-button': engine('f7-swipeout-button', 'a') }
    const mint = mount(TMobileSwipeAction, { props: { text: 'Tag', color: 'mint' }, global: { stubs } }).find('a')
    expect(mint.attributes('style')).toContain('var(--tnzi-mobile-on-color-mint)')
  })
})
