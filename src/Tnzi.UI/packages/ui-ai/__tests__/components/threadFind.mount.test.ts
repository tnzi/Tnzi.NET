/**
 * Find in the conversation, mounted: `TThreadFindBar`'s keys and wording, and `TChatApp` taking Ctrl+F (⌘F on a
 * Mac) only while the conversation has focus, closing on Esc and giving the focus back.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, nextTick, type App } from 'vue'
import { isMacPlatform } from '../../src/headless/hotkey'

const { default: TThreadFindBar } = await import('../../src/components/chat/TThreadFindBar.vue')
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue')
const { createAiI18n } = await import('../../src/i18n/index')
const { zhCn } = await import('../../src/locales/zh-cn')

let app: App | null = null
let host: HTMLElement | null = null

function mount(render: () => unknown, i18n = false): HTMLElement {
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(defineComponent({
    setup() {
      if (i18n) createAiI18n(zhCn)
      return render
    },
  }))
  app.mount(host)
  return host
}

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0))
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

const key = (target: EventTarget, init: KeyboardEventInit) => {
  const event = new KeyboardEvent('keydown', { bubbles: true, cancelable: true, ...init })
  target.dispatchEvent(event)
  return event
}

describe('TThreadFindBar', () => {
  it('says where the current hit is, and moves on Enter and Shift+Enter', async () => {
    const onNext = vi.fn()
    const onPrevious = vi.fn()
    const onClose = vi.fn()
    const root = mount(() => h(TThreadFindBar, { modelValue: '迁移', position: 2, total: 7, onNext, onPrevious, onClose }), true)
    await settle()

    expect(root.querySelector('[data-find-status]')!.textContent).toBe('第 2 / 共 7 处')
    const input = root.querySelector('input')!
    key(input, { key: 'Enter' })
    key(input, { key: 'Enter', shiftKey: true })
    key(input, { key: 'Enter', isComposing: true })
    key(input, { key: 'Escape' })
    expect(onNext).toHaveBeenCalledTimes(1)
    expect(onPrevious).toHaveBeenCalledTimes(1)
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('says when nothing matched, and when the whole history could not be searched', async () => {
    const root = mount(() => h(TThreadFindBar, { modelValue: 'x', total: 0, incomplete: true }), true)
    await settle()
    expect(root.querySelector('[data-find-status]')!.textContent).toBe('无结果')
    expect(root.querySelector('[data-find-incomplete]')!.textContent!.trim()).toBe('没能搜完整个历史')
  })
})

describe('TChatApp find shortcut', () => {
  const messages = [
    { id: 'u1', role: 'user', content: 'how do I migrate', createdAt: new Date().toISOString() },
    { id: 'a1', role: 'assistant', content: 'run the migration first', createdAt: new Date().toISOString() },
  ]

  function mountChat() {
    const outside = document.createElement('button')
    document.body.appendChild(outside)
    const root = mount(() =>
      h(TChatApp, { sidebarStorageKey: null, autoApplyTheme: false, activeThreadId: 't1', messages, showLanding: false }),
    )
    return { root, outside }
  }

  it('opens find while the conversation has focus, and closes on Esc giving the focus back', async () => {
    const { root } = mountChat()
    await settle()
    const composer = root.querySelector<HTMLTextAreaElement>('.t-chat-app__workspace textarea')!
    composer.focus()

    const opened = key(composer, { key: 'f', code: 'KeyF', ctrlKey: !isMacPlatform(), metaKey: isMacPlatform() })
    expect(opened.defaultPrevented).toBe(true)
    await settle()

    const input = root.querySelector<HTMLInputElement>('.t-thread-find input')!
    expect(input).not.toBeNull()
    expect(document.activeElement).toBe(input)

    key(input, { key: 'Escape' })
    await settle()
    expect(root.querySelector('.t-thread-find')).toBeNull()
    expect(document.activeElement).toBe(composer)
  })

  it('takes a keydown with no key (Chrome autofill) as not the shortcut, without throwing', async () => {
    const { root } = mountChat()
    await settle()
    const composer = root.querySelector<HTMLTextAreaElement>('.t-chat-app__workspace textarea')!
    composer.focus()
    const errors: unknown[] = []
    const onError = (event: ErrorEvent) => errors.push(event.error ?? event.message)
    window.addEventListener('error', onError)
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    try {
      /* What Chrome dispatches for an autofill or password-manager pick: a plain `Event`, so no `key` or `code`. */
      const bare = new Event('keydown', { bubbles: true, cancelable: true })
      composer.dispatchEvent(bare)
      const keyless = new KeyboardEvent('keydown', { bubbles: true, cancelable: true, code: 'KeyF', ctrlKey: !isMacPlatform(), metaKey: isMacPlatform() })
      Object.defineProperty(keyless, 'key', { value: undefined })
      composer.dispatchEvent(keyless)
      await settle()
      expect(bare.defaultPrevented).toBe(false)
      expect(keyless.defaultPrevented).toBe(false)
      expect(errors).toEqual([])
      expect(consoleError).not.toHaveBeenCalled()
      expect(root.querySelector('.t-thread-find')).toBeNull()
    } finally {
      window.removeEventListener('error', onError)
      consoleError.mockRestore()
    }
  })

  it('leaves the shortcut to the browser when the focus is elsewhere', async () => {
    const { root, outside } = mountChat()
    await settle()
    outside.focus()
    const event = key(outside, { key: 'f', code: 'KeyF', ctrlKey: !isMacPlatform(), metaKey: isMacPlatform() })
    expect(event.defaultPrevented).toBe(false)
    await settle()
    expect(root.querySelector('.t-thread-find')).toBeNull()
  })
})
