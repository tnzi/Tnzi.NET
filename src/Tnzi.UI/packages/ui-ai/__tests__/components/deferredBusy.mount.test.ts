/**
 * `TButton loading` and `TStateView loading` on `useDeferredBusy`: busy at once,
 * spinner (or placeholder rows) only after 200 ms, held at least 500 ms. Width is
 * checked in a real browser (`__tests__/browser/buttonBusy.browser.test.ts`);
 * here the structure that keeps it: the content stays in the DOM.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import { mount } from '../support/mini-mount'

const { default: TButton } = await import('../../src/components/controls/TButton.vue')
const { default: TStateView } = await import('../../src/components/controls/TStateView.vue')

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
  document.body.innerHTML = ''
})

async function advance(ms: number): Promise<void> {
  vi.advanceTimersByTime(ms)
  await nextTick()
}

const spinner = '[data-button-spinner]'

describe('TButton loading', () => {
  it('a 50 ms save refuses clicks at once and never shows a spinner', async () => {
    const w = mount(TButton, { props: { loading: false }, slots: { default: () => 'Save' } })
    await w.setProps({ loading: true })
    const button = w.element as HTMLButtonElement
    expect(button.disabled).toBe(true)
    expect(button.getAttribute('aria-busy')).toBe('true')
    expect(w.classes()).toContain('is-pending')
    expect(w.classes()).not.toContain('is-loading')
    expect(button.querySelector(spinner)).toBeNull()
    await advance(50)
    await w.setProps({ loading: false })
    await advance(1000)
    expect(button.querySelector(spinner)).toBeNull()
    expect(button.disabled).toBe(false)
    expect(w.classes()).not.toContain('is-pending')
  })

  it('a 2 s save shows the spinner over the label at 200 ms, the label hidden but kept', async () => {
    const w = mount(TButton, { props: { loading: true }, slots: { default: () => 'Save' } })
    await advance(199)
    expect(w.element.querySelector(spinner)).toBeNull()
    await advance(1)
    const shown = w.element.querySelector(spinner)
    expect(shown).not.toBeNull()
    expect(w.classes()).toEqual(expect.arrayContaining(['is-loading', 't-button--spin-over']))
    expect(w.classes()).not.toContain('is-pending')
    expect(w.element.querySelector('.t-button__label')?.textContent).toBe('Save')
    await advance(1800)
    await w.setProps({ loading: false })
    expect(w.element.querySelector(spinner)).toBeNull()
    expect((w.element as HTMLButtonElement).disabled).toBe(false)
  })

  it('puts the spinner in place of the icon, not over the label', async () => {
    const w = mount(TButton, { props: { loading: true, icon: 'lucide:save' }, slots: { default: () => 'Save' } })
    await advance(200)
    expect(w.classes()).not.toContain('t-button--spin-over')
    expect(w.element.querySelectorAll('.t-button__icon')).toHaveLength(1)
    expect(w.element.querySelector(spinner)?.classList.contains('t-button__spin-over')).toBe(false)
  })

  it('keeps a spinner that just appeared, and refuses clicks while it is held', async () => {
    const onClick = vi.fn()
    const w = mount(TButton, { props: { loading: true, onClick }, slots: { default: () => 'Save' } })
    await advance(220)
    await w.setProps({ loading: false })
    expect(w.element.querySelector(spinner)).not.toBeNull()
    ;(w.element as HTMLButtonElement).click()
    expect(onClick).not.toHaveBeenCalled()
    await advance(479)
    expect(w.element.querySelector(spinner)).not.toBeNull()
    await advance(1)
    expect(w.element.querySelector(spinner)).toBeNull()
    ;(w.element as HTMLButtonElement).click()
    expect(onClick).toHaveBeenCalledTimes(1)
  })
})

describe('TStateView loading', () => {
  it('keeps the rows invisible for a quick load and shows the content after it', async () => {
    const w = mount(TStateView, { props: { loading: true, rows: 2 }, slots: { default: () => 'content' } })
    const state = w.element as HTMLElement
    expect(state.getAttribute('aria-busy')).toBe('true')
    expect(state.classList.contains('is-pending')).toBe(true)
    expect(state.querySelectorAll('.t-state__skeleton')).toHaveLength(2)
    await advance(50)
    await w.setProps({ loading: false })
    expect(document.body.textContent).toContain('content')
  })

  it('shows the rows at 200 ms and holds them at least 500 ms', async () => {
    const w = mount(TStateView, { props: { loading: true }, slots: { default: () => 'content' } })
    await advance(200)
    expect(document.body.querySelector('[data-state="loading"]')?.classList.contains('is-pending')).toBe(false)
    await w.setProps({ loading: false })
    expect(document.body.querySelector('[data-state="loading"]')).not.toBeNull()
    expect(document.body.textContent).not.toContain('content')
    await advance(500)
    expect(document.body.querySelector('[data-state="loading"]')).toBeNull()
    expect(document.body.textContent).toContain('content')
  })
})
