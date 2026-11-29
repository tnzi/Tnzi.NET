/**
 * The page of `infoTip.browser.test.ts`: a `TInfoTip` from the built `@tnzi/ui-ai/controls`
 * beside a label, with a field after it to hold focus. Its HTML links `controls.css` alone.
 */
import { createApp, h } from 'vue'
import { disableRemoteIcons, TInfoTip } from '../../../dist/controls.js'

disableRemoteIcons()

createApp({
  render: () =>
    h('div', { style: 'padding: 160px 200px; display: flex; gap: 40px; align-items: center' }, [
      h('span', ['Sorting ', h(TInfoTip, { text: 'Sorting orders only the rows shown on this page.' })]),
      h('input', { class: 'field', 'aria-label': 'Name' }),
    ]),
}).mount('#app')
