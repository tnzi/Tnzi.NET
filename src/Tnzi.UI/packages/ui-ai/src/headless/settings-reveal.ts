import { inject, onBeforeUnmount, onMounted, ref, watch, type InjectionKey, type Ref } from 'vue'

/**
 * Bringing one setting into view inside a settings dialog: wait for its row to
 * render (its section may still be loading), open the folding groups around
 * it, scroll it to the middle, mark it for a few seconds and move focus to it,
 * unless the person did something meanwhile.
 *
 * A row is found by `data-setting-anchor` (`TSettingRow` / `TSettingGroup`
 * `anchor`). Folding groups learn they must open two ways: by anchor, through
 * `SETTINGS_REVEAL_KEY` before the row exists (a closed `TCollapsible` has not
 * rendered its content), and by `SETTINGS_REVEAL_EVENT`, dispatched on the row
 * and bubbling up through the groups that hold it.
 */

export const SETTINGS_ANCHOR_ATTR = 'data-setting-anchor'
/** On the revealed row while it is marked. */
export const SETTINGS_REVEALED_ATTR = 'data-setting-revealed'
/** Dispatched on the row found, bubbling: a folding group around it opens. */
export const SETTINGS_REVEAL_EVENT = 'tnzi-setting-reveal'

export interface SettingsRevealContext {
  /** Anchors of the folding groups to open now. */
  readonly openGroups: Ref<readonly string[]>
}

export const SETTINGS_REVEAL_KEY: InjectionKey<SettingsRevealContext> = Symbol('tnzi-settings-reveal')

/**
 * For a folding group: calls `open` when a reveal asks for its `anchor`, or
 * when a row inside it is revealed (the event from below).
 */
export function useSettingsRevealOpen(
  element: Ref<HTMLElement | null>,
  anchor: () => string | undefined,
  open: () => void,
): void {
  const context = inject(SETTINGS_REVEAL_KEY, null)
  if (context) {
    watch(
      () => context.openGroups.value,
      (groups) => {
        const id = anchor()
        if (id && groups.includes(id)) open()
      },
      { immediate: true },
    )
  }
  const onReveal = (): void => open()
  onMounted(() => element.value?.addEventListener(SETTINGS_REVEAL_EVENT, onReveal))
  onBeforeUnmount(() => element.value?.removeEventListener(SETTINGS_REVEAL_EVENT, onReveal))
}

export interface RevealSettingOptions {
  /** Longest wait for the row to render, in ms. Default 5000. */
  timeout?: number
  /** How long the row stays marked, in ms. Default 3000. */
  highlightMs?: number
  /** Where key presses and pointer presses count as the person acting. Default `document`. */
  interactionTarget?: EventTarget
  /** Poll interval while waiting, in ms. Default 50. */
  interval?: number
}

export type RevealOutcome = 'revealed' | 'interrupted' | 'timeout' | 'cancelled'

export interface RevealHandle {
  readonly done: Promise<RevealOutcome>
  cancel: () => void
}

function cssEscape(value: string): string {
  return typeof CSS !== 'undefined' && typeof CSS.escape === 'function' ? CSS.escape(value) : value.replace(/["\\]/g, '\\$&')
}

/** The element anchored `anchor` inside `root`. */
export function findSettingAnchor(root: ParentNode | null | undefined, anchor: string): HTMLElement | null {
  return root?.querySelector<HTMLElement>(`[${SETTINGS_ANCHOR_ATTR}="${cssEscape(anchor)}"]`) ?? null
}

const prefersReducedMotion = (): boolean =>
  typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches

const highlightTimers = new WeakMap<HTMLElement, ReturnType<typeof setTimeout>>()

/** Marks an element as revealed for `ms` (restarting the mark if it already is). */
export function markRevealed(element: HTMLElement, ms: number): void {
  const previous = highlightTimers.get(element)
  if (previous) clearTimeout(previous)
  element.setAttribute(SETTINGS_REVEALED_ATTR, '')
  highlightTimers.set(
    element,
    setTimeout(() => {
      element.removeAttribute(SETTINGS_REVEALED_ATTR)
      highlightTimers.delete(element)
    }, ms),
  )
}

/**
 * Waits for `anchor` under `root()` and reveals it. Stops without scrolling or
 * focusing when the person presses a key or a pointer first (`interrupted`),
 * when the wait runs out (`timeout`) or on `cancel()`.
 */
export function revealSetting(root: () => ParentNode | null | undefined, anchor: string, options: RevealSettingOptions = {}): RevealHandle {
  const timeout = options.timeout ?? 5000
  const interval = options.interval ?? 50
  const target = options.interactionTarget ?? (typeof document !== 'undefined' ? document : undefined)
  let finish!: (outcome: RevealOutcome) => void
  const done = new Promise<RevealOutcome>((resolve) => (finish = resolve))
  let settled = false
  let timer: ReturnType<typeof setTimeout> | undefined
  const started = Date.now()

  const onInteraction = (): void => end('interrupted')
  function end(outcome: RevealOutcome): void {
    if (settled) return
    settled = true
    if (timer) clearTimeout(timer)
    target?.removeEventListener('keydown', onInteraction, true)
    target?.removeEventListener('pointerdown', onInteraction, true)
    finish(outcome)
  }

  function attempt(): void {
    if (settled) return
    const element = findSettingAnchor(root(), anchor)
    if (!element) {
      if (Date.now() - started >= timeout) end('timeout')
      else timer = setTimeout(attempt, interval)
      return
    }
    element.dispatchEvent(new CustomEvent(SETTINGS_REVEAL_EVENT, { bubbles: true }))
    /* A group that just opened shows the row on its next render. */
    timer = setTimeout(() => {
      if (settled) return
      element.scrollIntoView?.({ block: 'center', behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
      markRevealed(element, options.highlightMs ?? 3000)
      if (!element.hasAttribute('tabindex')) element.setAttribute('tabindex', '-1')
      element.focus({ preventScroll: true })
      end('revealed')
    }, 0)
  }

  target?.addEventListener('keydown', onInteraction, true)
  target?.addEventListener('pointerdown', onInteraction, true)
  timer = setTimeout(attempt, 0)
  return { done, cancel: () => end('cancelled') }
}

/** A reveal at a time: starting one cancels the one before. */
export function useSettingsReveal(): {
  openGroups: Ref<readonly string[]>
  start: (root: () => ParentNode | null | undefined, anchor: string, groups: readonly string[], options?: RevealSettingOptions) => Promise<RevealOutcome>
  cancel: () => void
} {
  const openGroups = ref<readonly string[]>([])
  let current: RevealHandle | null = null
  function cancel(): void {
    current?.cancel()
    current = null
  }
  async function start(root: () => ParentNode | null | undefined, anchor: string, groups: readonly string[], options?: RevealSettingOptions): Promise<RevealOutcome> {
    cancel()
    openGroups.value = [...groups]
    const handle = revealSetting(root, anchor, options)
    current = handle
    const outcome = await handle.done
    if (current === handle) current = null
    return outcome
  }
  onBeforeUnmount(cancel)
  return { openGroups, start, cancel }
}
