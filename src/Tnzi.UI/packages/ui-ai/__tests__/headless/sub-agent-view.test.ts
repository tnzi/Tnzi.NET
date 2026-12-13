/**
 * Stepping out of a task's view: which Escape it takes (`isTaskViewEscape`), where focus goes back to
 * (`findTaskOpener`, the openers the view remembers) and the two together (`leaveTaskView`).
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  createSubAgentView,
  findTaskOpener,
  isTaskViewEscape,
  leaveTaskView,
  TASK_OPENER_ATTRIBUTE,
} from '../../src/components/reasoning/sub-agent-view'

afterEach(() => {
  document.body.innerHTML = ''
})

function element<K extends keyof HTMLElementTagNameMap>(tag: K, attrs: Record<string, string> = {}, parent: Element = document.body): HTMLElementTagNameMap[K] {
  const el = document.createElement(tag)
  for (const [name, value] of Object.entries(attrs)) el.setAttribute(name, value)
  parent.appendChild(el)
  return el
}

/** A keydown dispatched on `target`, read back as the listener saw it. */
function press(target: EventTarget, init: KeyboardEventInit & { keyCode?: number } = {}): KeyboardEvent {
  let seen: KeyboardEvent | null = null
  const listener = (event: Event) => (seen = event as KeyboardEvent)
  document.addEventListener('keydown', listener)
  const event = new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true, ...init })
  if (init.keyCode !== undefined) Object.defineProperty(event, 'keyCode', { value: init.keyCode })
  target.dispatchEvent(event)
  document.removeEventListener('keydown', listener)
  return seen!
}

describe('isTaskViewEscape', () => {
  it('takes a plain Escape on a button or the page', () => {
    expect(isTaskViewEscape(press(element('button')))).toBe(true)
    expect(isTaskViewEscape(press(document.body))).toBe(true)
  })

  it('leaves other keys, modified Escapes and an Escape someone already took', () => {
    const button = element('button')
    expect(isTaskViewEscape(press(button, { key: 'Enter' }))).toBe(false)
    expect(isTaskViewEscape(press(button, { shiftKey: true }))).toBe(false)
    expect(isTaskViewEscape(press(button, { ctrlKey: true }))).toBe(false)
    const taken = (event: Event) => event.preventDefault()
    button.addEventListener('keydown', taken)
    expect(isTaskViewEscape(press(button))).toBe(false)
  })

  it('leaves an Escape that ends an input method composition', () => {
    const button = element('button')
    expect(isTaskViewEscape(press(button, { isComposing: true }))).toBe(false)
    expect(isTaskViewEscape(press(button, { keyCode: 229 }))).toBe(false)
  })

  it('leaves Escape to fields, menus, list boxes and dialogs', () => {
    expect(isTaskViewEscape(press(element('input')))).toBe(false)
    expect(isTaskViewEscape(press(element('textarea')))).toBe(false)
    expect(isTaskViewEscape(press(element('div', { contenteditable: 'true' })))).toBe(false)
    expect(isTaskViewEscape(press(element('button', {}, element('div', { role: 'menu' }))))).toBe(false)
    expect(isTaskViewEscape(press(element('button', {}, element('div', { role: 'listbox' }))))).toBe(false)
    expect(isTaskViewEscape(press(element('button', {}, element('div', { role: 'dialog' }))))).toBe(false)
    expect(isTaskViewEscape(press(element('div', { contenteditable: 'false', tabindex: '0' })))).toBe(true)
  })

  it('leaves Escape to a modal dialog open anywhere on the page', () => {
    const button = element('button')
    element('div', { 'aria-modal': 'true' })
    expect(isTaskViewEscape(press(button))).toBe(false)
  })
})

describe('the openers a view remembers', () => {
  it('keeps the element given, else the one focused, per level, until the level is left', () => {
    const view = createSubAgentView()
    const step = element('button')
    const nestedRow = element('button')
    view.open('a1', { opener: step })
    nestedRow.focus()
    view.open('a2', { from: 'a1' })
    expect(view.opener('a1')).toBe(step)
    expect(view.opener('a2')).toBe(nestedRow)

    view.back()
    expect(view.opener('a2')).toBeNull()
    expect(view.opener('a1')).toBe(step)
    view.close()
    expect(view.opener('a1')).toBeNull()
  })

  it('forgets the previous levels when a task opens from outside the view', () => {
    const view = createSubAgentView()
    view.open('a1', { opener: element('button') })
    view.open('a2', { from: 'a1', opener: element('button') })
    view.open('c1', { opener: null })
    expect(view.trail.value).toEqual([])
    expect(view.opener('a1')).toBeNull()
    expect(view.opener('a2')).toBeNull()
  })

  it('takes a phone’s back only when asked', () => {
    expect(createSubAgentView().backLayer.value).toBe(false)
    expect(createSubAgentView({ backLayer: () => true }).backLayer.value).toBe(true)
  })
})

describe('findTaskOpener', () => {
  it('prefers the remembered element while it is on the page', () => {
    const remembered = element('button')
    element('button', { [TASK_OPENER_ATTRIBUTE]: 'a1' })
    expect(findTaskOpener('a1', remembered)).toBe(remembered)
  })

  it('finds a marked element when the remembered one is gone, nearby first', () => {
    const gone = document.createElement('button')
    const inThread = element('button', { [TASK_OPENER_ATTRIBUTE]: 'a"1' })
    const aside = element('aside')
    const inAside = element('button', { [TASK_OPENER_ATTRIBUTE]: 'a"1' }, aside)
    expect(findTaskOpener('a"1', gone)).toBe(inThread)
    expect(findTaskOpener('a"1', gone, aside)).toBe(inAside)
    aside.remove()
    expect(findTaskOpener('a"1', gone, aside)).toBe(inThread)
    expect(findTaskOpener('other', gone)).toBeNull()
  })
})

describe('leaveTaskView', () => {
  it('steps back to the parent and focuses the nested row, without scrolling', async () => {
    const view = createSubAgentView()
    const step = element('button')
    const row = element('button')
    view.open('a1', { opener: step })
    view.open('a2', { from: 'a1', opener: row })
    const focus = vi.spyOn(row, 'focus')

    await leaveTaskView(view, 'back')
    expect(view.current.value).toBe('a1')
    expect(focus).toHaveBeenCalledWith({ preventScroll: true })
    expect(document.activeElement).toBe(row)
  })

  it('closes from a nested level and focuses what opened the first level', async () => {
    const view = createSubAgentView()
    const step = element('button')
    view.open('a1', { opener: step })
    view.open('a2', { from: 'a1', opener: element('button') })

    await leaveTaskView(view, 'close')
    expect(view.current.value).toBeNull()
    expect(document.activeElement).toBe(step)
  })

  it('falls back while a level is open, and leaves focus alone once the view is closed', async () => {
    const view = createSubAgentView()
    const panel = element('section', { tabindex: '-1' })
    view.open('a1', { opener: element('button') })
    view.open('a2', { from: 'a1', opener: document.createElement('button') })
    await leaveTaskView(view, 'back', { fallback: () => panel })
    expect(document.activeElement).toBe(panel)

    const outside = element('button')
    outside.focus()
    view.open('b1', { opener: document.createElement('button') })
    await leaveTaskView(view, 'back', { fallback: () => panel })
    expect(view.current.value).toBeNull()
    expect(document.activeElement).toBe(outside)
  })

  it('does nothing with no view open', async () => {
    const view = createSubAgentView()
    await leaveTaskView(view, 'back')
    expect(view.current.value).toBeNull()
  })
})
