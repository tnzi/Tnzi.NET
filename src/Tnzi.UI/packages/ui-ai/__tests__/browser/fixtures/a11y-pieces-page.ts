/**
 * The page of `a11yPieces.browser.test.ts`: file chips and clickable cards
 * with controls inside, from the built `@tnzi/ui-ai/components`. What the
 * page saw is in `window.events` (`select:<card>`, `open:<chip>`, `menu:<card>`,
 * `action:<card>`).
 */
import { createApp, defineComponent, h } from 'vue'
import { disableRemoteIcons } from '../../../dist/controls.js'
import { TButton, TCard, TFileChip, TIconButton } from '../../../dist/components.js'

disableRemoteIcons()

const events: string[] = []
;(window as unknown as { events: string[] }).events = events

const card = (name: string, extra: Record<string, unknown> = {}) =>
  h(
    TCard,
    { title: name, description: `About ${name}`, clickable: true, onSelect: () => events.push(`select:${name}`), ...extra },
    {
      extra: () => h(TIconButton, { icon: 'lucide:ellipsis', label: `More for ${name}`, onClick: () => events.push(`menu:${name}`) }),
      actions: () => h(TButton, { variant: 'secondary', onClick: () => events.push(`action:${name}`) }, () => `Share ${name}`),
      footer: () => 'Updated today',
    },
  )

createApp(
  defineComponent({
    setup: () => () =>
      h('main', { style: 'padding: 24px; display: grid; gap: 16px; max-width: 520px' }, [
        h('div', { style: 'display: flex; gap: 8px; flex-wrap: wrap' }, [
          h(TFileChip, { name: 'summary.md', bytes: 2400, clickable: true, onOpen: () => events.push('open:summary.md') }),
          h(TFileChip, { name: 'quarterly-report-final.pdf', bytes: 2_400_000, href: '/files/report.pdf' }),
          h(TFileChip, { name: 'notes.txt', bytes: 900, removable: true }),
        ]),
        card('Alpha'),
        card('Beta'),
        h(TCard, { title: 'Docs', href: '#docs', description: 'A link card' }, { extra: () => h(TIconButton, { icon: 'lucide:ellipsis', label: 'More for Docs' }) }),
        h(TCard, { title: 'Static', description: 'Not a target' }),
      ]),
  }),
).mount('#app')
