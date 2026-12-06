/**
 * The page of `threadSwitch.browser.test.ts`: the built `TChatApp` with three long conversations,
 * switched through `window.chat`:
 * - `open(id)`: the loading path `useChatThreads` takes. `openingThreadId` names the thread at once
 *   (the main area shows its loading state), and a moment later the transcript, `activeThreadId`
 *   and the end of the loading state arrive together;
 * - `switchTo(id)`: a direct switch, the transcript and `activeThreadId` changing together;
 * - `reattach()`: a run still going is picked up after the open, its answer streaming in;
 * - `showPage()` / `showChat()`: leave the conversation for a page and come back.
 * Thread `c` ends with an answer still running.
 */
import { createApp, defineComponent, h, ref, shallowRef } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'

disableRemoteIcons()

const now = new Date().toISOString()

const PARAGRAPH =
  'The change reads the configuration once at startup and keeps it in memory, so a request no longer opens the file. '
  + 'Every caller goes through the same accessor, which also validates the values and reports the first one that is wrong. '

function answer(thread: string, turn: number, running: boolean) {
  const body = [
    `## Step ${turn + 1} of ${thread}`,
    PARAGRAPH.repeat(3),
    '```ts',
    ...Array.from({ length: 12 }, (_, line) => `const value${line} = read('${thread}-${turn}-${line}')`),
    '```',
    PARAGRAPH.repeat(2),
    '- one point that matters\n- another point that matters\n- a third one',
  ].join('\n\n')
  return {
    id: `${thread}-a${turn}`,
    role: 'assistant',
    content: body,
    reasoning: `Thinking about step ${turn + 1}. `.repeat(20),
    toolCalls: Array.from({ length: 4 }, (_, call) => ({
      id: `${thread}-${turn}-call${call}`,
      name: call % 2 ? 'Read' : 'Bash',
      status: running && call === 3 ? 'running' : 'completed',
      isSuccess: true,
      input: call % 2 ? { file_path: `/src/file${call}.ts` } : { command: `pnpm test --filter ${thread}${call}` },
      output: 'line of output\n'.repeat(30),
    })),
    createdAt: now,
    isStreaming: running,
    status: running ? 'streaming' : 'done',
  }
}

function transcript(thread: string, turns: number, runningLast = false) {
  return Array.from({ length: turns }, (_, turn) => [
    { id: `${thread}-u${turn}`, role: 'user', content: `Question ${turn + 1} in ${thread}: what does this part do?`, createdAt: now },
    answer(thread, turn, runningLast && turn === turns - 1),
  ]).flat()
}

const transcripts: Record<string, ReturnType<typeof transcript>> = {
  a: transcript('a', 7),
  b: transcript('b', 7),
  c: transcript('c', 7, true),
}

const view = ref('chat')
const activeThreadId = ref<string | undefined>('a')
const openingThreadId = ref<string | undefined>(undefined)
const messages = shallowRef(transcripts.a!)

createApp(
  defineComponent({
    setup: () => () =>
      h(TChatApp, {
        sidebarStorageKey: null,
        autoApplyTheme: false,
        showToolCalls: true,
        view: view.value,
        'onUpdate:view': (next: string) => (view.value = next),
        mainNav: [{ id: 'projects', label: 'Projects', icon: 'lucide:folder' }],
        messages: messages.value,
        isStreaming: messages.value.some((m) => m.isStreaming),
        threads: Object.keys(transcripts).map((id) => ({ id, title: `Conversation ${id}`, updatedAt: now })),
        activeThreadId: activeThreadId.value,
        openingThreadId: openingThreadId.value,
      }, {
        view: () => h('div', { class: 'fixture-page', style: 'height:2000px' }, 'A page'),
      }),
  }),
).mount('#app')

;(window as unknown as { chat: unknown }).chat = {
  open(id: string, delay = 60): Promise<void> {
    openingThreadId.value = id
    return new Promise((done) =>
      setTimeout(() => {
        openingThreadId.value = undefined
        activeThreadId.value = id
        messages.value = transcripts[id]!
        done()
      }, delay),
    )
  },
  switchTo(id: string): void {
    activeThreadId.value = id
    messages.value = transcripts[id]!
  },
  /* A run still going, picked up after the open: an empty answer that streams in from its
     start, the way `useChatThreads` reattaches to it. */
  reattach(chunks = 30): Promise<void> {
    const id = `${activeThreadId.value}-live`
    messages.value = [...messages.value, { id, role: 'assistant', content: '', createdAt: now, isStreaming: true, status: 'streaming' } as never]
    return new Promise((done) => {
      let sent = 0
      const timer = setInterval(() => {
        sent += 1
        const finished = sent >= chunks
        messages.value = messages.value.map((m) =>
          m.id === id ? { ...m, content: `${m.content}${PARAGRAPH} `, isStreaming: !finished, status: finished ? 'done' : 'streaming' } : m,
        )
        if (finished) {
          clearInterval(timer)
          done()
        }
      }, 30)
    })
  },
  showPage: () => (view.value = 'projects'),
  showChat: () => (view.value = 'chat'),
}
