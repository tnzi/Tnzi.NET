/**
 * `createControlsI18nPlugin`: the controls' words from the controls' own catalogue (no package
 * catalogue), switched at runtime; and `useAiI18n` reading English for the sections a partial
 * catalogue lacks.
 */
import { describe, expect, it } from 'vitest'
import { createApp, defineComponent, h, nextTick } from 'vue'
import { completeCatalogue, createControlsI18nPlugin, useAiI18n, useAiLocale } from '../../src/i18n/index'
import { useControlsText } from '../../src/components/controls/controls-text'
import { useImageViewerText } from '../../src/components/overlay/image-viewer-text'
import { controlsEn } from '../../src/locales/controls-en'
import { controlsZhCn } from '../../src/locales/controls-zh-cn'
import { en } from '../../src/locales/en'
import { zhCn } from '../../src/locales/zh-cn'

const Probe = defineComponent({
  setup() {
    const controls = useControlsText()
    const viewer = useImageViewerText()
    const t = useAiI18n()
    const locale = useAiLocale()
    return () =>
      h('p', { 'data-locale': locale.value ?? '' }, `${controls.value.retry}|${viewer.value.zoomIn}|${t.value.chat.send}|${t.value.common.cancel}`)
  },
})

function mount(plugin: ReturnType<typeof createControlsI18nPlugin>): HTMLElement {
  const el = document.createElement('div')
  document.body.appendChild(el)
  createApp(Probe).use(plugin).mount(el)
  return el
}

describe('controls catalogues', () => {
  it('are the very sections of the package catalogues', () => {
    expect(en.common).toBe(controlsEn.common)
    expect(en.imageViewer).toBe(controlsEn.imageViewer)
    expect(zhCn.common).toBe(controlsZhCn.common)
    expect(zhCn.imageViewer).toBe(controlsZhCn.imageViewer)
    expect(Object.keys(controlsZhCn.common).sort()).toEqual(Object.keys(controlsEn.common).sort())
  })
})

describe('createControlsI18nPlugin', () => {
  it('serves the matching controls catalogue, English for the rest, and switches at runtime', async () => {
    const plugin = createControlsI18nPlugin({ messages: { 'zh-CN': controlsZhCn }, locale: 'zh-Hans-CN' })
    const el = mount(plugin)
    expect(el.textContent).toBe(`${controlsZhCn.common.retry}|${controlsZhCn.imageViewer.zoomIn}|${en.chat.send}|${controlsZhCn.common.cancel}`)
    expect(el.querySelector('p')!.dataset.locale).toBe('zh-Hans-CN')
    plugin.setLocale('fr')
    await nextTick()
    // No French and no English catalogue: the controls' own English
    expect(plugin.messages.value).toBeNull()
    expect(el.textContent).toBe(`${en.common.retry}|${en.imageViewer.zoomIn}|${en.chat.send}|${en.common.cancel}`)
    plugin.setMessages('fr', { ...controlsEn, common: { ...controlsEn.common, retry: 'Réessayer' } })
    await nextTick()
    expect(el.textContent?.startsWith('Réessayer|')).toBe(true)
  })

  it('without catalogues the controls speak English', () => {
    const el = mount(createControlsI18nPlugin())
    expect(el.textContent).toBe(`${en.common.retry}|${en.imageViewer.zoomIn}|${en.chat.send}|${en.common.cancel}`)
  })
})

describe('completeCatalogue', () => {
  it('keeps a complete catalogue as it is and fills a partial one from English, once', () => {
    expect(completeCatalogue(zhCn)).toBe(zhCn)
    expect(completeCatalogue(null)).toBe(en)
    const partial = { common: controlsZhCn.common }
    const whole = completeCatalogue(partial)
    expect(whole.common).toBe(controlsZhCn.common)
    expect(whole.chat).toBe(en.chat)
    expect(completeCatalogue(partial)).toBe(whole)
  })
})
