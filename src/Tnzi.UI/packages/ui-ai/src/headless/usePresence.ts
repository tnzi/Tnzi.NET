/**
 * `usePresence` - whether a person is at this page right now.
 *
 * A page that is merely open is not watched: a tab left visible on a desk keeps
 * `visibilityState === 'visible'` for hours. Presence therefore takes three
 * things at once:
 *
 * - the page is visible (`document.visibilityState === 'visible'`);
 * - its window has focus (`document.hasFocus()`, kept current by `focus` / `blur`);
 * - the latest trusted input (pointer, wheel or keyboard; `event.isTrusted`) is
 *   no older than `idleMs` (default {@link PRESENCE_IDLE_MS}, three minutes).
 *
 * Whatever cannot be told counts as absent: no `document`, no
 * `visibilityState`, no focus information, no input since the page loaded.
 * Events a script dispatches (`isTrusted === false`) are not input. Pointer
 * moves count only while the window has focus, since a cursor passing over a
 * background window says nothing about this page; presses, wheel turns and
 * keys count always. Input inside an iframe of another origin is not seen.
 *
 * Every caller shares one set of listeners, installed on the first and removed
 * with the last. The shared input time moves at most once a second, so a busy
 * pointer does not wake every caller on each move; `present` turns false at
 * most a second early because of it, never late.
 */
import { computed, getCurrentScope, onScopeDispose, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue'

/** How long after the latest trusted input a person still counts as present (ms). */
export const PRESENCE_IDLE_MS = 180_000

/** The shared input time follows the raw one at most this often (ms). */
const INPUT_TIME_STEP_MS = 1000

export interface UsePresenceOptions {
  /** Idle time after which a visible, focused page no longer counts as watched (ms). Default {@link PRESENCE_IDLE_MS}. */
  idleMs?: MaybeRefOrGetter<number>
}

export interface UsePresenceReturn {
  /** Visible, focused and touched within `idleMs`. */
  present: Readonly<Ref<boolean>>
  /** `Date.now()` of the latest trusted input, to the second; `null` before any. */
  lastInputAt: Readonly<Ref<number | null>>
  /**
   * Runs `callback` now when present, otherwise once when presence next
   * begins. Returns a function that drops it if it has not run yet. Pending
   * callbacks are dropped when this presence is disposed.
   */
  whenPresent(callback: () => void): () => void
  /** Stops this caller; the shared listeners go when the last caller stops. Called by the scope when there is one. */
  dispose(): void
}

interface SharedPresence {
  visible: Ref<boolean>
  focused: Ref<boolean>
  lastInputAt: Ref<number | null>
  /** Pushes the newest raw input time into `lastInputAt`. */
  catchUp(): void
}

let shared: SharedPresence | null = null
let users = 0
let uninstall: (() => void) | null = null

function readVisible(): boolean {
  return typeof document !== 'undefined' && document.visibilityState === 'visible'
}

function readFocused(): boolean {
  return typeof document !== 'undefined' && typeof document.hasFocus === 'function' && document.hasFocus()
}

function acquire(): SharedPresence {
  users += 1
  if (shared) return shared

  const visible = ref(readVisible())
  const focused = ref(readFocused())
  const lastInputAt = ref<number | null>(null)
  let rawLastInput: number | null = null

  const catchUp = (): void => {
    if (rawLastInput !== null && (lastInputAt.value === null || rawLastInput > lastInputAt.value)) {
      lastInputAt.value = rawLastInput
    }
  }
  shared = { visible, focused, lastInputAt, catchUp }

  if (typeof document === 'undefined') return shared

  const record = (event: Event): void => {
    if (!event.isTrusted) return
    const now = Date.now()
    rawLastInput = now
    if (lastInputAt.value === null || now - lastInputAt.value >= INPUT_TIME_STEP_MS) lastInputAt.value = now
  }
  const recordMove = (event: Event): void => {
    if (focused.value) record(event)
  }
  const onVisibility = (): void => {
    visible.value = readVisible()
  }
  // `blur` also fires when focus moves into an iframe of this page, where
  // `hasFocus()` stays true; read it once the move has settled.
  let blurCheck: ReturnType<typeof setTimeout> | undefined
  const onFocus = (): void => {
    focused.value = true
  }
  const onBlur = (): void => {
    focused.value = false
    if (blurCheck) clearTimeout(blurCheck)
    blurCheck = setTimeout(() => {
      blurCheck = undefined
      focused.value = readFocused()
    }, 0)
  }

  const capture = { capture: true, passive: true } as const
  const inputEvents = ['pointerdown', 'wheel', 'keydown'] as const
  for (const type of inputEvents) document.addEventListener(type, record, capture)
  document.addEventListener('pointermove', recordMove, capture)
  document.addEventListener('visibilitychange', onVisibility)
  const win = typeof window !== 'undefined' ? window : undefined
  win?.addEventListener('focus', onFocus)
  win?.addEventListener('blur', onBlur)

  uninstall = () => {
    for (const type of inputEvents) document.removeEventListener(type, record, capture)
    document.removeEventListener('pointermove', recordMove, capture)
    document.removeEventListener('visibilitychange', onVisibility)
    win?.removeEventListener('focus', onFocus)
    win?.removeEventListener('blur', onBlur)
    if (blurCheck) clearTimeout(blurCheck)
  }
  return shared
}

function release(): void {
  users -= 1
  if (users > 0) return
  users = 0
  uninstall?.()
  uninstall = null
  shared = null
}

export function usePresence(options: UsePresenceOptions = {}): UsePresenceReturn {
  const state = acquire()
  const idleMs = (): number => {
    const value = toValue(options.idleMs)
    return typeof value === 'number' && Number.isFinite(value) && value >= 0 ? value : PRESENCE_IDLE_MS
  }

  const recent = ref(false)
  let expiry: ReturnType<typeof setTimeout> | undefined
  const clearExpiry = (): void => {
    if (expiry) clearTimeout(expiry)
    expiry = undefined
  }
  const evaluate = (): void => {
    clearExpiry()
    const last = state.lastInputAt.value
    const remaining = last === null ? 0 : last + idleMs() - Date.now()
    recent.value = remaining > 0
    if (remaining > 0) {
      expiry = setTimeout(() => {
        expiry = undefined
        // Input within the last second has not reached `lastInputAt` yet.
        state.catchUp()
        evaluate()
      }, remaining)
    }
  }
  const stopWatch = watch([state.lastInputAt, idleMs], evaluate, { immediate: true, flush: 'sync' })

  const present = computed(() => state.visible.value && state.focused.value && recent.value)

  const pending = new Set<() => void>()
  const stopPending = watch(
    present,
    (isPresent) => {
      if (!isPresent || pending.size === 0) return
      const due = [...pending]
      pending.clear()
      for (const callback of due) {
        // One failing callback must not keep the others from running; its error still surfaces.
        try {
          callback()
        } catch (error) {
          queueMicrotask(() => {
            throw error
          })
        }
      }
    },
    { flush: 'sync' },
  )

  const whenPresent = (callback: () => void): (() => void) => {
    if (present.value) {
      callback()
      return () => {}
    }
    const entry = (): void => callback()
    pending.add(entry)
    return () => {
      pending.delete(entry)
    }
  }

  let disposed = false
  const dispose = (): void => {
    if (disposed) return
    disposed = true
    stopWatch()
    stopPending()
    clearExpiry()
    pending.clear()
    release()
  }
  if (getCurrentScope()) onScopeDispose(dispose)

  return {
    present,
    lastInputAt: computed(() => state.lastInputAt.value),
    whenPresent,
    dispose,
  }
}
