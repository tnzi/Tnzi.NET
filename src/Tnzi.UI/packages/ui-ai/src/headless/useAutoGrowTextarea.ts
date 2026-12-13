import { watch, nextTick, onMounted, toValue, type MaybeRefOrGetter, type Ref } from 'vue'

/**
 * useAutoGrowTextarea - grow a textarea with its content up to a max height,
 * then scroll. JS-driven (works in every browser, unlike `field-sizing`).
 *
 * `maxHeight` may be a ref or getter, for a ceiling known only once the
 * textarea is on the page (a number of lines at its own line height).
 *
 * Returns `resize`, for a caller that changes what the height is measured
 * from without changing the text (its `rows`, its font size).
 */
export function useAutoGrowTextarea(
  elRef: Ref<HTMLTextAreaElement | null>,
  text: Ref<string>,
  maxHeight: MaybeRefOrGetter<number> = 200,
): () => void {
  function resize(): void {
    const el = elRef.value
    if (!el) return
    const ceiling = toValue(maxHeight)
    el.style.height = 'auto'
    // `scrollHeight` is the padding box. A bordered `border-box` field needs
    // its borders on top (or it scrolls by 2px); a `content-box` one needs its
    // padding taken off (or it grows by the padding on every resize).
    const next = Math.min(el.scrollHeight + boxAdjustment(el), ceiling)
    el.style.height = `${next}px`
    el.style.overflowY = el.scrollHeight + boxAdjustment(el) > ceiling ? 'auto' : 'hidden'
  }

  watch(text, () => void nextTick(resize), { flush: 'post' })
  watch(elRef, () => void nextTick(resize), { flush: 'post' })
  onMounted(resize)
  return resize
}

function boxAdjustment(el: HTMLElement): number {
  const style = getComputedStyle(el)
  const px = (value: string): number => Number.parseFloat(value) || 0
  if (style.boxSizing === 'border-box') return px(style.borderTopWidth) + px(style.borderBottomWidth)
  return -(px(style.paddingTop) + px(style.paddingBottom))
}
