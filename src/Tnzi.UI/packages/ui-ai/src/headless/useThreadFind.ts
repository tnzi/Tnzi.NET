/**
 * Find in the conversation on screen, the way a browser's find works but across the whole history:
 *
 * - **What is rendered** is searched in the DOM (text nodes under `root`, case-insensitive) and painted with the
 *   CSS Custom Highlight API (`::highlight(t-thread-find)` for every hit, `::highlight(t-thread-find-current)` for
 *   the current one), so the markup is never touched. A hit inside something folded (a turn folded to its answer,
 *   a closed run of tool calls) is opened when it becomes the current one: any element marked `data-find-expand`
 *   with `aria-expanded="false"` is a toggle find may click.
 * - **What is not loaded yet** comes from `search`, a server search over every stored message of the thread
 *   (`chatApi.findInThread`, or a product's own for conversations it keeps elsewhere). Going to such a hit pages
 *   the transcript back (`loadOlderMessages`) until the message is there, then scrolls to it.
 *
 * Hits are counted per message: what the DOM shows, or what the message's text holds when more (folded parts are
 * not in the DOM). The query is searched 100 ms after the last keystroke; text streaming into a reply does not
 * search again (only messages arriving or loading do, without moving the current hit).
 */
import { computed, nextTick, ref, shallowRef, watch, type ComputedRef, type Ref } from 'vue'
import { getCurrentScope, onScopeDispose } from 'vue'
import type { ChatMessage } from './useChat'

/** A stored message of the thread that holds the text, with how many times. */
export interface ThreadFindHit {
  messageId: string
  /** The message's position in the thread (oldest first), when the server says. */
  order?: number
  count: number
}

/** The server half of find: where the text occurs in every stored message of the thread, oldest first. */
export interface ThreadFindServerResult {
  total: number
  /** False when the server stopped before the end of the thread (the hits are the oldest ones). */
  complete: boolean
  hits: ThreadFindHit[]
}

/**
 * Searches one thread's stored messages for `query` (case-insensitive). `chatApi.findInThread` is the framework's;
 * a product passes its own for threads it stores itself. Rejecting (or the signal aborting) is not an error to
 * show: find then says it could not search the whole history.
 */
export type ThreadFindSearch = (
  query: string,
  context: { threadId: string; signal: AbortSignal },
) => Promise<ThreadFindServerResult>

export interface UseThreadFindOptions {
  /** The scroller holding the messages, each in an element with `data-message-id`. */
  root: () => HTMLElement | null | undefined
  /** The messages loaded, oldest first. */
  messages: () => readonly ChatMessage[]
  /** The thread on screen; a change searches again. */
  threadId: () => string | null | undefined
  /** The server search; without one only what is loaded is searched. */
  search?: () => ThreadFindSearch | null | undefined
  /** The thread has messages before the first one loaded. */
  hasOlderMessages?: () => boolean
  /** Loads the page before the first message; resolves `true` when one arrived. */
  loadOlderMessages?: () => Promise<boolean>
  /** Wait after the last keystroke, in ms (default 100). */
  debounceMs?: number
  /** Most pages to load back for one hit (default 200). */
  maxPages?: number
  /**
   * Called before find scrolls to a hit, so a scroller that follows its bottom (`useAutoScroll().stopFollowing`)
   * does not pull the view back down.
   */
  beforeScroll?: () => void
}

export interface UseThreadFindReturn {
  isOpen: Ref<boolean>
  query: Ref<string>
  /** Hits over the whole thread, as far as known. */
  total: ComputedRef<number>
  /** The current hit, 1-based; 0 when there is none. */
  position: ComputedRef<number>
  /** The whole history could not be searched (no server search, it failed, or it stopped early). */
  incomplete: Ref<boolean>
  /** A server search, or paging back to a hit, is going on. */
  busy: Ref<boolean>
  open: () => void
  close: () => void
  /** The next hit (down, newer), wrapping round. */
  next: () => Promise<void>
  /** The previous hit (up, older), wrapping round. */
  previous: () => Promise<void>
}

/** Name of the highlight painting every hit. */
export const THREAD_FIND_HIGHLIGHT = 't-thread-find'
/** Name of the highlight painting the current hit. */
export const THREAD_FIND_CURRENT_HIGHLIGHT = 't-thread-find-current'

interface Entry {
  messageId: string
  count: number
  loaded: boolean
}

interface Cursor {
  messageId: string
  index: number
}

interface FoundRange {
  range: Range
  hidden: boolean
}

/** The text of a message find counts in: its content, thinking, and its tool calls' names, inputs and output. */
export function messageFindText(message: ChatMessage): string {
  const parts: string[] = [message.content ?? '']
  if (message.reasoning) parts.push(message.reasoning)
  for (const call of message.toolCalls ?? []) {
    parts.push(call.name ?? '')
    collectStrings(call.input, parts)
    if (call.output) parts.push(call.output)
    for (const block of call.result ?? []) {
      const text = (block as { text?: unknown }).text
      if (typeof text === 'string') parts.push(text)
    }
    if (call.error) parts.push(call.error)
  }
  return parts.join('\n')
}

function collectStrings(value: unknown, into: string[], depth = 0): void {
  if (depth > 8 || value == null) return
  if (typeof value === 'string') into.push(value)
  else if (typeof value === 'number' || typeof value === 'boolean') into.push(String(value))
  else if (Array.isArray(value)) value.forEach((v) => collectStrings(v, into, depth + 1))
  else if (typeof value === 'object') Object.values(value).forEach((v) => collectStrings(v, into, depth + 1))
}

/** Non-overlapping occurrences of `needle` in `haystack`, case-insensitive. */
export function countOccurrences(haystack: string, needle: string): number {
  if (!needle) return 0
  const text = haystack.toLowerCase()
  const q = needle.toLowerCase()
  let count = 0
  for (let at = text.indexOf(q); at >= 0; at = text.indexOf(q, at + q.length)) count += 1
  return count
}

function isHiddenNode(node: Node, root: Element): boolean {
  const parent = node.parentElement
  if (!parent) return true
  const check = (parent as Element & { checkVisibility?: () => boolean }).checkVisibility
  if (typeof check === 'function' && !check.call(parent)) return true
  return hiddenAncestor(parent, root) !== null
}

/** The nearest element from `el` up to `root` that is hidden inline (`v-show`) or with `hidden`. */
function hiddenAncestor(el: Element | null, root: Element): HTMLElement | null {
  for (let node = el; node && node !== root; node = node.parentElement) {
    const html = node as HTMLElement
    if (html.hidden || html.style?.display === 'none') return html
  }
  return null
}

/** Every occurrence of `query` in the text under `root`, in document order. */
export function findRanges(root: Element, query: string): FoundRange[] {
  const q = query.toLowerCase()
  if (!q) return []
  const doc = root.ownerDocument
  const walker = doc.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
    acceptNode: (node) => {
      const parent = node.parentElement
      if (!parent || parent.closest('script, style, [data-find-ignore]')) return NodeFilter.FILTER_REJECT
      return NodeFilter.FILTER_ACCEPT
    },
  })
  const found: FoundRange[] = []
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const data = node.nodeValue ?? ''
    const lower = data.toLowerCase()
    // A lowercase of another length (a few special letters) would shift every offset after it.
    if (lower.length !== data.length) continue
    let hidden: boolean | undefined
    for (let at = lower.indexOf(q); at >= 0; at = lower.indexOf(q, at + q.length)) {
      const range = doc.createRange()
      range.setStart(node, at)
      range.setEnd(node, at + q.length)
      hidden ??= isHiddenNode(node, root)
      found.push({ range, hidden })
    }
  }
  return found
}

function messageOf(range: Range): string | undefined {
  const el = range.startContainer.parentElement?.closest<HTMLElement>('[data-message-id]')
  return el?.dataset.messageId
}

interface HighlightRegistry {
  set: (name: string, highlight: unknown) => void
  delete: (name: string) => void
}

function highlightRegistry(): { registry: HighlightRegistry; make: (ranges: Range[]) => unknown } | null {
  const css = (globalThis as { CSS?: { highlights?: HighlightRegistry } }).CSS
  const HighlightCtor = (globalThis as { Highlight?: new (...ranges: Range[]) => unknown }).Highlight
  if (!css?.highlights || !HighlightCtor) return null
  return { registry: css.highlights, make: (ranges) => new HighlightCtor(...ranges) }
}

const nextFrame = () =>
  new Promise<void>((resolve) => {
    if (typeof requestAnimationFrame === 'function') requestAnimationFrame(() => resolve())
    else setTimeout(resolve, 0)
  })

export function useThreadFind(options: UseThreadFindOptions): UseThreadFindReturn {
  const debounceMs = options.debounceMs ?? 100
  const maxPages = options.maxPages ?? 200
  const isOpen = ref(false)
  const query = ref('')
  const incomplete = ref(false)
  const busy = ref(false)
  const entries = shallowRef<Entry[]>([])
  const cursor = shallowRef<Cursor | null>(null)
  let server: ThreadFindServerResult | null = null
  let serverFailed = false
  let controller: AbortController | null = null
  let timer: ReturnType<typeof setTimeout> | null = null
  /* Bumped by every new search and close: an older search or paging stops when it sees another value. */
  let generation = 0

  const total = computed(() => entries.value.reduce((sum, e) => sum + e.count, 0))
  const position = computed(() => {
    const at = cursor.value
    if (!at) return 0
    let before = 0
    for (const entry of entries.value) {
      if (entry.messageId === at.messageId) return before + Math.min(at.index, entry.count - 1) + 1
      before += entry.count
    }
    return 0
  })

  function currentQuery(): string {
    return query.value.trim()
  }

  function messageElement(id: string): HTMLElement | null {
    return options.root()?.querySelector<HTMLElement>(`[data-message-id="${CSS.escape(id)}"]`) ?? null
  }

  /** The hits per message: unloaded ones (older) from the server, then the loaded ones from the DOM and their text. */
  function recount(): void {
    const q = currentQuery()
    const root = options.root()
    if (!q) {
      entries.value = []
      return
    }
    const domCounts = new Map<string, number>()
    if (root) {
      for (const found of findRanges(root, q)) {
        const id = messageOf(found.range)
        if (id) domCounts.set(id, (domCounts.get(id) ?? 0) + 1)
      }
    }
    const messages = options.messages()
    const loaded = new Set(messages.map((m) => m.id))
    const next: Entry[] = []
    const unloaded = (server?.hits ?? []).filter((h) => !loaded.has(h.messageId) && h.count > 0)
    unloaded.sort((a, b) => (a.order ?? 0) - (b.order ?? 0))
    for (const hit of unloaded) next.push({ messageId: hit.messageId, count: hit.count, loaded: false })
    for (const message of messages) {
      const count = Math.max(domCounts.get(message.id) ?? 0, countOccurrences(messageFindText(message), q))
      if (count > 0) next.push({ messageId: message.id, count, loaded: true })
    }
    entries.value = next
    if (cursor.value && !next.some((e) => e.messageId === cursor.value!.messageId)) cursor.value = null
    incomplete.value =
      (server ? !server.complete : false)
      || ((options.hasOlderMessages?.() ?? false) && (serverFailed || !options.search?.()))
  }

  /** Paints every visible hit, and the current one apart. */
  function paint(current: Range | null): void {
    const api = highlightRegistry()
    if (!api) return
    const root = options.root()
    const q = currentQuery()
    if (!isOpen.value || !root || !q) {
      api.registry.delete(THREAD_FIND_HIGHLIGHT)
      api.registry.delete(THREAD_FIND_CURRENT_HIGHLIGHT)
      return
    }
    const ranges = findRanges(root, q).filter((f) => !f.hidden).map((f) => f.range)
    api.registry.set(THREAD_FIND_HIGHLIGHT, api.make(ranges))
    if (current) api.registry.set(THREAD_FIND_CURRENT_HIGHLIGHT, api.make([current]))
    else api.registry.delete(THREAD_FIND_CURRENT_HIGHLIGHT)
  }

  /** The visible hits of one message, opening what folds a hit away when `index` is not among them yet. */
  async function revealInMessage(messageId: string, index: number, token: number): Promise<Range | null> {
    const q = currentQuery()
    for (let round = 0; round < 4; round += 1) {
      const el = messageElement(messageId)
      if (!el) return null
      const found = findRanges(el, q)
      const visible = found.filter((f) => !f.hidden)
      if (index < visible.length || token !== generation) return visible[Math.min(index, visible.length - 1)]?.range ?? null
      const toggles = new Set<HTMLElement>()
      for (const f of found.filter((x) => x.hidden)) {
        const hidden = hiddenAncestor(f.range.startContainer.parentElement, el)
        const toggle = hidden?.parentElement?.querySelector<HTMLElement>('[data-find-expand][aria-expanded="false"]')
        if (toggle) toggles.add(toggle)
      }
      if (toggles.size === 0) {
        el.querySelectorAll<HTMLElement>('[data-find-expand][aria-expanded="false"]').forEach((toggle) => {
          if (!hiddenAncestor(toggle, el)) toggles.add(toggle)
        })
      }
      if (toggles.size === 0) return visible[visible.length - 1]?.range ?? null
      toggles.forEach((toggle) => toggle.click())
      await nextTick()
      await nextFrame()
    }
    const el = messageElement(messageId)
    const visible = el ? findRanges(el, q).filter((f) => !f.hidden) : []
    return visible[Math.min(index, visible.length - 1)]?.range ?? null
  }

  function scrollTo(target: Range | null, messageId: string): void {
    const el = target?.startContainer.parentElement ?? messageElement(messageId)
    if (el) options.beforeScroll?.()
    el?.scrollIntoView?.({ block: 'center', inline: 'nearest' })
  }

  /** Makes `target` the current hit: pages back to its message when needed, opens it, scrolls to it. */
  async function go(target: Cursor): Promise<void> {
    const token = generation
    cursor.value = target
    const isLoaded = () => options.messages().some((m) => m.id === target.messageId)
    if (!isLoaded()) {
      busy.value = true
      try {
        for (let page = 0; page < maxPages && !isLoaded(); page += 1) {
          if (token !== generation || !(options.hasOlderMessages?.() ?? false) || !options.loadOlderMessages) break
          const arrived = await options.loadOlderMessages()
          if (!arrived) break
          await nextTick()
        }
      } finally {
        if (token === generation) busy.value = false
      }
      if (token !== generation) return
      await nextTick()
    }
    if (!isLoaded()) {
      recount()
      return
    }
    const range = await revealInMessage(target.messageId, target.index, token)
    if (token !== generation) return
    recount()
    cursor.value = target
    paint(range)
    scrollTo(range, target.messageId)
  }

  /** The hit `offset` places from the current one (wrapping), as a message and an index in it. */
  function step(offset: number): Cursor | null {
    const list = entries.value
    const sum = total.value
    if (sum === 0) return null
    const from = position.value === 0 ? (offset > 0 ? 0 : 1) : position.value
    let at = ((from - 1 + offset) % sum + sum) % sum
    for (const entry of list) {
      if (at < entry.count) return { messageId: entry.messageId, index: at }
      at -= entry.count
    }
    return null
  }

  async function next(): Promise<void> {
    const target = step(1)
    if (target) await go(target)
  }

  async function previous(): Promise<void> {
    const target = step(-1)
    if (target) await go(target)
  }

  /** Searches the query from scratch: what is loaded at once, the server next. */
  async function run(): Promise<void> {
    generation += 1
    const token = generation
    controller?.abort()
    controller = null
    server = null
    serverFailed = false
    cursor.value = null
    busy.value = false
    await nextTick()
    recount()
    const q = currentQuery()
    if (!q) {
      paint(null)
      return
    }
    const newestLoaded = [...entries.value].reverse().find((e) => e.loaded)
    if (newestLoaded) await go({ messageId: newestLoaded.messageId, index: newestLoaded.count - 1 })
    else paint(null)

    const search = options.search?.()
    const threadId = options.threadId()
    if (!search || !threadId) return
    const ctrl = new AbortController()
    controller = ctrl
    busy.value = true
    try {
      const result = await search(q, { threadId, signal: ctrl.signal })
      if (token !== generation) return
      server = result
    } catch {
      if (token !== generation) return
      serverFailed = true
    } finally {
      if (token === generation) busy.value = false
    }
    recount()
    if (!cursor.value) {
      const newest = entries.value[entries.value.length - 1]
      if (newest) await go({ messageId: newest.messageId, index: newest.count - 1 })
    }
  }

  function schedule(): void {
    if (timer) clearTimeout(timer)
    timer = setTimeout(() => {
      timer = null
      if (isOpen.value) void run()
    }, debounceMs)
  }

  function open(): void {
    if (isOpen.value) return
    isOpen.value = true
    if (currentQuery()) schedule()
  }

  function close(): void {
    isOpen.value = false
    generation += 1
    controller?.abort()
    controller = null
    if (timer) clearTimeout(timer)
    timer = null
    busy.value = false
    cursor.value = null
    entries.value = []
    paint(null)
  }

  watch(query, () => {
    if (isOpen.value) schedule()
  })
  watch(
    () => options.threadId(),
    () => {
      if (isOpen.value) schedule()
    },
  )
  /* Messages arriving or loading (not text streaming into one): count again, keep the current hit. */
  watch(
    () => options.messages().map((m) => m.id).join('\n'),
    async () => {
      if (!isOpen.value || !currentQuery() || busy.value) return
      await nextTick()
      recount()
      const at = cursor.value
      const el = at ? messageElement(at.messageId) : null
      const visible = el ? findRanges(el, currentQuery()).filter((f) => !f.hidden) : []
      paint(at ? visible[Math.min(at.index, visible.length - 1)]?.range ?? null : null)
    },
  )

  if (getCurrentScope()) onScopeDispose(close)

  return { isOpen, query, total, position, incomplete, busy, open, close, next, previous }
}
