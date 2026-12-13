/**
 * `TChatApp` bringing a given message into view: `revealMessage(id)` loads older pages (`load-older-messages`) until
 * the message is there, marks it and says so (`message-revealed`); `openAt` does it once per conversation and id.
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, nextTick, reactive, ref, type App } from 'vue'

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue')

let app: App | null = null
let host: HTMLElement | null = null

afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  document.body.innerHTML = ''
})

async function settle(): Promise<void> {
  for (let i = 0; i < 8; i += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0))
    await nextTick()
  }
}

const message = (id: string, role: 'user' | 'assistant') => ({ id, role, content: `text of ${id}`, createdAt: '2026-12-12T09:00:00Z' })
/** Three pages of two messages each; the newest is loaded first. */
const pages = [
  [message('u1', 'user'), message('a1', 'assistant')],
  [message('u2', 'user'), message('a2', 'assistant')],
  [message('u3', 'user'), message('a3', 'assistant')],
]

function mountChat(initial: { openAt?: string | null } = {}) {
  const state = reactive({ loaded: 1, loading: false, openAt: initial.openAt ?? null as string | null })
  const revealed = vi.fn()
  const older = vi.fn(() => {
    state.loading = true
    setTimeout(() => {
      state.loaded = Math.min(pages.length, state.loaded + 1)
      state.loading = false
    }, 0)
  })
  const chat = ref<{ revealMessage: (id: string) => Promise<boolean> } | null>(null)
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(defineComponent({
    setup: () => () =>
      h(TChatApp, {
        ref: chat,
        sidebarStorageKey: null,
        autoApplyTheme: false,
        showLanding: false,
        activeThreadId: 't1',
        messages: pages.slice(pages.length - state.loaded).flat(),
        hasOlderMessages: state.loaded < pages.length,
        loadingOlderMessages: state.loading,
        openAt: state.openAt,
        onLoadOlderMessages: older,
        onMessageRevealed: revealed,
      }),
  }))
  app.mount(host)
  return { state, chat, older, revealed, root: host }
}

describe('TChatApp revealMessage', () => {
  it('loads older pages until the message is there, marks it and says it was found', async () => {
    const { chat, older, revealed, root } = mountChat()
    await settle()
    expect(root.querySelector('[data-message-id="u1"]')).toBeNull()

    const found = await chat.value!.revealMessage('u1')
    await settle()

    expect(found).toBe(true)
    expect(older).toHaveBeenCalledTimes(2)
    expect(revealed).toHaveBeenCalledWith('u1', true)
    expect(root.querySelector('[data-message-id="u1"]')!.classList.contains('t-chat-app__message--revealed')).toBe(true)
    expect(root.querySelectorAll('.t-chat-app__message--revealed')).toHaveLength(1)
  })

  it('says it was not found when the message is in no page', async () => {
    const { chat, older, revealed, root } = mountChat()
    await settle()
    expect(await chat.value!.revealMessage('nope')).toBe(false)
    expect(older).toHaveBeenCalledTimes(2)
    expect(revealed).toHaveBeenCalledWith('nope', false)
    expect(root.querySelector('.t-chat-app__message--revealed')).toBeNull()
  })
})

describe('TChatApp openAt', () => {
  it('opens at the given message once, and again when it is set to another', async () => {
    const { state, revealed, root } = mountChat({ openAt: 'u2' })
    await vi.waitFor(() => expect(revealed).toHaveBeenCalledWith('u2', true))
    expect(root.querySelector('[data-message-id="u2"]')!.classList.contains('t-chat-app__message--revealed')).toBe(true)

    state.loaded = 3
    await settle()
    expect(revealed).toHaveBeenCalledTimes(1)

    state.openAt = 'a3'
    await vi.waitFor(() => expect(revealed).toHaveBeenCalledWith('a3', true))
    expect(revealed).toHaveBeenCalledTimes(2)
  })
})

describe('TChatApp message-before slot', () => {
  it('draws the application’s line inside each message’s row, before the message', async () => {
    host = document.createElement('div')
    document.body.appendChild(host)
    app = createApp(defineComponent({
      setup: () => () =>
        h(TChatApp, {
          sidebarStorageKey: null, autoApplyTheme: false, showLanding: false, activeThreadId: 't1', messages: pages[2],
        }, {
          'message-before': ({ message: m, index }: { message: { id: string }; index: number }) =>
            m.id === 'a3' ? h('p', { class: 'mine' }, `before ${m.id} at ${index}`) : null,
        }),
    }))
    app.mount(host)
    await settle()
    const row = host.querySelector('[data-message-id="a3"]')!
    const line = row.querySelector('.mine')!
    expect(line.textContent).toBe('before a3 at 1')
    expect(line.compareDocumentPosition(row.querySelector('.t-thread-message')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(host.querySelectorAll('.mine')).toHaveLength(1)
  })
})
