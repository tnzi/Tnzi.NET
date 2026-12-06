/**
 * A small mount for component tests: the few things those tests need (find,
 * attributes, trigger, setValue, props, setProps, emitted), without pulling a
 * test-utils package into the workspace. The component is mounted on a node in
 * `document.body`; its props are reactive, and its declared events (the SFC's
 * `emits`, which `defineEmits` / `defineModel` compile to) are recorded beside
 * any handler passed in.
 */
import { createApp, h, nextTick, reactive, type App, type Component, type InjectionKey } from 'vue'

export class DomWrapper {
  constructor(readonly element: Element | null) {}

  exists(): boolean {
    return this.element !== null
  }

  private get el(): Element {
    if (!this.element) throw new Error('no element matched')
    return this.element
  }

  text(): string {
    return (this.el.textContent ?? '').trim()
  }

  attributes(): Record<string, string>
  attributes(name: string): string | undefined
  attributes(name?: string): Record<string, string> | string | undefined {
    if (name !== undefined) return this.el.getAttribute(name) ?? undefined
    return Object.fromEntries([...this.el.attributes].map((a) => [a.name, a.value]))
  }

  classes(): string[] {
    return [...this.el.classList]
  }

  find(selector: string): DomWrapper {
    return new DomWrapper(this.el.querySelector(selector))
  }

  findAll(selector: string): DomWrapper[] {
    return [...this.el.querySelectorAll(selector)].map((el) => new DomWrapper(el))
  }

  async trigger(type: string, init: Record<string, unknown> = {}): Promise<Event> {
    const options = { bubbles: true, cancelable: true, ...init }
    const event = type.startsWith('key')
      ? new KeyboardEvent(type, options)
      : type === 'click' || type.startsWith('mouse')
        ? new MouseEvent(type, options)
        : type === 'blur' || type === 'focus'
          ? new FocusEvent(type, options)
          : new Event(type, options)
    this.el.dispatchEvent(event)
    await nextTick()
    return event
  }

  async setValue(value: string): Promise<void> {
    ;(this.el as HTMLInputElement).value = value
    this.el.dispatchEvent(new Event('input', { bubbles: true }))
    await nextTick()
  }
}

export interface MountOptions {
  props?: Record<string, unknown>
  attrs?: Record<string, unknown>
  slots?: Record<string, (...args: never[]) => unknown>
  provide?: Array<[InjectionKey<unknown> | string, unknown]>
}

export class ComponentWrapper extends DomWrapper {
  constructor(
    element: Element | null,
    private readonly state: Record<string, unknown>,
    private readonly events: Map<string, unknown[][]>,
    private readonly app: App,
    private readonly host: HTMLElement,
  ) {
    super(element)
  }

  props(name: string): unknown {
    return this.state[name]
  }

  async setProps(next: Record<string, unknown>): Promise<void> {
    Object.assign(this.state, next)
    await nextTick()
  }

  emitted(name: string): unknown[][] | undefined {
    return this.events.get(name)
  }

  unmount(): void {
    this.app.unmount()
    this.host.remove()
  }
}

const listenerName = (event: string) => `on${event.charAt(0).toUpperCase()}${event.slice(1)}`

export function mount(component: Component, options: MountOptions = {}): ComponentWrapper {
  const state = reactive({ ...(options.props ?? {}) }) as Record<string, unknown>
  const events = new Map<string, unknown[][]>()
  const declared = (component as { emits?: string[] | Record<string, unknown> }).emits
  const names = Array.isArray(declared) ? declared : declared ? Object.keys(declared) : []
  const host = document.createElement('div')
  document.body.appendChild(host)
  const app = createApp({
    render: () => {
      const listeners: Record<string, (...args: unknown[]) => void> = {}
      for (const name of names) {
        const key = listenerName(name)
        const own = state[key] as ((...args: unknown[]) => void) | undefined
        listeners[key] = (...args: unknown[]) => {
          events.set(name, [...(events.get(name) ?? []), args])
          own?.(...args)
        }
      }
      return h(component, { ...state, ...(options.attrs ?? {}), ...listeners }, options.slots ?? {})
    },
  })
  for (const [key, value] of options.provide ?? []) app.provide(key, value)
  app.mount(host)
  return new ComponentWrapper(host.firstElementChild, state, events, app, host)
}
