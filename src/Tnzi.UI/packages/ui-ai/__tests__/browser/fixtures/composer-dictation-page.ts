/**
 * The page of `composerDictation.browser.test.ts`: the built `TThreadComposer` at the
 * bottom of the window with a `transcribe` the test drives through `window.__dictation`
 * (`fail` makes the next call reject; every call's audio size and type are recorded),
 * the sent messages in `window.__dictation.sent`, and a page-level Escape listener that
 * counts what reached it (the composer must consume Escape while dictating).
 * `?initial=<text>` starts with text in the box.
 */
import { createApp, h, ref } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TThreadComposer } from '../../../dist/components.js'

disableRemoteIcons()

interface DictationProbe {
  fail: number
  reply: string
  calls: Array<{ size: number; type: string; mimeType: string; language: string }>
  sent: string[]
  pageEscapes: number
}

const probe: DictationProbe = { fail: 0, reply: 'dictated words', calls: [], sent: [], pageEscapes: 0 }
;(window as unknown as { __dictation: DictationProbe }).__dictation = probe

document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') probe.pageEscapes += 1
})

const initial = new URLSearchParams(location.search).get('initial') ?? ''
const text = ref(initial)

async function transcribe(audio: Blob, mimeType: string, context: { language: string }): Promise<string> {
  probe.calls.push({ size: audio.size, type: audio.type, mimeType, language: context.language })
  await new Promise((done) => setTimeout(done, 150))
  if (probe.fail > 0) {
    probe.fail -= 1
    throw new Error('service unavailable')
  }
  return probe.reply
}

createApp({
  render: () =>
    h('div', { style: 'position: fixed; left: 0; right: 0; bottom: 0; padding: 0 16px 16px' }, [
      h(TThreadComposer, {
        modelValue: text.value,
        'onUpdate:modelValue': (value: string) => (text.value = value),
        onSend: (value: string) => {
          probe.sent.push(value)
          text.value = ''
        },
        transcribe,
        maxWidth: 760,
      }),
    ]),
}).mount('#app')
