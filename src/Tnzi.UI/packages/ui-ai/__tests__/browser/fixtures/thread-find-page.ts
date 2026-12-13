/**
 * The page of `threadFind.browser.test.ts`: the built `TChatApp` with a 500-message conversation of which the newest
 * 50 are loaded. Scrolling to the top (or find) asks for the page before, which arrives after a short delay; the
 * server half of find searches all 500. Message 3 holds the only "needle"; "parser" is in messages 3, 480 and 497,
 * twice in 497; message 499 is a finished turn whose tool run holds "foldedword" (folded away).
 */
import { createApp, defineComponent, h, ref, shallowRef } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'

disableRemoteIcons()

const PAGE = 50
const start = Date.parse('2026-12-01T08:00:00Z')

function message(n: number) {
  const createdAt = new Date(start + n * 60_000).toISOString()
  const role = n % 2 ? 'user' : 'assistant'
  const words = n === 3 ? 'the needle and the parser' : n === 480 ? 'a parser here' : n === 497 ? 'parser, then parser again' : 'nothing to see'
  const base = { id: `m${n}`, role, content: `Message ${n}: ${words}. ${'Some longer text that fills the line. '.repeat(4)}`, createdAt }
  if (n !== 499) return base
  return {
    ...base,
    role: 'assistant',
    turnStartedAt: new Date(start + n * 60_000 - 90_000).toISOString(),
    turnEndedAt: createdAt,
    status: 'done',
    toolCalls: [{ id: 'c1', name: 'Bash', status: 'completed', isSuccess: true, input: { command: 'pnpm test' }, output: 'foldedword in the output', textOffset: 0 }],
  }
}

const all = Array.from({ length: 500 }, (_, i) => message(i + 1))
const messages = shallowRef(all.slice(all.length - PAGE))
const loading = ref(false)
let pages = 0

function loadOlder(): void {
  if (loading.value) return
  const first = all.findIndex((m) => m.id === messages.value[0]!.id)
  if (first <= 0) return
  loading.value = true
  setTimeout(() => {
    pages += 1
    messages.value = [...all.slice(Math.max(0, first - PAGE), first), ...messages.value]
    loading.value = false
  }, 40)
}

async function threadFind(query: string) {
  await new Promise((resolve) => setTimeout(resolve, 30))
  const q = query.toLowerCase()
  const hits = all
    .map((m, i) => {
      const text = `${m.content}\n${(m as { toolCalls?: { output: string }[] }).toolCalls?.map((c) => c.output).join('\n') ?? ''}`.toLowerCase()
      let count = 0
      for (let at = text.indexOf(q); at >= 0; at = text.indexOf(q, at + q.length)) count += 1
      return { messageId: m.id, order: i + 1, count }
    })
    .filter((hit) => hit.count > 0)
  return { total: hits.reduce((s, h) => s + h.count, 0), complete: true, hits }
}

createApp(
  defineComponent({
    setup: () => () =>
      h(TChatApp, {
        sidebarStorageKey: null,
        autoApplyTheme: false,
        showToolCalls: true,
        messages: messages.value,
        threads: [{ id: 't1', title: 'A long conversation', updatedAt: new Date(start).toISOString() }],
        activeThreadId: 't1',
        hasOlderMessages: messages.value[0]!.id !== 'm1',
        loadingOlderMessages: loading.value,
        onLoadOlderMessages: loadOlder,
        threadFind,
      }),
  }),
).mount('#app')

;(window as unknown as { fixture: unknown }).fixture = {
  pages: () => pages,
  loaded: () => messages.value.length,
}
