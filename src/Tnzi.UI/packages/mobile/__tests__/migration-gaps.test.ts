/**
 * Gaps found while moving a full app onto the shell: drawer surface, fixed
 * route props, sheet height with stops, sheet push, the page's scrolling
 * area, and a locale that can change after install.
 */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref } from 'vue'
import { mount } from '@vue/test-utils'
import TMobilePanel from '../src/components/shell/TMobilePanel.vue'
import TMobileSheet from '../src/components/overlay/TMobileSheet.vue'
import TMobileNavbar from '../src/components/shell/TMobileNavbar.vue'
import TMobilePage from '../src/components/shell/TMobilePage.vue'
import { wrapPageComponent, toEngineRoutes } from '../src/engine/routes'
import { resolveRouteProps, type MobileRouteInfo } from '../src/headless/mobile-routes'
import { createPageScroll, MOBILE_PAGE_SCROLL_KEY, scrollEdges, usePageScroll, type UsePageScrollReturn } from '../src/headless/page-scroll'
import { createTnziMobile } from '../src/plugin'
import { mobileLocale, setMobileLocale } from '../src/i18n'

const passthrough = (name: string, slotNames = ['default']) => defineComponent({
  name,
  inheritAttrs: true,
  setup: (_, { slots, attrs }) => () => h('div', { 'data-engine': name, 'data-attrs': JSON.stringify(Object.keys(attrs)) }, slotNames.flatMap(n => (slots[n] ? [h('div', { 'data-slot': n }, slots[n]!())] : []))),
})

afterEach(() => setMobileLocale('en-US'))

describe('drawer surface', () => {
  it('is glass by default and solid on request, with stable modifier classes', () => {
    const glass = mount(TMobilePanel, { global: { stubs: { 'f7-panel': passthrough('f7-panel') } } })
    expect(glass.classes()).toEqual(expect.arrayContaining(['tnzi-mobile-panel', 'tnzi-mobile-panel--glass']))
    const solid = mount(TMobilePanel, { props: { surface: 'solid' }, global: { stubs: { 'f7-panel': passthrough('f7-panel') } } })
    expect(solid.classes()).toContain('tnzi-mobile-panel--solid')
  })
})

describe('route props', () => {
  const route: MobileRouteInfo = { url: '/overview?x=1', path: '/overview', name: undefined, params: { id: '3' }, query: { x: '1' } }

  it('resolves true, an object and a function the way vue-router does', () => {
    expect(resolveRouteProps(true, route)).toEqual({ id: '3' })
    expect(resolveRouteProps({ section: 'overview' }, route)).toEqual({ section: 'overview' })
    expect(resolveRouteProps(r => ({ section: r.path.slice(1), q: r.query.x }), route)).toEqual({ section: 'overview', q: '1' })
    expect(resolveRouteProps(undefined, route)).toEqual({})
    expect(resolveRouteProps(false, route)).toEqual({})
  })

  it('one page component serves several root addresses through fixed props', async () => {
    const SectionPage = defineComponent({ props: { section: String }, setup: p => () => h('div', { class: 'page' }, p.section) })
    const [overview, automations] = toEngineRoutes([
      { path: '/overview', component: SectionPage, root: true, props: { section: 'overview' } },
      { path: '/automations', load: () => Promise.resolve({ default: SectionPage }), root: true, props: r => ({ section: r.path.slice(1) }) },
    ])
    const f7route = (path: string) => ({ url: path, path, params: {}, query: {} })
    expect(mount(overview.component, { props: { f7route: f7route('/overview') } as never }).text()).toBe('overview')
    const lazy = await automations.asyncComponent()
    expect(mount(lazy, { props: { f7route: f7route('/automations') } as never }).text()).toBe('automations')
    expect(mount(wrapPageComponent(SectionPage, undefined), { props: { f7route: f7route('/x') } as never }).text()).toBe('')
  })
})

describe('sheet height and push', () => {
  const stubs = { 'f7-sheet': passthrough('f7-sheet', ['fixed', 'default']) }

  it('with stops and no height, is as tall as the screen so the stops are fractions of it', () => {
    const w = mount(TMobileSheet, { props: { breakpoints: [0.92] }, global: { stubs } })
    expect((w.element as HTMLElement).style.height).toContain('100%')
  })

  it('an explicit height wins, and without stops nothing is forced', () => {
    expect((mount(TMobileSheet, { props: { height: '92%', breakpoints: [0.5] }, global: { stubs } }).element as HTMLElement).style.height).toBe('92%')
    expect((mount(TMobileSheet, { global: { stubs } }).element as HTMLElement).style.height).toBe('')
  })

  it('with push and stops, the page shrinks from the highest stop unless told otherwise', () => {
    const seen: unknown[] = []
    const SheetProbe = defineComponent({ name: 'f7-sheet', props: { pushBreakpoint: Number }, setup: p => () => { seen.push(p.pushBreakpoint); return h('div') } })
    mount(TMobileSheet, { props: { push: true, breakpoints: [0.5, 0.92] }, global: { stubs: { 'f7-sheet': SheetProbe } } })
    mount(TMobileSheet, { props: { push: true, breakpoints: [0.5, 0.92], pushBreakpoint: 0.5 }, global: { stubs: { 'f7-sheet': SheetProbe } } })
    mount(TMobileSheet, { props: { breakpoints: [0.5] }, global: { stubs: { 'f7-sheet': SheetProbe } } })
    expect(seen).toEqual([0.92, 0.5, undefined])
  })

  it('passes push through (off by default)', () => {
    const seen: unknown[] = []
    const SheetProbe = defineComponent({ name: 'f7-sheet', props: { push: Boolean }, setup: p => () => { seen.push(p.push); return h('div') } })
    mount(TMobileSheet, { global: { stubs: { 'f7-sheet': SheetProbe } } })
    mount(TMobileSheet, { props: { push: true }, global: { stubs: { 'f7-sheet': SheetProbe } } })
    expect(seen).toEqual([false, true])
  })
})

describe('page scrolling area', () => {
  function fakeScroller(scrollHeight: number, clientHeight: number) {
    const el = document.createElement('div')
    let top = 0
    Object.defineProperty(el, 'scrollHeight', { get: () => scrollHeight, configurable: true })
    Object.defineProperty(el, 'clientHeight', { get: () => clientHeight })
    Object.defineProperty(el, 'scrollTop', { get: () => top, set: (v: number) => { top = v } })
    el.scrollTo = ((opts: ScrollToOptions) => { top = opts.top ?? top }) as typeof el.scrollTo
    return { el, setHeight: (hgt: number) => { scrollHeight = hgt }, scroll: (v: number) => { top = v; el.dispatchEvent(new Event('scroll')) } }
  }

  it('scrollEdges says which edge is near', () => {
    expect(scrollEdges({ scrollTop: 0, scrollHeight: 1000, clientHeight: 500 })).toEqual({ top: true, bottom: false })
    expect(scrollEdges({ scrollTop: 480, scrollHeight: 1000, clientHeight: 500 })).toEqual({ top: false, bottom: true })
  })

  it('reaches the top once per arrival, scrolls to the end, keeps position while earlier content is added', async () => {
    const scroller = fakeScroller(2000, 600)
    const holder = createPageScroll()
    let api!: UsePageScrollReturn
    let reachedTop = 0
    mount(defineComponent({
      setup() {
        api = usePageScroll()
        api.onReachTop(() => { reachedTop += 1 })
        return () => null
      },
    }), { global: { provide: { [MOBILE_PAGE_SCROLL_KEY as symbol]: holder } } })

    holder.element.value = scroller.el
    await nextTick()
    api.scrollToBottom()
    expect(scroller.el.scrollTop).toBe(2000)

    scroller.scroll(500)
    scroller.scroll(30)
    scroller.scroll(10)
    expect(reachedTop).toBe(1)
    scroller.scroll(400)
    scroller.scroll(0)
    expect(reachedTop).toBe(2)

    // Earlier messages add 800px above: what was on screen stays put.
    scroller.scroll(100)
    await api.keepPosition(() => scroller.setHeight(2800))
    expect(scroller.el.scrollTop).toBe(900)
  })

  it('TMobilePage fills the holder with its scrolling element and exposes it', async () => {
    const PageStub = defineComponent({
      name: 'f7-page',
      setup: (_, { slots }) => () => h('div', { class: 'page' }, [h('div', { class: 'page-content' }, slots.default?.())]),
    })
    const holder = createPageScroll()
    const w = mount(TMobilePage, { global: { stubs: { 'f7-page': PageStub }, provide: { [MOBILE_PAGE_SCROLL_KEY as symbol]: holder } } })
    await nextTick()
    expect(holder.element.value?.classList.contains('page-content')).toBe(true)
    expect((w.vm as unknown as { scrollElement(): HTMLElement | null }).scrollElement()).toBe(holder.element.value)
  })
})

describe('locale after install', () => {
  it('a ref locale relabels the built-in components when it changes', async () => {
    const locale = ref<'en-US' | 'zh-CN'>('en-US')
    let backLabel = ''
    const NavbarStub = defineComponent({ name: 'f7-navbar', props: { backLink: [Boolean, String] }, setup: p => () => { backLabel = String(p.backLink); return h('div') } })
    // The plugin owns the locale; the navbar is mounted the usual test way.
    const app = createApp({ render: () => null })
    app.use(createTnziMobile({ locale, registerComponents: false, registerAdapters: false, appUpdate: false }))
    const wrapper = mount(TMobileNavbar, { props: { backLink: true }, global: { stubs: { 'f7-navbar': NavbarStub } } })
    expect(backLabel).toBe('Back')
    locale.value = 'zh-CN'
    await nextTick()
    await nextTick()
    expect(mobileLocale.value).toBe('zh-CN')
    expect(backLabel).toBe('返回')
    wrapper.unmount()
  })

  it('a plain value still works and the getter form is followed', async () => {
    const which = ref<'en-US' | 'zh-CN'>('zh-CN')
    createApp({ render: () => null }).use(createTnziMobile({ locale: () => which.value, registerComponents: false, registerAdapters: false, appUpdate: false }))
    expect(mobileLocale.value).toBe('zh-CN')
    which.value = 'en-US'
    await nextTick()
    expect(mobileLocale.value).toBe('en-US')
    createApp({ render: () => null }).use(createTnziMobile({ locale: 'zh-CN', registerComponents: false, registerAdapters: false, appUpdate: false }))
    expect(mobileLocale.value).toBe('zh-CN')
  })
})
