/**
 * A shell's top bar that scrolls away above a main content page (`TChatApp` with a
 * `TContentPage` in its view area).
 *
 * The page claims its root element (`ContentPageShell.claim`). While a claimed page is on
 * screen and its nearest scroller is one of the shell's view areas, the shell lays its top bar
 * over the top of that scroller (the scroller keeps the bar's height as padding, so nothing
 * moves) and this module moves the bar with the scroll:
 *
 * - `scroll` (desktop): the bar goes with the content, as if it were the first line of the page.
 *   Past the bar's height it is gone and the page's sticky toolbar row is at the very top;
 *   back at the top it is where it always was.
 * - `reveal` (phone): the same on the way down, and any scroll up brings the bar back over the
 *   top, pushing the stuck toolbar down under it, so the menu button and the bar's actions are
 *   one flick away. A bar left half shown settles to shown or hidden when scrolling ends.
 *
 * Moving focus into the bar (Tab) shows it whole in either mode.
 *
 * How much of the bar shows (`revealed`, 0..bar height) is written as CSS properties, never as
 * reactive state, so a scroll does not re-render anything: `--t-chat-app-topbar-shift` (how far
 * the bar is moved up) and `--t-chat-app-topbar-gutter` (the scroller's scrollbar width, which
 * the bar keeps clear of) on the shell element; `--t-content-page-stick-offset` on the page,
 * added to its head's sticky `top`. A sticky element sticks inside the scroller's padding, which
 * here is the bar's height, so the offset is `revealed - height`: 0 with the whole bar showing,
 * minus the bar's height once it is gone (the toolbar row at the very top). While settling, `--t-chat-app-topbar-transition`
 * and `--t-content-page-inset-transition` hold the fast duration, unless the reader asked for
 * reduced motion.
 *
 * Imports only `vue`.
 */
import { onScopeDispose, ref, shallowRef, watch, type Ref } from 'vue'
import type { ContentPageShell } from './content-page'

export type TopbarScrollMode = 'scroll' | 'reveal'

/** How much of the bar shows after the scroller moved from `previous` to `scrollTop`. */
export function nextTopbarReveal(input: {
  mode: TopbarScrollMode
  height: number
  scrollTop: number
  previous: number
  revealed: number
}): number {
  const { mode, height, scrollTop, previous, revealed } = input
  // Where the bar would be if it were the page's first line: never less than that.
  const natural = Math.max(0, height - scrollTop)
  if (mode === 'scroll') return natural
  const moved = revealed - (scrollTop - previous)
  return Math.min(height, Math.max(natural, moved))
}

/** Where a bar left partly shown settles when scrolling ends (`reveal` mode). */
export function settleTopbarReveal(height: number, scrollTop: number, revealed: number): number {
  if (revealed <= 0 || revealed >= height || scrollTop < height) return revealed
  return revealed >= height / 2 ? height : 0
}

/** Whether `el`'s nearest scrolling ancestor is `scroller`. */
export function scrollsIn(el: HTMLElement, scroller: HTMLElement): boolean {
  if (!scroller.contains(el) || el === scroller) return false
  for (let node = el.parentElement; node && node !== scroller; node = node.parentElement) {
    const overflow = getComputedStyle(node).overflowY
    if (overflow === 'auto' || overflow === 'scroll' || overflow === 'hidden' || overflow === 'overlay') return false
  }
  return true
}

export interface TopbarScrollAwayOptions {
  /** The shell's root for the bar's properties (an ancestor of the bar and the scrollers). */
  shell: Ref<HTMLElement | null>
  topbar: Ref<HTMLElement | null>
  /** The view areas a page may scroll in. */
  scrollers: () => ReadonlyArray<HTMLElement | null>
  mode: () => TopbarScrollMode
  /** Off when the shell shows no bar. */
  enabled: () => boolean
  /** Fallback wait for the end of a scroll where `scrollend` is not fired, ms. Default 150. */
  settleDelay?: number
}

export interface TopbarScrollAway {
  /** Provide this to the pages (`provideContentPageShell`). */
  shell: ContentPageShell
  /** A page is taken over: the bar lies over its scroller. */
  active: Ref<boolean>
  /** Look again for the page on screen (after the view changed). */
  refresh: () => void
}

const SHELL_PROPS = ['--t-chat-app-topbar-shift', '--t-chat-app-topbar-gutter', '--t-chat-app-topbar-transition'] as const
const PAGE_PROPS = ['--t-content-page-stick-offset', '--t-content-page-inset-transition'] as const

export function useTopbarScrollAway(options: TopbarScrollAwayOptions): TopbarScrollAway {
  const claims = shallowRef<ReadonlySet<HTMLElement>>(new Set())
  const current = shallowRef<{ page: HTMLElement; scroller: HTMLElement } | null>(null)
  const active = ref(false)
  const settleDelay = options.settleDelay ?? 150

  let height = 0
  let previous = 0
  let revealed = 0
  let settleTimer: ReturnType<typeof setTimeout> | null = null
  let sizer: ResizeObserver | null = null

  const reducedMotion = (): boolean =>
    typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches

  function measure(): void {
    const bar = options.topbar.value
    const target = current.value
    height = bar?.offsetHeight ?? 0
    if (target) options.shell.value?.style.setProperty('--t-chat-app-topbar-gutter', `${target.scroller.offsetWidth - target.scroller.clientWidth}px`)
  }

  function paint(transition: boolean): void {
    const target = current.value
    const shell = options.shell.value
    if (!target || !shell) return
    const duration = transition && !reducedMotion() ? 'var(--tnzi-ai-duration-fast)' : '0s'
    shell.style.setProperty('--t-chat-app-topbar-transition', duration)
    target.page.style.setProperty('--t-content-page-inset-transition', duration)
    shell.style.setProperty('--t-chat-app-topbar-shift', `${height - revealed}px`)
    target.page.style.setProperty('--t-content-page-stick-offset', `${revealed - height}px`)
  }

  function scrollTopOf(el: HTMLElement): number {
    return Math.min(Math.max(0, el.scrollTop), Math.max(0, el.scrollHeight - el.clientHeight))
  }

  function settle(): void {
    settleTimer = null
    const target = current.value
    if (!target || options.mode() !== 'reveal') return
    const next = settleTopbarReveal(height, scrollTopOf(target.scroller), revealed)
    if (next === revealed) return
    revealed = next
    paint(true)
  }

  function onScroll(): void {
    const target = current.value
    if (!target) return
    const scrollTop = scrollTopOf(target.scroller)
    revealed = nextTopbarReveal({ mode: options.mode(), height, scrollTop, previous, revealed })
    previous = scrollTop
    paint(false)
    if (settleTimer) clearTimeout(settleTimer)
    settleTimer = setTimeout(settle, settleDelay)
  }
  function onScrollEnd(): void {
    if (settleTimer) clearTimeout(settleTimer)
    settle()
  }
  function onFocusIn(): void {
    if (!current.value || revealed >= height) return
    revealed = height
    paint(true)
  }

  function detach(target: { page: HTMLElement; scroller: HTMLElement }): void {
    target.scroller.removeEventListener('scroll', onScroll)
    target.scroller.removeEventListener('scrollend', onScrollEnd)
    for (const prop of PAGE_PROPS) target.page.style.removeProperty(prop)
    const shell = options.shell.value
    if (shell) for (const prop of SHELL_PROPS) shell.style.removeProperty(prop)
    sizer?.disconnect()
    sizer = null
    if (settleTimer) clearTimeout(settleTimer)
    settleTimer = null
  }
  function attach(target: { page: HTMLElement; scroller: HTMLElement }): void {
    target.scroller.addEventListener('scroll', onScroll, { passive: true })
    target.scroller.addEventListener('scrollend', onScrollEnd, { passive: true })
    measure()
    previous = scrollTopOf(target.scroller)
    revealed = options.mode() === 'reveal' ? height : Math.max(0, height - previous)
    paint(false)
    if (typeof ResizeObserver !== 'undefined') {
      sizer = new ResizeObserver(() => {
        measure()
        onScroll()
      })
      if (options.topbar.value) sizer.observe(options.topbar.value)
      sizer.observe(target.scroller)
    }
  }

  function refresh(): void {
    let found: { page: HTMLElement; scroller: HTMLElement } | null = null
    if (options.enabled() && options.topbar.value) {
      const scrollers = options.scrollers().filter((el): el is HTMLElement => el != null)
      for (const page of claims.value) {
        if (!page.isConnected || page.getClientRects().length === 0) continue
        const scroller = scrollers.find((el) => scrollsIn(page, el))
        if (scroller) {
          found = { page, scroller }
          break
        }
      }
    }
    const before = current.value
    if (before?.page === found?.page && before?.scroller === found?.scroller) return
    if (before) detach(before)
    current.value = found
    active.value = found != null
  }

  // Attach after the shell has re-rendered with the bar laid over the scroller, so the bar's
  // height and the scrollbar's width are read in the layout they apply to.
  watch(
    current,
    (target) => {
      if (target) attach(target)
    },
    { flush: 'post' },
  )
  watch([claims, () => options.enabled(), options.topbar], refresh, { flush: 'post' })
  watch(
    options.topbar,
    (bar, old) => {
      old?.removeEventListener('focusin', onFocusIn)
      bar?.addEventListener('focusin', onFocusIn)
    },
    { immediate: true },
  )
  watch(options.mode, () => {
    if (!current.value) return
    previous = scrollTopOf(current.value.scroller)
    revealed = Math.max(revealed, Math.max(0, height - previous))
    onScroll()
  })

  onScopeDispose(() => {
    if (current.value) detach(current.value)
    options.topbar.value?.removeEventListener('focusin', onFocusIn)
  })

  const shell: ContentPageShell = {
    claim(el) {
      claims.value = new Set([...claims.value, el])
      let released = false
      return () => {
        if (released) return
        released = true
        const next = new Set(claims.value)
        next.delete(el)
        claims.value = next
      }
    },
  }

  return { shell, active, refresh }
}
