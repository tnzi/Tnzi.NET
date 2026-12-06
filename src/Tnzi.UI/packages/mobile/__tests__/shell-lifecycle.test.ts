/**
 * The shell root's engine parameters and what the shell leaves behind:
 * required parameters survive the consumer's `engineOptions`, the dark-class
 * observer stops with the shell, and a deep link's landing hook does not
 * outlive a navigation that superseded it.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import TMobileApp from '../src/components/shell/TMobileApp.vue'
import { EXTERNAL_LINKS_SELECTOR, withBaseAppParams } from '../src/engine/framework7'
import { whenViewLands } from '../src/engine/navigation'

afterEach(() => vi.restoreAllMocks())

/** The engine's app component, as a stub that records what it was given. */
function engineAppStub(seen: Array<Record<string, unknown>>) {
  return defineComponent({
    name: 'f7-app',
    inheritAttrs: false,
    setup: (_, { slots, attrs }) => () => {
      seen.push({ ...attrs })
      return h('div', slots.default?.())
    },
  })
}

describe('engine parameters', () => {
  it('keep the external-links rule when the consumer passes its own click options', () => {
    const params = withBaseAppParams({ clicks: { externalLinks: '.mine' }, theme: 'ios' })
    const selector = (params.clicks as { externalLinks: string }).externalLinks
    expect(selector).toContain(EXTERNAL_LINKS_SELECTOR)
    expect(selector).toContain('.mine')
    expect(params.theme).toBe('ios')
  })

  it('keep the consumer\'s other click options', () => {
    const params = withBaseAppParams({ clicks: { someOption: true } })
    expect(params.clicks).toEqual({ someOption: true, externalLinks: EXTERNAL_LINKS_SELECTOR })
  })

  it('reach the engine from TMobileApp with engineOptions.clicks given', () => {
    const seen: Array<Record<string, unknown>> = []
    mount(TMobileApp, {
      props: { engineOptions: { clicks: { externalLinks: '.mine' } } },
      global: { stubs: { 'f7-app': engineAppStub(seen) } },
    })
    const clicks = seen[seen.length - 1]!.clicks as { externalLinks: string }
    expect(clicks.externalLinks).toContain(EXTERNAL_LINKS_SELECTOR)
    expect(clicks.externalLinks).toContain('.mine')
  })
})

describe('TMobileApp unmount', () => {
  it('stops watching the document dark class', () => {
    const disconnect = vi.spyOn(MutationObserver.prototype, 'disconnect')
    const seen: Array<Record<string, unknown>> = []
    const wrapper = mount(TMobileApp, { global: { stubs: { 'f7-app': engineAppStub(seen) } } })
    expect(disconnect).not.toHaveBeenCalled()
    wrapper.unmount()
    expect(disconnect).toHaveBeenCalledTimes(1)
  })
})

/** An engine view whose router only emits what the test says. */
function fakeView() {
  const handlers = new Map<string, Set<(arg: unknown) => void>>()
  return {
    router: {
      on: (e: string, fn: (arg: unknown) => void) => { if (!handlers.has(e)) handlers.set(e, new Set()); handlers.get(e)!.add(fn) },
      off: (e: string, fn: (arg: unknown) => void) => handlers.get(e)?.delete(fn),
    },
    emit: (e: string, arg: unknown) => [...(handlers.get(e) ?? [])].forEach(fn => fn(arg)),
    listeners: () => [...handlers.values()].reduce((n, s) => n + s.size, 0),
  }
}

describe('whenViewLands', () => {
  const page = (url: string) => ({ route: { url } })

  it('runs once the address is on screen, after a transition already running ends', () => {
    const view = fakeView()
    const landed = vi.fn()
    whenViewLands(view, '/books/1', landed)
    view.emit('pageAfterIn', page('/chats')) // the transition that was running
    expect(landed).not.toHaveBeenCalled()
    view.emit('routeChange', { url: '/books/1' })
    view.emit('pageAfterIn', page('/books/1'))
    expect(landed).toHaveBeenCalledTimes(1)
    expect(view.listeners()).toBe(0)
  })

  it('is dropped when the view goes somewhere else first, so a later visit does not run it', () => {
    const view = fakeView()
    const landed = vi.fn()
    whenViewLands(view, '/books/1', landed)
    view.emit('routeChange', { url: '/settings' })
    expect(view.listeners()).toBe(0)
    view.emit('routeChange', { url: '/books/1' })
    view.emit('pageAfterIn', page('/books/1'))
    expect(landed).not.toHaveBeenCalled()
  })

  it('returns the function that drops it', () => {
    const view = fakeView()
    const landed = vi.fn()
    whenViewLands(view, '/books/1', landed)()
    view.emit('pageAfterIn', page('/books/1'))
    expect(landed).not.toHaveBeenCalled()
    expect(view.listeners()).toBe(0)
  })
})
