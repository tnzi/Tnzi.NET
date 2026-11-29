/**
 * `TInfoTip`: supplementary information behind a named button. A mouse
 * pointing at it opens the panel (no label tooltip first), a tap or Enter /
 * Space opens it too, and Escape closes it back to the button.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, h, nextTick, type App } from 'vue'

const { TInfoTip } = await import('../../src/components/controls/index')

let app: App | null = null

function mount(render: () => unknown): HTMLElement {
  const host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp({ render })
  app.mount(host)
  return host
}

afterEach(() => {
  vi.useRealTimers()
  app?.unmount()
  app = null
  document.body.innerHTML = ''
})

const frame = () => new Promise<void>((resolve) => requestAnimationFrame(() => resolve()))
const flush = async () => {
  await nextTick()
  await nextTick()
}

describe('TInfoTip', () => {
  it('a named button that opens the text in a dialog panel, and Escape gives focus back', async () => {
    const root = mount(() => h(TInfoTip, { text: 'Sorting orders only the rows shown on this page.' }))
    const button = root.querySelector<HTMLButtonElement>('[data-info-tip-button]')!
    expect(button.getAttribute('aria-label')).toBe('More information')
    expect(button.getAttribute('aria-haspopup')).toBe('dialog')
    expect(button.getAttribute('aria-expanded')).toBe('false')
    button.focus()
    button.click()
    await flush()
    await frame()
    const panel = document.querySelector<HTMLElement>('[data-info-tip]')!
    expect(panel.getAttribute('role')).toBe('dialog')
    expect(panel.getAttribute('aria-label')).toBe('More information')
    expect(panel.textContent).toContain('Sorting orders only the rows shown on this page.')
    expect(button.getAttribute('aria-expanded')).toBe('true')
    panel.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }))
    await flush()
    expect(document.querySelector('[data-info-tip]')).toBeNull()
    expect(document.activeElement).toBe(button)
  })

  it('takes its own words for the button and the default slot for the text', async () => {
    const root = mount(() => h(TInfoTip, { label: 'About sorting' }, () => h('strong', 'Only this page')))
    root.querySelector<HTMLButtonElement>('[data-info-tip-button]')!.click()
    await flush()
    expect(root.querySelector('[data-info-tip-button]')!.getAttribute('aria-label')).toBe('About sorting')
    expect(document.querySelector('[data-info-tip] strong')!.textContent).toBe('Only this page')
  })

  function mountHover() {
    const root = mount(() => [
      h(TInfoTip, { text: 'Only this page.' }),
      h('button', { type: 'button', class: 'after' }, 'Next'),
    ])
    const wrapper = root.querySelector<HTMLElement>('.t-popover-root')!
    const button = root.querySelector<HTMLButtonElement>('[data-info-tip-button]')!
    const panel = () => document.querySelector<HTMLElement>('[data-info-tip]')
    /* A real pointer entering the button enters the popover's root too: both get pointerenter. */
    const enter = (pointerType = 'mouse') => {
      wrapper.dispatchEvent(new PointerEvent('pointerenter', { pointerType }))
      button.dispatchEvent(new PointerEvent('pointerenter', { pointerType }))
    }
    const leave = () => {
      button.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }))
      wrapper.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }))
    }
    return { root, wrapper, button, panel, enter, leave }
  }

  it('a mouse pointing at the button opens the text, and leaves focus where it was', async () => {
    vi.useFakeTimers()
    const { root, button, panel, enter } = mountHover()
    const after = root.querySelector<HTMLButtonElement>('.after')!
    after.focus()
    enter()
    vi.advanceTimersByTime(200)
    await flush()
    expect(panel()?.textContent).toContain('Only this page.')
    expect(button.getAttribute('aria-expanded')).toBe('true')
    vi.advanceTimersByTime(50)
    expect(document.activeElement).toBe(after)
  })

  it('shows no "More information" tooltip on hover or keyboard focus, and keeps it as the name', async () => {
    vi.useFakeTimers()
    const { button, enter } = mountHover()
    enter()
    vi.advanceTimersByTime(1000)
    await flush()
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Tab' }))
    button.dispatchEvent(new FocusEvent('focus'))
    vi.advanceTimersByTime(1000)
    expect(document.querySelector('.t-tooltip[data-open]')).toBeNull()
    expect(document.body.textContent).not.toContain('More information')
    expect(button.getAttribute('aria-label')).toBe('More information')
  })

  it('stays while the pointer crosses onto the panel, and closes a moment after it left both', async () => {
    vi.useFakeTimers()
    const { wrapper, panel, enter, leave } = mountHover()
    enter()
    vi.advanceTimersByTime(200)
    await flush()
    const opened = panel()
    expect(opened).not.toBeNull()
    // Leaving the button towards the panel: back inside within the grace period.
    leave()
    vi.advanceTimersByTime(150)
    wrapper.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }))
    vi.advanceTimersByTime(1000)
    await flush()
    expect(panel()).toBe(opened)
    // Leaving the panel: closed after the grace period, not before.
    wrapper.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }))
    vi.advanceTimersByTime(100)
    await flush()
    expect(panel()).toBe(opened)
    vi.advanceTimersByTime(300)
    await flush()
    expect(panel()).toBeNull()
  })

  it('a click while hovering pins it open: leaving no longer closes it, a second click does', async () => {
    vi.useFakeTimers()
    const { button, panel, enter, leave } = mountHover()
    enter()
    vi.advanceTimersByTime(200)
    await flush()
    button.click()
    leave()
    vi.advanceTimersByTime(1000)
    await flush()
    expect(panel()).not.toBeNull()
    button.click()
    await flush()
    expect(panel()).toBeNull()
  })

  it('on a touch screen a tap opens it and a tap outside closes it', async () => {
    vi.useFakeTimers()
    const { root, button, panel, enter } = mountHover()
    // A touch's pointerenter is no hover.
    enter('touch')
    vi.advanceTimersByTime(1000)
    await flush()
    expect(panel()).toBeNull()
    button.dispatchEvent(new PointerEvent('pointerdown', { pointerType: 'touch', bubbles: true }))
    button.dispatchEvent(new PointerEvent('pointerup', { pointerType: 'touch', bubbles: true }))
    button.click()
    await flush()
    expect(panel()?.textContent).toContain('Only this page.')
    expect(document.querySelector('.t-tooltip[data-open]')).toBeNull()
    root.querySelector('.after')!.dispatchEvent(new PointerEvent('pointerdown', { pointerType: 'touch', bubbles: true }))
    await flush()
    expect(panel()).toBeNull()
  })

  it('a touch held on the button shows no label tooltip either', async () => {
    vi.useFakeTimers()
    const { button } = mountHover()
    button.dispatchEvent(new PointerEvent('pointerdown', { pointerType: 'touch', bubbles: true }))
    vi.advanceTimersByTime(800)
    expect(document.querySelector('.t-tooltip[data-open]')).toBeNull()
  })

  it('Enter on the focused button opens it with focus inside; Escape closes it back to the button', async () => {
    const { button, panel } = mountHover()
    button.focus()
    /* A native button turns Enter / Space into a click. */
    button.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))
    button.click()
    await flush()
    await frame()
    await frame()
    expect(panel()).not.toBeNull()
    expect(document.activeElement).toBe(panel())
    panel()!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }))
    await flush()
    expect(panel()).toBeNull()
    expect(document.activeElement).toBe(button)
  })
})
