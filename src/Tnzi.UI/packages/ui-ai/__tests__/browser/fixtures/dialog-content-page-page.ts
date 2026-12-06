/**
 * The page of `dialogContentPage.browser.test.ts`: the built `TDialog`, open,
 * holding a dialog content page (`TContentPage` variant="dialog") with a
 * toolbar over a list long enough to scroll. The query picks the dialog:
 * `headless` (no title, no close button), `titled`, or `flush`.
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TButton, TContentPage, TDialog } from '../../../dist/components.js'

disableRemoteIcons()

const kind = new URLSearchParams(location.search).get('dialog') ?? 'headless'

const page = () =>
  h(
    TContentPage,
    { variant: 'dialog' },
    {
      start: () => h('span', { class: 'fixture-start' }, 'Article'),
      end: () => h(TButton, { class: 'fixture-action' }, () => 'Share'),
      default: () =>
        Array.from({ length: 40 }, (_, i) =>
          h('p', { class: 'fixture-row', style: 'margin: 0; height: 40px; border-bottom: 1px solid var(--tnzi-ai-divider)' }, `Paragraph ${i + 1}`),
        ),
    },
  )

createApp(
  defineComponent({
    setup: () => () =>
      h(
        TDialog,
        {
          modelValue: true,
          width: 640,
          height: 520,
          title: kind === 'titled' ? 'Reader' : undefined,
          closable: kind === 'titled',
          flush: kind === 'flush',
        },
        () => page(),
      ),
  }),
).mount('#app')
