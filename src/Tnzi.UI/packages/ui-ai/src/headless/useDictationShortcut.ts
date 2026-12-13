/**
 * The keyboard side of dictation: one shortcut that starts and ends it, in
 * three modes, and Escape to cancel it.
 *
 * - `toggle`: a press starts dictation, the next press ends it.
 * - `hold`: dictation lasts while the shortcut is held; letting go ends it.
 * - `auto` (default): a press held longer than `holdThresholdMs` (300 ms) is a
 *   hold, a shorter one a toggle.
 *
 * Key auto-repeat never restarts anything: only the first keydown of a press
 * counts. The window losing focus or the page going hidden ends a hold (the
 * key-up would never arrive). While dictation is under way (`isBusy`), Escape
 * calls `cancel` and is consumed: `preventDefault` and
 * `stopImmediatePropagation` on a capture listener of the window, so a page's
 * own Escape (stopping a running turn, closing a dialog) does not also act on it.
 *
 * Several composers can be mounted at once; the shortcut belongs to the one
 * that enabled it last.
 */
import { getCurrentScope, onScopeDispose, readonly, ref, toValue, type MaybeRefOrGetter, type Ref } from 'vue'
import { isImeComposing } from '@tnzi/core/utils'
import { isMacPlatform, matchesHotkey, parseHotkey, type Hotkey } from './hotkey'

export type DictationMode = 'auto' | 'toggle' | 'hold'

/**
 * The default shortcut, Ctrl+Shift+Space on every platform: clear of the
 * browsers' own and of the input methods' (Ctrl+Space and Cmd+Space switch
 * input sources, Ctrl+Cmd+Space opens the Mac's character viewer).
 */
export const DEFAULT_DICTATION_SHORTCUT: Hotkey = Object.freeze(['ctrl', 'shift', 'space'])

/** How long a press must be held, in `auto` mode, to count as a hold. */
export const DICTATION_HOLD_THRESHOLD_MS = 300

/** Whether a key-up lets go of the shortcut: its key or one of its modifiers. */
function releasesHotkey(event: KeyboardEvent, keys: Hotkey, mac: boolean): boolean {
  const parsed = parseHotkey(keys, mac)
  if (!parsed) return false
  const { modifiers, key } = parsed
  switch (event.key) {
    case 'Control':
      return modifiers.ctrl
    case 'Shift':
      return modifiers.shift
    case 'Alt':
      return modifiers.alt
    case 'Meta':
    case 'OS':
      return modifiers.meta
    default:
      break
  }
  /* Chrome sends key events without a `key` for autofill and password-manager picks. */
  if (typeof event.key !== 'string') return false
  const pressed = event.key.toLowerCase()
  if (key === 'space') return event.code === 'Space' || pressed === ' '
  if (pressed === key) return true
  return key.length === 1 && /^[a-z0-9]$/.test(key) && (event.code ?? '').toLowerCase() === (/[0-9]/.test(key) ? `digit${key}` : `key${key}`)
}

/** The `aria-keyshortcuts` value of a hotkey (`Control+Shift+Space`), or undefined when it names no key. */
export function ariaKeyShortcut(keys: Hotkey, mac = isMacPlatform()): string | undefined {
  const parsed = parseHotkey(keys, mac)
  if (!parsed) return undefined
  const parts: string[] = []
  if (parsed.modifiers.ctrl) parts.push('Control')
  if (parsed.modifiers.alt) parts.push('Alt')
  if (parsed.modifiers.shift) parts.push('Shift')
  if (parsed.modifiers.meta) parts.push('Meta')
  const key = parsed.key
  parts.push(key === 'space' ? 'Space' : key.length === 1 ? key.toUpperCase() : key[0]!.toUpperCase() + key.slice(1))
  return parts.join('+')
}

export interface UseDictationShortcutOptions {
  /**
   * The shortcut as hotkey tokens (`['ctrl', 'shift', 'space']`, the same
   * vocabulary as the command palette's: `mod` is Cmd on a Mac and Ctrl
   * elsewhere), or false / null for none. Escape still cancels.
   */
  shortcut: MaybeRefOrGetter<Hotkey | false | null | undefined>
  /** Default `auto`. */
  mode?: MaybeRefOrGetter<DictationMode | null | undefined>
  /** Whether the shortcut may start dictation now (speech input on and available). */
  enabled: MaybeRefOrGetter<boolean>
  /** Dictation is listening. */
  isListening: () => boolean
  /** Dictation is under way: listening, or its last words still on their way. Escape cancels then. */
  isBusy: () => boolean
  start: () => void
  stop: () => void
  cancel: () => void
  /** Default 300 ms. */
  holdThresholdMs?: number
  /** Clock, for tests. Default `Date.now`. */
  now?: () => number
}

export interface UseDictationShortcutReturn {
  /** The shortcut is held down as a hold (hold mode, or auto past the threshold). Silence auto-stop pauses then. */
  isHolding: Readonly<Ref<boolean>>
}

/** Instances that have the shortcut, in the order they got it; the last one answers it. */
const owners: symbol[] = []

export function useDictationShortcut(options: UseDictationShortcutOptions): UseDictationShortcutReturn {
  const me = Symbol('dictation-shortcut')
  const now = options.now ?? Date.now
  const threshold = options.holdThresholdMs ?? DICTATION_HOLD_THRESHOLD_MS
  const isHolding = ref(false)
  const mac = isMacPlatform()
  const keys = (): Hotkey | null => toValue(options.shortcut) || null

  /** The shortcut is down (between its first keydown and its release). */
  let down = false
  /** This press started the dictation (so letting go may end it). */
  let pressStarted = false
  let pressAt = 0
  let holdTimer: ReturnType<typeof setTimeout> | undefined

  const mode = (): DictationMode => toValue(options.mode) ?? 'auto'
  const ownsShortcut = (): boolean => owners[owners.length - 1] === me

  function clearHoldTimer(): void {
    if (holdTimer !== undefined) clearTimeout(holdTimer)
    holdTimer = undefined
  }

  function press(): void {
    down = true
    if (options.isListening()) {
      // A press during dictation ends it, whichever way it was started.
      pressStarted = false
      options.stop()
      return
    }
    if (options.isBusy()) return
    options.start()
    if (!options.isListening()) return
    pressStarted = true
    pressAt = now()
    if (mode() === 'hold') {
      isHolding.value = true
    } else if (mode() === 'auto') {
      holdTimer = setTimeout(() => {
        holdTimer = undefined
        if (down && pressStarted) isHolding.value = true
      }, threshold)
    }
  }

  function release(): void {
    if (!down) return
    down = false
    clearHoldTimer()
    const heldFor = now() - pressAt
    const wasHold = mode() === 'hold' || (mode() === 'auto' && heldFor > threshold)
    if (pressStarted && wasHold && options.isListening()) options.stop()
    pressStarted = false
    isHolding.value = false
  }

  function onKeydown(event: KeyboardEvent): void {
    if (!ownsShortcut()) return
    if (event.key === 'Escape' && options.isBusy() && !isImeComposing(event)) {
      event.preventDefault()
      event.stopImmediatePropagation()
      down = false
      pressStarted = false
      clearHoldTimer()
      isHolding.value = false
      options.cancel()
      return
    }
    const shortcut = keys()
    if (!shortcut || !matchesHotkey(event, shortcut, mac)) return
    if (!toValue(options.enabled) && !options.isBusy()) return
    event.preventDefault()
    if (event.repeat || down) return
    press()
  }

  function onKeyup(event: KeyboardEvent): void {
    const shortcut = keys()
    if (!down || !shortcut || !releasesHotkey(event, shortcut, mac)) return
    release()
  }

  function onVisibility(): void {
    if (document.visibilityState === 'hidden') release()
  }

  const target = typeof window === 'undefined' ? null : window
  if (target) {
    target.addEventListener('keydown', onKeydown, true)
    target.addEventListener('keyup', onKeyup, true)
    target.addEventListener('blur', release)
    document.addEventListener('visibilitychange', onVisibility)
    owners.push(me)
  }

  function dispose(): void {
    clearHoldTimer()
    if (!target) return
    target.removeEventListener('keydown', onKeydown, true)
    target.removeEventListener('keyup', onKeyup, true)
    target.removeEventListener('blur', release)
    document.removeEventListener('visibilitychange', onVisibility)
    const index = owners.indexOf(me)
    if (index >= 0) owners.splice(index, 1)
  }

  if (getCurrentScope()) onScopeDispose(dispose)

  return { isHolding: readonly(isHolding) }
}
