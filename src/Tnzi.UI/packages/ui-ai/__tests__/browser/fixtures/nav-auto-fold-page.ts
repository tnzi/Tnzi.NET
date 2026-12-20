/**
 * The page of `navAutoFold.browser.test.ts`: the built `TChatApp` with eight
 * entries in its top run (the last one with a badge), a dozen recent
 * conversations and `navReorderable`. The page keeps the layout the shell
 * reports (`nav-layout-change`) as its `navLayout`, records what the shell
 * emits on `window.events`, and on the first animation frame after mounting
 * (before the first paint) records what More holds on `window.firstFrame`.
 */
import { createApp, defineComponent, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TChatApp } from '../../../dist/chat.js'

disableRemoteIcons()

const w = window as unknown as { events: unknown[]; firstFrame: string[] | null }
w.events = []
w.firstFrame = null

const labels = ['Projects', 'Files', 'Agents', 'Skills', 'Schedules', 'Knowledge', 'Usage', 'Inbox']
const mainNav = labels.map((label) => ({
  id: label.toLowerCase(),
  label,
  icon: 'lucide:folder',
  ...(label === 'Inbox' ? { badge: 4 } : {}),
}))
const now = new Date().toISOString()
const threads = Array.from({ length: 12 }, (_, i) => ({ id: `t${i}`, title: `Conversation ${i + 1}`, updatedAt: now }))
const layout = ref<Record<string, unknown> | undefined>(undefined)

createApp(
  defineComponent({
    setup: () => () =>
      h(TChatApp, {
        sidebarStorageKey: null,
        asideStorageKey: null,
        autoApplyTheme: false,
        mainNav,
        navReorderable: true,
        navLayout: layout.value,
        threads,
        activeThreadId: 't0',
        onNavLayoutChange: (next: Record<string, unknown>) => {
          w.events.push(['layout', next])
          layout.value = next
        },
        onNavReorder: (move: unknown) => w.events.push(['reorder', move]),
      }),
  }),
).mount('#app')

requestAnimationFrame(() => {
  w.firstFrame = [...document.querySelectorAll<HTMLElement>('[data-nav-group="__more"] [data-nav-item]')].map((el) => el.dataset.navItem!)
})
