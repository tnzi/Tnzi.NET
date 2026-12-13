/**
 * The page of `buttonBusy.browser.test.ts`, on the built `@tnzi/ui-ai/controls`: a
 * `TButton` with a label only and one with an icon, side by side with a marker after
 * them, each made busy by `window.__setBusy(true | false)`.
 */
import { createApp, h, ref } from 'vue'
import { disableRemoteIcons, TButton } from '../../../dist/controls.js'

disableRemoteIcons()

const busy = ref(false)
;(window as unknown as { __setBusy: (value: boolean) => void }).__setBusy = (value) => {
  busy.value = value
}

createApp({
  render: () =>
    h('div', { style: 'padding: 40px; display: flex; gap: 12px; align-items: center; font-family: sans-serif' }, [
      h(TButton, { variant: 'primary', loading: busy.value, class: 'plain' }, () => 'Save changes'),
      h(TButton, { icon: 'lucide:send', loading: busy.value, class: 'with-icon' }, () => 'Send'),
      h('span', { class: 'marker' }, 'after'),
    ]),
}).mount('#app')
