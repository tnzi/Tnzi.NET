/**
 * The page of `messages.browser.test.ts`: the built shell with one conversation page whose
 * `TMobileMessages` starts empty. `window.messages` loads a conversation (40 turns, as a page
 * opening one does), adds a turn, and reaches the component's `reveal` / `suspend` / `resume`.
 */
import { createApp, defineComponent, h, nextTick, ref } from 'vue'
import { createTnziMobile, TMobileApp, TMobileMessages, TMobilePage, TMobileView, type MobileRoute } from '../../../dist/index.js'

const turns = ref<number[]>([])
/** Lines streamed into the newest turn (a reply growing in place). */
const streamed = ref<string[]>([])
const messages = ref<{ reveal: (t: string) => boolean; suspend: () => void; resume: (o?: { scroll?: boolean }) => void; mode: string; atEnd: boolean; distanceFromEnd: number } | null>(null)

const ConversationPage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Conversation', messages: true }, () => [
      h(TMobileMessages, { ref: messages, latestButton: true }, () =>
        turns.value.map((n, i) =>
          h('div', { key: n, 'data-turn': String(n), class: 'turn', style: 'min-height:120px;margin:8px 16px;background:#eef;border-radius:12px' }, [
            `Turn ${n}`,
            // The newest turn's reply, wrapped in layers of the page's own, as a streaming reply grows.
            i === turns.value.length - 1
              ? h('div', { class: 'reply' }, h('div', { class: 'reply-body' }, streamed.value.map((line, j) => h('p', { key: j, style: 'margin:0;line-height:24px' }, line))))
              : null,
          ]),
        ),
      ),
    ]),
})

const routes: MobileRoute[] = [{ path: '/', component: ConversationPage, root: true }]

createApp(
  defineComponent({
    setup: () => () => h(TMobileApp, { active: true, theme: 'ios' }, () => [h(TMobileView, { routes, router: false, url: '/' })]),
  }),
)
  .use(createTnziMobile({ registerAdapters: false, appUpdate: false }))
  .mount('#app')

;(window as unknown as { messages: unknown }).messages = {
  async load(count: number) {
    turns.value = Array.from({ length: count }, (_, i) => i + 1)
    await nextTick()
  },
  async add() {
    turns.value = [...turns.value, turns.value.length + 1]
    await nextTick()
  },
  /** Stream `count` more lines into the newest turn, one per frame. */
  async stream(count: number) {
    for (let i = 0; i < count; i++) {
      streamed.value = [...streamed.value, `line ${streamed.value.length + 1}`]
      await new Promise((done) => requestAnimationFrame(() => done(undefined)))
    }
  },
  /** Stream one more line into the newest turn without waiting a frame. */
  async growNow() {
    streamed.value = [...streamed.value, `line ${streamed.value.length + 1}`]
    await nextTick()
  },
  reveal: (turn: number) => messages.value!.reveal(`[data-turn="${turn}"]`),
  suspend: () => messages.value!.suspend(),
  resume: () => messages.value!.resume(),
  mode: () => messages.value!.mode,
  atEnd: () => messages.value!.atEnd,
  distance: () => messages.value!.distanceFromEnd,
}
