/**
 * The form controls and the pieces around a list, mounted for real:
 *
 * - `TInput`: v-model, a `TField`'s id, described-by and error reach the input
 *   by themselves, `invalid` outside one, the boxed form with an icon and a
 *   clear button, `class` on the box and other attributes on the input;
 * - `TTextarea`: v-model, the field's state, the count under it;
 * - `TCheckbox`: v-model, the description and error lines it is described by,
 *   the indeterminate property;
 * - `TPager`: pages with gaps, the current page, previous and next, the range,
 *   compact, nothing for a single page;
 * - `TResizeHandle`: a separator with its values, arrows and Home move it and
 *   report `resize-end`, a drag changes the size.
 */
import { afterEach, describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue'

const { default: TInput } = await import('../../src/components/controls/TInput.vue')
const { default: TTextarea } = await import('../../src/components/controls/TTextarea.vue')
const { default: TCheckbox } = await import('../../src/components/controls/TCheckbox.vue')
const { default: TField } = await import('../../src/components/controls/TField.vue')
const { default: TPager } = await import('../../src/components/controls/TPager.vue')
const { default: TResizeHandle } = await import('../../src/components/layout/TResizeHandle.vue')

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
  for (let i = 0; i < 3; i += 1) {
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

function type(el: HTMLInputElement | HTMLTextAreaElement, text: string): void {
  el.value = text
  el.dispatchEvent(new Event('input'))
}

describe('TInput', () => {
  it('is a plain input bound to v-model, with attributes on it and class on it', async () => {
    const name = ref('Ann')
    const root = mount(defineComponent(() => () => h(TInput, { modelValue: name.value, 'onUpdate:modelValue': (v: string) => (name.value = v), class: 'x', name: 'who', type: 'email' })))
    const input = root.querySelector('input')!
    expect(input.classList.contains('t-input')).toBe(true)
    expect(input.classList.contains('x')).toBe(true)
    expect(input.getAttribute('name')).toBe('who')
    expect(input.type).toBe('email')
    expect(input.value).toBe('Ann')
    type(input, 'Bo')
    expect(name.value).toBe('Bo')
  })

  it('takes a field’s id, its described-by line and its error state', async () => {
    const error = ref<string | null>('Required')
    const root = mount(defineComponent(() => () => h(TField, { label: 'Name', error: error.value }, () => h(TInput))))
    await settle()
    const input = root.querySelector('input')!
    const label = root.querySelector('label')!
    expect(input.id).toBeTruthy()
    expect(label.getAttribute('for')).toBe(input.id)
    expect(input.getAttribute('aria-invalid')).toBe('true')
    const desc = input.getAttribute('aria-describedby')!
    expect(root.querySelector(`#${CSS.escape(desc)}`)?.textContent).toContain('Required')
    error.value = null
    await settle()
    expect(input.getAttribute('aria-invalid')).toBeNull()
  })

  it('is marked invalid by `invalid` outside a field', () => {
    const root = mount(defineComponent(() => () => h(TInput, { invalid: true })))
    expect(root.querySelector('input')!.getAttribute('aria-invalid')).toBe('true')
  })

  it('boxes an icon and a clear button that empties it', async () => {
    const text = ref('abc')
    let cleared = 0
    const root = mount(defineComponent(() => () => h(TInput, { modelValue: text.value, 'onUpdate:modelValue': (v: string) => (text.value = v), icon: 'lucide:search', clearable: true, class: 'outer', onClear: () => (cleared += 1) })))
    const box = root.querySelector('.t-input-box')!
    expect(box.classList.contains('outer')).toBe(true)
    expect(box.querySelector('input')!.classList.contains('t-input-box__field')).toBe(true)
    root.querySelector<HTMLButtonElement>('[data-input-clear]')!.click()
    await settle()
    expect(text.value).toBe('')
    expect(cleared).toBe(1)
    expect(root.querySelector('[data-input-clear]')).toBeNull()
  })
})

describe('TTextarea', () => {
  it('binds v-model, takes the field’s state and counts against maxlength', async () => {
    const text = ref('hello')
    const root = mount(defineComponent(() => () => h(TField, { label: 'Notes', error: 'Too short' }, () => h(TTextarea, { modelValue: text.value, 'onUpdate:modelValue': (v: string) => (text.value = v), maxlength: 200, showCount: true }))))
    await settle()
    const area = root.querySelector('textarea')!
    expect(area.getAttribute('aria-invalid')).toBe('true')
    expect(area.id).toBe(root.querySelector('label')!.getAttribute('for'))
    expect(root.querySelector('[data-textarea-count]')!.textContent).toBe('5 / 200')
    type(area, 'hello there')
    await settle()
    expect(text.value).toBe('hello there')
    expect(root.querySelector('[data-textarea-count]')!.textContent).toBe('11 / 200')
  })

  it('is one textarea without a count', () => {
    const root = mount(defineComponent(() => () => h(TTextarea, { rows: 5, class: 'y' })))
    const area = root.querySelector('textarea')!
    expect(area.classList.contains('y')).toBe(true)
    expect(area.getAttribute('rows')).toBe('5')
    expect(root.querySelector('.t-textarea-box')).toBeNull()
  })
})

describe('TCheckbox', () => {
  it('ticks through v-model and is described by its description and error', async () => {
    const on = ref(false)
    const root = mount(defineComponent(() => () => h(TCheckbox, { modelValue: on.value, 'onUpdate:modelValue': (v: boolean) => (on.value = v), label: 'Accept', description: 'The terms', error: 'Needed', name: 'terms' })))
    const box = root.querySelector<HTMLInputElement>('input[type=checkbox]')!
    expect(box.getAttribute('name')).toBe('terms')
    expect(box.getAttribute('aria-invalid')).toBe('true')
    const ids = box.getAttribute('aria-describedby')!.split(' ')
    expect(ids.map((id) => root.querySelector(`#${CSS.escape(id)}`)?.textContent?.trim())).toEqual(['The terms', 'Needed'])
    expect(root.querySelector('[role=alert]')!.textContent).toBe('Needed')
    box.click()
    await settle()
    expect(on.value).toBe(true)
  })

  it('sets indeterminate as a property', async () => {
    const root = mount(defineComponent(() => () => h(TCheckbox, { label: 'All', indeterminate: true })))
    await settle()
    expect(root.querySelector<HTMLInputElement>('input')!.indeterminate).toBe(true)
  })
})

describe('TPager', () => {
  function pager(props: Record<string, unknown>, page = ref(1)) {
    return mount(defineComponent(() => () => h(TPager, { modelValue: page.value, 'onUpdate:modelValue': (v: number) => (page.value = v), ...props })))
  }

  it('shows pages with gaps, the current one marked, and moves on a click', async () => {
    const page = ref(10)
    const root = pager({ pageCount: 20 }, page)
    await settle()
    expect(root.querySelector('nav')!.getAttribute('aria-label')).toBeTruthy()
    expect(Array.from(root.querySelectorAll('[data-page]')).map((b) => b.textContent!.trim())).toEqual(['1', '9', '10', '11', '20'])
    expect(root.querySelectorAll('.t-pager__gap')).toHaveLength(2)
    expect(root.querySelector('[aria-current=page]')!.textContent!.trim()).toBe('10')
    root.querySelector<HTMLButtonElement>('[data-pager-next]')!.click()
    await settle()
    expect(page.value).toBe(11)
    root.querySelector<HTMLButtonElement>('[data-page="1"]')!.click()
    await settle()
    expect(page.value).toBe(1)
    expect(root.querySelector<HTMLButtonElement>('[data-pager-prev]')!.disabled).toBe(true)
  })

  it('counts pages from total and pageSize and shows the range', async () => {
    const root = pager({ total: 312, pageSize: 20, showRange: true }, ref(2))
    await settle()
    expect(root.querySelector('[data-pager-range]')!.textContent).toMatch(/21.+40.+312/)
    expect(root.querySelector('[data-page="16"]')).not.toBeNull()
  })

  it('shows "3 / 12" when compact and nothing for a single page', async () => {
    const root = pager({ pageCount: 12, compact: true }, ref(3))
    await settle()
    expect(root.querySelector('.t-pager__compact')!.textContent).toBe('3 / 12')
    expect(root.querySelector('[data-page]')).toBeNull()
    app!.unmount()
    host!.remove()
    const single = pager({ pageCount: 1 })
    await settle()
    expect(single.querySelector('nav')).toBeNull()
  })
})

describe('TResizeHandle', () => {
  function handle(props: Record<string, unknown>, size = ref(300), ends: number[] = []) {
    const root = mount(defineComponent(() => () => h(TResizeHandle, { modelValue: size.value, 'onUpdate:modelValue': (v: number) => (size.value = v), onResizeEnd: (v: number) => ends.push(v), min: 200, max: 600, ...props })))
    return root.querySelector<HTMLElement>('[data-resize-handle]')!
  }

  it('is a focusable separator with its values', () => {
    const el = handle({ label: 'Resize the list' })
    expect(el.getAttribute('role')).toBe('separator')
    expect(el.getAttribute('aria-orientation')).toBe('vertical')
    expect(el.getAttribute('aria-label')).toBe('Resize the list')
    expect(el.getAttribute('aria-valuenow')).toBe('300')
    expect(el.getAttribute('aria-valuemin')).toBe('200')
    expect(el.tabIndex).toBe(0)
  })

  it('moves on the arrows and Home, and reports when done', async () => {
    const size = ref(300)
    const ends: number[] = []
    const el = handle({}, size, ends)
    el.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }))
    await settle()
    expect(size.value).toBe(316)
    el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', bubbles: true }))
    await settle()
    expect(size.value).toBe(200)
    expect(ends).toEqual([316, 200])
  })

  it('follows a drag by its start edge, then reports the size', async () => {
    const size = ref(300)
    const ends: number[] = []
    const el = handle({ edge: 'start' }, size, ends)
    el.dispatchEvent(new PointerEvent('pointerdown', { clientX: 500, button: 0, bubbles: true }))
    window.dispatchEvent(new PointerEvent('pointermove', { clientX: 440 }))
    await settle()
    expect(size.value).toBe(360)
    window.dispatchEvent(new PointerEvent('pointerup', {}))
    await settle()
    expect(ends).toEqual([360])
    expect(document.body.style.cursor).toBe('')
  })

  it('does nothing when disabled', async () => {
    const size = ref(300)
    const el = handle({ disabled: true }, size)
    expect(el.hasAttribute('tabindex')).toBe(false)
    el.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true }))
    await settle()
    expect(size.value).toBe(300)
  })
})

const { default: TAvatar } = await import('../../src/components/controls/TAvatar.vue')
const { avatarColor, avatarInitials, avatarDiameter } = await import('../../src/components/controls/avatar')

describe('TAvatar', () => {
  it('works out initials, a stable colour and a diameter', () => {
    expect(avatarInitials('ann lee')).toBe('A')
    expect(avatarInitials('ann lee', 2)).toBe('AL')
    expect(avatarInitials('陈伟', 2)).toBe('陈伟')
    expect(avatarInitials('  ')).toBe('?')
    expect(avatarColor('u1')).toBe(avatarColor('u1'))
    expect(avatarDiameter('md')).toBe(34)
    expect(avatarDiameter('2xl')).toBe(80)
    expect(avatarDiameter(36)).toBe(36)
  })

  it('shows initials named by the name, at a tier’s diameter, with a presence dot', () => {
    const root = mount(defineComponent(() => () => h(TAvatar, { name: 'Ann Lee', size: 'lg', status: 'Online' })))
    const box = root.querySelector<HTMLElement>('[data-avatar]')!
    expect(box.getAttribute('role')).toBe('img')
    expect(box.getAttribute('aria-label')).toBe('Ann Lee')
    expect(box.style.width).toBe('40px')
    expect(root.querySelector('.t-avatar__initials')!.textContent).toBe('A')
    expect(root.querySelector('[data-status]')!.getAttribute('data-status')).toBe('online')
  })

  it('shows the picture until it fails, then the initials', async () => {
    const root = mount(defineComponent(() => () => h(TAvatar, { name: 'Bo', src: '/bo.png', size: 28 })))
    const img = root.querySelector('img')!
    expect(img.getAttribute('alt')).toBe('Bo')
    img.dispatchEvent(new Event('error'))
    await settle()
    expect(root.querySelector('img')).toBeNull()
    expect(root.querySelector('.t-avatar__initials')!.textContent).toBe('B')
  })

  it('shows the icon without a name, and a badge in place of the dot', () => {
    const root = mount(defineComponent(() => () => h(TAvatar, { status: 'busy' }, { badge: () => h('i', { class: 'mine' }) })))
    expect(root.querySelector('.t-avatar__icon')).not.toBeNull()
    expect(root.querySelector('.mine')).not.toBeNull()
    expect(root.querySelector('[data-status]')).toBeNull()
  })
})
