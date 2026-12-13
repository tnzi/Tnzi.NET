/**
 * `useThreadFind`: find in the conversation over what is rendered and, through the server search, over history not
 * loaded yet. Rendered here as plain elements with `data-message-id`, the way `TChatApp` renders a thread; a
 * folded part is an element hidden inline (`v-show`) behind a `data-find-expand` toggle.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createApp, defineComponent, h, nextTick, ref, shallowRef, type App } from 'vue'
import {
  countOccurrences,
  findRanges,
  messageFindText,
  useThreadFind,
  THREAD_FIND_CURRENT_HIGHLIGHT,
  THREAD_FIND_HIGHLIGHT,
  type ThreadFindSearch,
  type UseThreadFindReturn,
} from '../../src/headless/useThreadFind'
import type { ChatMessage } from '../../src/headless/useChat'

const now = new Date().toISOString()
const msg = (id: string, content: string, extra: Partial<ChatMessage> = {}): ChatMessage =>
  ({ id, role: 'assistant', content, createdAt: now, ...extra }) as ChatMessage

/* A registry standing in for `CSS.highlights`, which happy-dom lacks. */
const painted = new Map<string, Range[]>()
class FakeHighlight {
  readonly ranges: Range[]
  constructor(...ranges: Range[]) {
    this.ranges = ranges
  }
}

beforeEach(() => {
  painted.clear()
  vi.stubGlobal('Highlight', FakeHighlight)
  const css = (globalThis as { CSS?: Record<string, unknown> }).CSS ?? {}
  vi.stubGlobal('CSS', {
    ...css,
    escape: (value: string) => value.replace(/"/g, '\\"'),
    highlights: {
      set: (name: string, highlight: FakeHighlight) => painted.set(name, highlight.ranges),
      delete: (name: string) => painted.delete(name),
    },
  })
  Element.prototype.scrollIntoView = vi.fn()
})

let app: App | null = null
let host: HTMLElement | null = null
afterEach(() => {
  app?.unmount()
  host?.remove()
  app = null
  host = null
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

interface Harness {
  find: UseThreadFindReturn
  root: () => HTMLElement
  messages: ReturnType<typeof shallowRef<ChatMessage[]>>
  loads: () => number
}

/**
 * A thread of `all` messages of which the newest `pageSize` are loaded; `loadOlderMessages` loads the page before.
 * Message `folded` renders its tool output hidden behind a toggle.
 */
function mountThread(all: ChatMessage[], options: { pageSize?: number; search?: ThreadFindSearch; folded?: string } = {}): Harness {
  const pageSize = options.pageSize ?? all.length
  const messages = shallowRef(all.slice(all.length - pageSize))
  const open = ref(new Set<string>())
  let loads = 0
  let find!: UseThreadFindReturn
  const rootRef = ref<HTMLElement | null>(null)
  const Thread = defineComponent({
    setup() {
      find = useThreadFind({
        root: () => rootRef.value,
        messages: () => messages.value,
        threadId: () => 't1',
        search: () => options.search,
        hasOlderMessages: () => messages.value[0]?.id !== all[0]?.id,
        loadOlderMessages: async () => {
          loads += 1
          const first = all.findIndex((m) => m.id === messages.value[0]!.id)
          messages.value = [...all.slice(Math.max(0, first - pageSize), first), ...messages.value]
          return true
        },
        debounceMs: 0,
      })
      return () =>
        h('div', { ref: rootRef }, messages.value.map((m) =>
          h('div', { key: m.id, 'data-message-id': m.id }, [
            h('p', m.content),
            m.id === options.folded
              ? h('div', [
                  h('button', {
                    'data-find-expand': '',
                    'aria-expanded': String(open.value.has(m.id)),
                    onClick: () => (open.value = new Set([...open.value, m.id])),
                  }, 'steps'),
                  h('div', { style: open.value.has(m.id) ? {} : { display: 'none' } }, m.toolCalls?.[0]?.output ?? ''),
                ])
              : null,
          ]),
        ))
    },
  })
  host = document.createElement('div')
  document.body.appendChild(host)
  app = createApp(Thread)
  app.mount(host)
  return { find, root: () => rootRef.value!, messages, loads: () => loads }
}

async function settle(): Promise<void> {
  for (let i = 0; i < 12; i += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0))
    await nextTick()
  }
}

const currentText = () => painted.get(THREAD_FIND_CURRENT_HIGHLIGHT)?.[0]?.toString()
const currentMessage = () =>
  painted.get(THREAD_FIND_CURRENT_HIGHLIGHT)?.[0]?.startContainer.parentElement?.closest<HTMLElement>('[data-message-id]')?.dataset.messageId

describe('find helpers', () => {
  it('counts case-insensitively without overlaps', () => {
    expect(countOccurrences('Config config CONFIG', 'config')).toBe(3)
    expect(countOccurrences('aaaa', 'aa')).toBe(2)
    expect(countOccurrences('anything', '')).toBe(0)
  })

  it('reads a message with its thinking and tool calls', () => {
    const text = messageFindText(msg('m', 'answer', {
      reasoning: 'thought',
      toolCalls: [{ name: 'Bash', input: { command: 'pnpm build' }, output: 'done', result: [{ type: 'text', text: 'block' }], error: 'oops' }],
    } as Partial<ChatMessage>))
    for (const part of ['answer', 'thought', 'Bash', 'pnpm build', 'done', 'block', 'oops']) expect(text).toContain(part)
  })

  it('finds ranges in text nodes and says which are hidden', () => {
    const root = document.createElement('div')
    root.innerHTML = '<p>Alpha alpha</p><div style="display:none">alpha</div>'
    document.body.appendChild(root)
    const found = findRanges(root, 'ALPHA')
    expect(found.map((f) => f.hidden)).toEqual([false, false, true])
    expect(found[1]!.range.toString()).toBe('alpha')
    root.remove()
  })
})

describe('useThreadFind', () => {
  it('starts at the newest hit on screen and moves with next and previous, wrapping round', async () => {
    const { find } = mountThread([msg('a', 'the parser reads'), msg('b', 'nothing here'), msg('c', 'parser and parser')])
    find.open()
    find.query.value = 'parser'
    await settle()

    expect(find.total.value).toBe(3)
    expect(find.position.value).toBe(3)
    expect(currentMessage()).toBe('c')
    expect(painted.get(THREAD_FIND_HIGHLIGHT)).toHaveLength(3)

    await find.next()
    expect(find.position.value).toBe(1)
    expect(currentMessage()).toBe('a')

    await find.previous()
    expect(find.position.value).toBe(3)
    await find.previous()
    expect(find.position.value).toBe(2)
    expect(currentMessage()).toBe('c')
    expect(currentText()).toBe('parser')
  })

  it('in a 500-message thread, finds a word of message 3 through the server and pages back to it', async () => {
    const all = Array.from({ length: 500 }, (_, i) => msg(`m${i + 1}`, i === 2 ? 'the needle is here' : `message ${i + 1}`))
    const search = vi.fn<ThreadFindSearch>(async (query) => ({
      total: 1,
      complete: true,
      hits: all
        .map((m, i) => ({ messageId: m.id, order: i + 1, count: countOccurrences(m.content, query) }))
        .filter((h) => h.count > 0),
    }))
    const { find, loads, messages } = mountThread(all, { pageSize: 50, search })
    find.open()
    find.query.value = 'needle'
    await settle()

    expect(search).toHaveBeenCalledWith('needle', expect.objectContaining({ threadId: 't1' }))
    expect(messages.value.some((m) => m.id === 'm3')).toBe(true)
    expect(loads()).toBe(9)
    expect(find.total.value).toBe(1)
    expect(find.position.value).toBe(1)
    expect(currentMessage()).toBe('m3')
    expect(currentText()).toBe('needle')
    expect(find.incomplete.value).toBe(false)
  })

  it('counts hits in history not loaded and goes there on Shift+Enter', async () => {
    const all = Array.from({ length: 30 }, (_, i) => msg(`m${i + 1}`, i === 1 || i === 28 ? 'apple' : 'pear'))
    const search: ThreadFindSearch = async () => ({ total: 2, complete: true, hits: [{ messageId: 'm2', order: 2, count: 1 }, { messageId: 'm29', order: 29, count: 1 }] })
    const { find } = mountThread(all, { pageSize: 10, search })
    find.open()
    find.query.value = 'apple'
    await settle()

    expect(find.total.value).toBe(2)
    expect(find.position.value).toBe(2)
    expect(currentMessage()).toBe('m29')

    await find.previous()
    await settle()
    expect(find.position.value).toBe(1)
    expect(currentMessage()).toBe('m2')
  })

  it('opens a folded part that holds the hit', async () => {
    const all = [msg('a', 'answer', { toolCalls: [{ name: 'Bash', output: 'build failed: needle' }] } as Partial<ChatMessage>)]
    const { find, root } = mountThread(all, { folded: 'a' })
    find.open()
    find.query.value = 'needle'
    await settle()

    expect(find.total.value).toBe(1)
    expect(root().querySelector('[data-find-expand]')!.getAttribute('aria-expanded')).toBe('true')
    expect(currentText()).toBe('needle')
  })

  it('says the history was not all searched when the server stopped early or failed', async () => {
    const all = Array.from({ length: 20 }, (_, i) => msg(`m${i + 1}`, 'word'))
    const partial = mountThread(all, { pageSize: 5, search: async () => ({ total: 0, complete: false, hits: [] }) })
    partial.find.open()
    partial.find.query.value = 'word'
    await settle()
    expect(partial.find.incomplete.value).toBe(true)
    app!.unmount()
    host!.remove()

    const failing = mountThread(all, { pageSize: 5, search: async () => Promise.reject(new Error('down')) })
    failing.find.open()
    failing.find.query.value = 'word'
    await settle()
    expect(failing.find.incomplete.value).toBe(true)
    expect(failing.find.total.value).toBe(5)
  })

  it('searches once per pause in typing, and not again while a reply streams', async () => {
    const search = vi.fn<ThreadFindSearch>(async () => ({ total: 0, complete: true, hits: [] }))
    const { find, messages } = mountThread([msg('a', 'one'), msg('b', 'two')], { search })
    find.open()
    find.query.value = 'o'
    find.query.value = 'on'
    find.query.value = 'one'
    await settle()
    expect(search).toHaveBeenCalledTimes(1)
    expect(search).toHaveBeenLastCalledWith('one', expect.anything())

    messages.value = messages.value.map((m) => (m.id === 'b' ? { ...m, content: 'two one', isStreaming: true } : m))
    await settle()
    expect(search).toHaveBeenCalledTimes(1)
  })

  it('clears the highlights on close', async () => {
    const { find } = mountThread([msg('a', 'word')])
    find.open()
    find.query.value = 'word'
    await settle()
    expect(painted.has(THREAD_FIND_HIGHLIGHT)).toBe(true)
    find.close()
    expect(painted.size).toBe(0)
    expect(find.total.value).toBe(0)
  })
})
