/**
 * The page of the live-run cases in `threadSwitch.browser.test.ts`: the built `TChatApp` driven by
 * the real `useChatThreads`, against a fake server in this page. Conversation `a` is finished;
 * conversation `live` has a run still going. Opening `live` goes the way it does in an app: its
 * transcript loads, the hook asks for the thread's active runs, finds one and picks its stream up
 * from the start, so the run's events so far are replayed (catch-up) into a new reply row, and
 * then keep coming. `window.chat.open(id)` opens a conversation as a click in the sidebar does.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'
import { useChatThreads } from '../../../dist/headless.js'

disableRemoteIcons()

const params = new URLSearchParams(location.search)
/** Delay of the transcript read, of the active-runs read, and between live chunks (ms). */
const LOAD_MS = Number(params.get('load') ?? 80)
const RUNS_MS = Number(params.get('runs') ?? 40)
const CHUNK_MS = Number(params.get('chunk') ?? 60)

const PARAGRAPH =
  'The change reads the configuration once at startup and keeps it in memory, so a request no longer opens the file. '
  + 'Every caller goes through the same accessor, which also validates the values and reports the first one that is wrong. '

const at = (minute: number) => new Date(Date.UTC(2026, 11, 1, 10, minute)).toISOString()

function storedTranscript(thread: string, turns: number, endsWithQuestion: boolean) {
  const rows: Record<string, unknown>[] = []
  let order = 0
  for (let turn = 0; turn < turns; turn += 1) {
    rows.push({ id: `${thread}-u${turn}`, role: 'user', content: `Question ${turn + 1} in ${thread}`, creationTime: at(turn * 2), order: order++ })
    if (endsWithQuestion && turn === turns - 1) break
    rows.push({
      id: `${thread}-a${turn}`,
      role: 'assistant',
      content: [`## Step ${turn + 1}`, PARAGRAPH.repeat(3), '```ts', ...Array.from({ length: 10 }, (_, i) => `const v${i} = read(${i})`), '```', PARAGRAPH.repeat(2)].join('\n\n'),
      creationTime: at(turn * 2 + 1),
      order: order++,
      toolCalls: JSON.stringify(Array.from({ length: 6 }, (_, call) => ({
        id: `${thread}-${turn}-c${call}`,
        name: call % 2 ? 'Read' : 'Bash',
        status: 'completed',
        isSuccess: true,
        input: call % 2 ? { file_path: `/src/file${call}.ts` } : { command: `pnpm test ${call}` },
        output: 'line of output\n'.repeat(20),
      }))),
    })
  }
  return rows
}

const transcripts: Record<string, Record<string, unknown>[]> = {
  a: storedTranscript('a', 3, false),
  live: storedTranscript('live', 7, true),
}

const wait = (ms: number) => new Promise((done) => setTimeout(done, ms))
const ok = <T>(data: T) => ({ succeeded: true, data })

/* The run's stream. The run began at `live-u3` and went on by itself across several answers: each
   finished answer is stored (`turn_completed`), and the questions queued meanwhile were handed to it
   (`user_message`), so the stored transcript already holds `live-a3`..`live-a5` and `live-u4`..`live-u6`.
   A stream read from the start replays all of that at once (the catch-up), then the answer to
   `live-u6` goes on a chunk at a time and never ends while the page is open. */
function runStream(): Response {
  const encoder = new TextEncoder()
  const frame = (event: Record<string, unknown>) => encoder.encode(`data: ${JSON.stringify(event)}\n\n`)
  let sequence = 0
  const event = (fields: Record<string, unknown>) => frame({ sequence: ++sequence, threadId: 'live', ...fields })
  const answer = (controller: ReadableStreamDefaultController<Uint8Array>, turn: number) => {
    controller.enqueue(event({ reasoningDelta: 'Looking at what the tests need. '.repeat(12) }))
    for (let call = 0; call < 6; call += 1) {
      const name = call % 2 ? 'Read' : 'Bash'
      controller.enqueue(event({
        eventType: 'tool_call',
        isToolCall: true,
        toolCallNames: [name],
        toolCalls: [{ id: `live-${turn}-c${call}`, name, status: 'completed', isSuccess: true, input: { command: `step ${call}` }, output: 'output\n'.repeat(10) }],
      }))
      controller.enqueue(event({ delta: `${PARAGRAPH}\n\n` }))
    }
  }
  const body = new ReadableStream<Uint8Array>({
    async start(controller) {
      controller.enqueue(event({ eventType: 'run_started', runId: 'run-live', userMessageId: 'live-u3' }))
      for (let turn = 3; turn < 6; turn += 1) {
        answer(controller, turn)
        controller.enqueue(event({ eventType: 'turn_completed', eventData: { assistantMessageId: `live-a${turn}`, backgroundTasks: [] } }))
        controller.enqueue(event({ eventType: 'user_message', eventData: { taken: true, threadMessageId: `live-u${turn + 1}`, text: `Question ${turn + 2} in live` } }))
      }
      answer(controller, 6)
      for (;;) {
        await wait(CHUNK_MS)
        controller.enqueue(event({ delta: `${PARAGRAPH} ` }))
      }
    },
  })
  return new Response(body, { status: 200, headers: { 'content-type': 'text/event-stream' } })
}

const realFetch = window.fetch.bind(window)
window.fetch = (input: RequestInfo | URL, init?: RequestInit) => {
  const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url
  return url.includes('/runs/run-live/stream') ? Promise.resolve(runStream()) : realFetch(input, init)
}

const threadApi = {
  getList: async () => ok({ items: [{ id: 'a', title: 'Conversation a' }, { id: 'live', title: 'Live conversation' }], totalCount: 2 }),
  getMessages: async (id: string) => {
    await wait(LOAD_MS)
    return ok({ messages: transcripts[id] ?? [], hasMore: false })
  },
  getDetail: async (id: string) => ok({ id, title: id }),
  getAttachment: async () => ok(new Blob(['x'])),
}
const chatApi = {
  getChatStreamUrl: () => '/api/chat/stream',
  getActiveRuns: async (id: string) => {
    await wait(RUNS_MS)
    return ok(id === 'live' ? [{ runId: 'run-live', userMessageId: 'live-u3', status: 'running' }] : [])
  },
  getRunStreamUrl: (runId: string, from = 0) => `/api/chat/runs/${runId}/stream?fromSequence=${from}`,
  cancelRun: async () => ok(true),
}

const chat = useChatThreads({
  http: { getAccessToken: () => 'token', refreshAccessToken: async () => 'token', reportUnauthorized: () => {} },
  threadApi,
  chatApi,
  attention: false,
  approvalPollMs: 0,
  messageQueuePollMs: 0,
  messageQueueHeldPollMs: 0,
  recentsStorageKey: null,
} as never)

createApp(
  defineComponent({
    setup: () => () =>
      h(TChatApp, {
        sidebarStorageKey: null,
        autoApplyTheme: false,
        showToolCalls: true,
        scrollMode: 'follow',
        threads: chat.threads.value,
        activeThreadId: chat.activeThreadId.value,
        openingThreadId: chat.openingThreadId.value,
        messages: chat.messages.value,
        isStreaming: chat.isStreaming.value,
        onSelectThread: (id: string) => void chat.selectThread(id),
      }),
  }),
).mount('#app')

;(window as unknown as { chat: unknown }).chat = {
  open: (id: string) => chat.selectThread(id),
  ready: () => chat.loadThreads(),
}
