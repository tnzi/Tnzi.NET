/**
 * `TChatApp` conversation pieces, mounted for real:
 *
 * - Reply (`enableReply`): the quote bar sits in the composer's notice place, the agent receives a
 *   body that starts with the quote, a slash command goes without it, and an Escape the app did not
 *   take (`composer-keydown` comes first) drops the quote and leaves the draft as it was;
 * - the `/` menu's two groups, and the skill chip that removes its command from the text;
 * - the "New" line (`markNewRows`) above the first row that came while the page was away.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import type { ChatMessage } from '../../src/headless/useChat';
import type { SlashMenuItem } from '../../src/headless/slash-menu';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  vi.restoreAllMocks();
});

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const MESSAGES: ChatMessage[] = [
  { id: 'u1', role: 'user', content: 'hi', createdAt: '' },
  { id: 'a1', role: 'assistant', content: '## Plan\n\n```ts\nconst x = 1\n```\nDo **this** first.', createdAt: '' },
];

const ITEMS: SlashMenuItem[] = [
  { command: 'compact', name: 'compact' },
  { command: 'deploy', name: 'deploy', kind: 'skill' },
];

function mount(extra: Record<string, unknown> = {}) {
  const text = ref('')
  const messages = ref<ChatMessage[]>([...MESSAGES])
  const onSend = vi.fn()
  const onKeydown = vi.fn()
  host = document.createElement('div')
  document.body.appendChild(host)
  const Root = defineComponent({
    setup: () => () =>
      h(TChatApp, {
        sidebarStorageKey: null,
        autoApplyTheme: false,
        activeThreadId: 't1',
        messages: messages.value,
        agentName: 'Claude',
        enableReply: true,
        slashCommands: ITEMS,
        inputText: text.value,
        'onUpdate:inputText': (value: string) => (text.value = value),
        onSend,
        onComposerKeydown: onKeydown,
        ...extra,
      }),
  })
  app = createApp(Root)
  app.mount(host)
  return { el: host, text, messages, onSend, onKeydown }
}

const box = (el: HTMLElement) => el.querySelector<HTMLTextAreaElement>('.t-thread-composer textarea')!

async function type(el: HTMLElement, value: string) {
  const input = box(el)
  input.value = value
  input.dispatchEvent(new Event('input'))
  await settle()
}

function key(el: HTMLElement, name: string) {
  const event = new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })
  box(el).dispatchEvent(event)
  return event
}

async function replyTo(el: HTMLElement, id: string) {
  el.querySelector<HTMLElement>(`[data-message-id="${id}"] [data-message-reply]`)!.click()
  await settle()
}

describe('Reply', () => {
  it('shows the quote and sends a body that starts with it', async () => {
    const { el, onSend } = mount()
    await settle()
    await replyTo(el, 'a1')
    const bar = el.querySelector('.t-thread-composer [data-reply-quote-bar]')
    expect(bar?.textContent).toContain('Replying to Claude')
    expect(bar?.textContent).toContain('Do this first.')
    expect(bar?.textContent).not.toContain('```')

    await type(el, 'Agreed')
    key(el, 'Enter')
    await settle()
    const body = onSend.mock.calls[0]![0] as string
    expect(body.startsWith("> Replying to Claude's earlier message:\n> Plan\n>\n> const x = 1\n> Do this first.\n\nAgreed")).toBe(true)
    expect(el.querySelector('[data-reply-quote-bar]')).toBeNull()
  })

  it('names the user on their own message', async () => {
    const { el } = mount({ accountName: 'Tan' })
    await settle()
    await replyTo(el, 'u1')
    expect(el.querySelector('[data-reply-quote-bar]')?.textContent).toContain('Replying to Tan')
  })

  it('sends a slash command without the quote and keeps it waiting', async () => {
    const { el, onSend } = mount({ slashCommands: null })
    await settle()
    await replyTo(el, 'a1')
    await type(el, '/compact')
    key(el, 'Enter')
    await settle()
    expect(onSend.mock.calls[0]![0]).toBe('/compact')
    expect(el.querySelector('[data-reply-quote-bar]')).not.toBeNull()
  })

  it('Escape the app did not take drops the quote and leaves the draft unchanged', async () => {
    const { el, text, onKeydown } = mount()
    await settle()
    await replyTo(el, 'a1')
    await type(el, 'half a thought')
    const event = key(el, 'Escape')
    await settle()
    expect(onKeydown).toHaveBeenCalledWith(event)
    expect(event.defaultPrevented).toBe(true)
    expect(el.querySelector('[data-reply-quote-bar]')).toBeNull()
    expect(text.value).toBe('half a thought')
  })

  it('an Escape the app takes for its own popup keeps the quote, the next one drops it', async () => {
    let popupOpen = true
    const onKeydown = vi.fn((event: KeyboardEvent) => {
      if (event.key === 'Escape' && popupOpen) {
        popupOpen = false
        event.preventDefault()
      }
    })
    const { el } = mount({ onComposerKeydown: onKeydown })
    await settle()
    await replyTo(el, 'a1')
    key(el, 'Escape')
    await settle()
    expect(popupOpen).toBe(false)
    expect(el.querySelector('[data-reply-quote-bar]')).not.toBeNull()

    key(el, 'Escape')
    await settle()
    expect(onKeydown).toHaveBeenCalledTimes(2)
    expect(el.querySelector('[data-reply-quote-bar]')).toBeNull()
  })

  it('a click on the bar shows the original', async () => {
    const { el } = mount()
    await settle()
    await replyTo(el, 'a1')
    const target = el.querySelector<HTMLElement>('[data-message-id="a1"]')!
    const scroll = vi.fn()
    target.scrollIntoView = scroll
    el.querySelector<HTMLElement>('[data-reply-quote-bar] .t-reply-quote__body')!.click()
    expect(scroll).toHaveBeenCalled()
  })

  it('renders a quoted user message compactly', async () => {
    const body = "> Replying to Claude's earlier message:\n> Do this first.\n\nAgreed"
    const { el } = mount({ messages: [...MESSAGES, { id: 'u2', role: 'user', content: body, createdAt: '' }] })
    await settle()
    const bubble = el.querySelector('[data-message-id="u2"] .t-thread-message__bubble--user')!
    expect(bubble.querySelector('[data-reply-quote]')?.textContent).toContain('Do this first.')
    expect(bubble.querySelector('[data-reply-body]')?.textContent).toBe('Agreed')
  })
})

describe('Slash menu groups and the skill chip', () => {
  it('lists two groups', async () => {
    const { el } = mount()
    await settle()
    await type(el, '/')
    const groups = [...el.querySelectorAll('[data-slash-menu] [data-group]')].map((g) => g.getAttribute('data-group'))
    expect(groups).toEqual(['command', 'skill'])
  })

  it('a picked skill shows a chip; removing it removes the command from the text', async () => {
    const { el, text } = mount()
    await settle()
    await type(el, '/dep')
    key(el, 'Enter')
    await settle()
    expect(text.value).toBe('/deploy ')
    await type(el, '/deploy to staging')
    const chip = el.querySelector('[data-skill-chip]')
    expect(chip?.textContent).toContain('Skill: deploy')
    chip!.querySelector<HTMLButtonElement>('button')!.click()
    await settle()
    expect(text.value).toBe('to staging')
    expect(el.querySelector('[data-skill-chip]')).toBeNull()
  })

  it('a picked command shows no chip', async () => {
    const { el } = mount()
    await settle()
    await type(el, '/comp')
    key(el, 'Enter')
    await settle()
    expect(el.querySelector('[data-skill-chip]')).toBeNull()
  })
})

describe('New-rows line', () => {
  it('draws "New" above the first missed row and takes it away on typing', async () => {
    const { el, messages } = mount({ markNewRows: true })
    await settle()
    const hasFocus = vi.spyOn(document, 'hasFocus').mockReturnValue(false)
    window.dispatchEvent(new Event('blur'))
    messages.value = [...messages.value, { id: 'a2', role: 'assistant', content: 'later', createdAt: '' }]
    await settle()
    hasFocus.mockReturnValue(true)
    window.dispatchEvent(new Event('focus'))
    await settle()
    const line = el.querySelector('[data-new-rows]')
    expect(line?.closest('[data-message-id]')?.getAttribute('data-message-id')).toBe('a2')
    expect(line?.textContent?.trim()).toBe('New')

    await type(el, 'x')
    expect(el.querySelector('[data-new-rows]')).toBeNull()
  })

  it('is off by default', async () => {
    const { el, messages } = mount()
    await settle()
    vi.spyOn(document, 'hasFocus').mockReturnValue(false)
    window.dispatchEvent(new Event('blur'))
    messages.value = [...messages.value, { id: 'a2', role: 'assistant', content: 'later', createdAt: '' }]
    vi.spyOn(document, 'hasFocus').mockReturnValue(true)
    window.dispatchEvent(new Event('focus'))
    await settle()
    expect(el.querySelector('[data-new-rows]')).toBeNull()
  })
})
