/**
 * The page of `messages.browser.test.ts`: the built shell with one conversation page whose
 * `TMobileMessages` starts empty. `window.messages` loads a conversation (40 turns, as a page
 * opening one does), adds a turn, and reaches the component's `reveal` / `suspend` / `resume`.
 */
import { createApp, defineComponent, h, nextTick, ref } from 'vue'
import { createTnziMobile, TMobileApp, TMobileMessages, TMobilePage, TMobileView, type MobileRoute } from '../../../dist/index.js'

const turns = ref<number[]>([])
const messages = ref<{ reveal: (t: string) => boolean; suspend: () => void; resume: (o?: { scroll?: boolean }) => void; mode: string } | null>(null)

const ConversationPage = defineComponent({
  setup: () => () =>
    h(TMobilePage, { title: 'Conversation', messages: true }, () => [
      h(TMobileMessages, { ref: messages }, () =>
        turns.value.map((n) =>
          h('div', { key: n, 'data-turn': String(n), class: 'turn', style: 'height:120px;margin:8px 16px;background:#eef;border-radius:12px' }, `Turn ${n}`),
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
  reveal: (turn: number) => messages.value!.reveal(`[data-turn="${turn}"]`),
  suspend: () => messages.value!.suspend(),
  resume: () => messages.value!.resume(),
  mode: () => messages.value!.mode,
}
