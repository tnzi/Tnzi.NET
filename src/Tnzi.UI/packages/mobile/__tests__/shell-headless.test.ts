import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineAsyncComponent, defineComponent, h, nextTick, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { createFullHeightTracker, isKeyboardOpen, usePinnedViewport, MOBILE_VIEWPORT_HEIGHT_VAR, MOBILE_VIEWPORT_TOP_VAR } from '../src/headless/usePinnedViewport'
import { panelSwipeEnabled } from '../src/headless/mobile-shell'
import { rootMatcherFromRoutes, routeLoader, useMobileRoute, type MobileRouteInfo } from '../src/headless/mobile-routes'
import { toEngineRoutes, wrapPageComponent } from '../src/engine/routes'
import { usePageLifecycle } from '../src/headless/page-lifecycle'

describe('keyboard and pinned viewport', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    document.documentElement.style.removeProperty('overscroll-behavior')
  })

  it('counts the keyboard open only beyond the threshold (a collapsing toolbar is not a keyboard)', () => {
    expect(isKeyboardOpen(844, 800)).toBe(false)
    expect(isKeyboardOpen(844, 694)).toBe(false)
    expect(isKeyboardOpen(844, 500)).toBe(true)
    expect(isKeyboardOpen(844, 800, 20)).toBe(true)
  })

  it('writes the visual viewport to the element, follows it, and cleans up', async () => {
    const listeners: Record<string, () => void> = {}
    const vv = {
      height: 844,
      offsetTop: 0,
      addEventListener: (type: string, fn: () => void) => { listeners[type] = fn },
      removeEventListener: (type: string) => { delete listeners[type] },
    }
    vi.stubGlobal('visualViewport', vv)
    vi.stubGlobal('innerHeight', 844)
    const el = document.createElement('div')
    const target = ref<HTMLElement | null>(el)
    let keyboard!: { value: boolean }
    const wrapper = mount(defineComponent({ setup() { keyboard = usePinnedViewport(target).keyboardOpen; return () => null } }))
    await nextTick()
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('844px')
    expect(document.documentElement.style.getPropertyValue('overscroll-behavior')).toBe('none')
    expect(keyboard.value).toBe(false)

    // The keyboard opens for a field being typed in.
    const field = document.createElement('input')
    document.body.appendChild(field)
    field.focus()
    vv.height = 480
    vv.offsetTop = 120
    listeners.resize!()
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('480px')
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_TOP_VAR)).toBe('120px')
    expect(keyboard.value).toBe(true)

    wrapper.unmount()
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('')
    expect(document.documentElement.style.getPropertyValue('overscroll-behavior')).toBe('')
    expect(listeners.resize).toBeUndefined()
    field.remove()
  })
})

describe('keyboard when the window shrinks with it (a home-screen app)', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.useRealTimers()
    document.documentElement.style.removeProperty('overscroll-behavior')
  })

  /** A window whose innerHeight follows the visual viewport, as in an iOS home-screen app. */
  function standalone(width: number, height: number) {
    const listeners: Record<string, () => void> = {}
    const vv = {
      height,
      offsetTop: 0,
      addEventListener: (type: string, fn: () => void) => { listeners[type] = fn },
      removeEventListener: (type: string) => { delete listeners[type] },
    }
    vi.stubGlobal('visualViewport', vv)
    vi.stubGlobal('innerHeight', height)
    vi.stubGlobal('innerWidth', width)
    const resize = (w: number, h: number) => {
      vv.height = h
      vi.stubGlobal('innerHeight', h)
      vi.stubGlobal('innerWidth', w)
      listeners.resize!()
    }
    return { vv, resize }
  }

  async function mountOn(el: HTMLElement) {
    let keyboard!: { value: boolean }
    const w = mount(defineComponent({ setup() { keyboard = usePinnedViewport(ref(el)).keyboardOpen; return () => null } }))
    await nextTick()
    return { keyboard, w }
  }

  it('remembers the tallest height per width', () => {
    const t = createFullHeightTracker()
    expect(t.observe(390, 844, 844)).toBe(844)
    expect(t.observe(390, 500, 500)).toBe(844)
    expect(t.observe(844, 390, 390)).toBe(390)
    expect(t.observe(390.2, 520)).toBe(844)
    expect(t.observe(390, Number.NaN, 300)).toBe(844)
  })

  it('a focused field and a drop beyond the threshold is open, blurring closes it', async () => {
    vi.useFakeTimers()
    const { resize } = standalone(390, 844)
    const el = document.createElement('div')
    const field = document.createElement('textarea')
    document.body.appendChild(field)
    const { keyboard, w } = await mountOn(el)
    expect(keyboard.value).toBe(false)

    field.focus()
    resize(390, 508)
    expect(keyboard.value).toBe(true)
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('508px')

    field.blur()
    resize(390, 844)
    vi.advanceTimersByTime(800)
    expect(keyboard.value).toBe(false)
    expect(el.style.getPropertyValue(MOBILE_VIEWPORT_HEIGHT_VAR)).toBe('844px')
    w.unmount()
    field.remove()
  })

  it('a focused field without a drop (a hardware keyboard) or with a small one stays closed', async () => {
    const { resize } = standalone(390, 844)
    const el = document.createElement('div')
    const field = document.createElement('input')
    document.body.appendChild(field)
    const { keyboard, w } = await mountOn(el)
    field.focus()
    resize(390, 844)
    expect(keyboard.value).toBe(false)
    // The shortcut bar of a hardware keyboard, or browser chrome coming back.
    resize(390, 790)
    expect(keyboard.value).toBe(false)
    w.unmount()
    field.remove()
  })

  it('a rotation measures against the new orientation, and each orientation keeps its own height', async () => {
    const { resize } = standalone(390, 844)
    const el = document.createElement('div')
    const field = document.createElement('input')
    document.body.appendChild(field)
    const { keyboard, w } = await mountOn(el)

    resize(844, 390)
    field.focus()
    // 390 is far below portrait's 844 but nothing dropped in landscape.
    expect(keyboard.value).toBe(false)
    resize(844, 200)
    expect(keyboard.value).toBe(true)

    field.blur()
    resize(390, 844)
    expect(keyboard.value).toBe(false)
    field.focus()
    resize(390, 508)
    expect(keyboard.value).toBe(true)
    w.unmount()
    field.remove()
  })
})

describe('left edge ownership', () => {
  it('gives the edge to the drawer on root pages and to the swipe back on pushed pages', () => {
    expect(panelSwipeEnabled({ root: true, historyLength: 3 })).toBe(true)
    expect(panelSwipeEnabled({ root: false, historyLength: 1 })).toBe(false)
    // Without root flags, the first page of the stack is the root.
    expect(panelSwipeEnabled({ root: undefined, historyLength: 1 })).toBe(true)
    expect(panelSwipeEnabled({ root: undefined, historyLength: 2 })).toBe(false)
  })
})

describe('routes', () => {
  const Page = defineComponent({ props: { id: String }, setup: p => () => h('div', { class: 'page' }, p.id ?? 'none') })

  it('matches root routes by pattern', () => {
    const isRoot = rootMatcherFromRoutes([
      { path: '/', component: Page, root: true },
      { path: '/tabs/:tab', component: Page, root: true },
      { path: '/chat/:id', component: Page },
    ])
    expect(isRoot('/')).toBe(true)
    expect(isRoot('/tabs/inbox?x=1')).toBe(true)
    expect(isRoot('/chat/1')).toBe(false)
    expect(isRoot('/tabs/a/b')).toBe(false)
  })

  it('unwraps a defineAsyncComponent into a loader (the view needs the page element at once)', async () => {
    const loader = () => Promise.resolve({ default: Page })
    const viaAsync = routeLoader({ path: '/a', component: defineAsyncComponent(loader) })
    expect(viaAsync).toBeTypeOf('function')
    expect(routeLoader({ path: '/b', load: loader })).toBe(loader)
    expect(routeLoader({ path: '/c', component: Page })).toBeUndefined()
  })

  it('turns loaders into async engine routes and rejects a route with no page', async () => {
    const [sync, lazy] = toEngineRoutes([
      { path: '/a', component: Page, name: 'a' },
      { path: '/b', load: () => Promise.resolve({ default: Page }) },
    ])
    expect(sync).toMatchObject({ path: '/a', name: 'a' })
    expect(sync.component).toBeTruthy()
    expect(lazy.component).toBeUndefined()
    const loaded = await lazy.asyncComponent()
    expect(loaded.name).toBe('TMobileRoutePage')
    expect(() => toEngineRoutes([{ path: '/x' }])).toThrow(/neither a component nor a load/)
  })

  it('the page wrapper provides the route and the lifecycle, and keeps engine props off the page', () => {
    let route: MobileRouteInfo | null = null
    let hasLifecycle = false
    const Probe = defineComponent({
      setup() {
        route = useMobileRoute()
        hasLifecycle = usePageLifecycle() !== null
        return () => h('div', { class: 'page' })
      },
    })
    const f7route = { url: '/chat/7?q=1', path: '/chat/7', params: { id: '7' }, query: { q: '1' } }
    const wrapper = mount(wrapPageComponent(Probe, false), { props: { f7route, f7router: {}, id: '7' } as never })
    expect(route).toMatchObject({ url: '/chat/7?q=1', params: { id: '7' }, query: { q: '1' } })
    expect(hasLifecycle).toBe(true)
    expect(wrapper.find('.page').attributes()).toEqual({ class: 'page' })

    const withProps = mount(wrapPageComponent(Page, true), { props: { f7route } as never })
    expect(withProps.text()).toBe('7')
  })
})
