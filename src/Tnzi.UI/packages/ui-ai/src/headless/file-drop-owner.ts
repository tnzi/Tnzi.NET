import { getCurrentScope, onScopeDispose, readonly, ref, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue'

/**
 * One owner per file drop.
 *
 * A page can hold several places that take dropped files, one inside another:
 * a whole-window upload area around a chat whose composer takes attachments, a
 * file tree beside a terminal. With each place listening for `drop` itself, a
 * file dropped on the composer bubbles on to the enclosing area and is attached
 * twice, and both places show their "drop here" state at once.
 *
 * So drop zones register here instead of listening themselves. One set of
 * listeners on `window` decides, for every file drag, which zone owns it: the
 * **innermost registered zone on the event's composed path** (the elements the
 * event passes through, innermost first, through open shadow roots). Only that
 * zone is shown as "over" and only that zone gets the files. An enclosing zone
 * never sees a drop an inner zone took. Nesting is the DOM's: content teleported
 * out of a zone's element (a popover moved to `body`) is not inside that zone.
 *
 * - Only drags that carry files count (`dataTransfer.types` has `Files`). A
 *   dragged text selection, link or in-page element is left entirely alone.
 * - A disabled zone (`enabled` returns false) is skipped as though it were not
 *   registered, so a zone around it can take the drop.
 * - A file dragged over no zone shows the "no drop" cursor, and a drop there is
 *   cancelled: without that, the browser would open the file in place of the
 *   app. This only applies while at least one zone is registered.
 * - A drop that a listener nearer the target already handled (it called
 *   `preventDefault` on the `drop`) is not handled again.
 * - Moving between a zone's children does not flicker: the owner is worked out
 *   from each `dragenter` / `dragover`, never from `dragleave`, and the drag
 *   counts as gone only when every entered element has been left (the pointer
 *   left the window, or Escape cancelled), on a drop, or when `dragover` stops
 *   arriving for {@link FILE_DRAG_IDLE_MS}.
 */

/** Without a `dragover` for this long, a file drag is taken to have ended (a browser that missed a `dragleave`). */
export const FILE_DRAG_IDLE_MS = 500

export interface FileDropZoneOptions {
  /** The files dropped on this zone (never empty). Called only for the zone that owns the drop. */
  onFiles: (files: File[], event: DragEvent) => void
  /** Whether the zone takes files now, read on every drag event. A disabled zone is skipped. Default: enabled. */
  enabled?: () => boolean
  /** Called when a file drag starts or stops being over this zone (and owned by it). */
  onOverChange?: (over: boolean) => void
}

interface Zone {
  readonly element: Element
  readonly options: FileDropZoneOptions
}

/* Newest first, so of two zones on the same element the later one owns it. */
let zones: readonly Zone[] = []
let owner: Zone | null = null
let depth = 0
let idleTimer: ReturnType<typeof setTimeout> | null = null
let listening = false

/** Whether a drag carries files (and not only text, a link or a page element). */
export function isFileDrag(event: DragEvent): boolean {
  const types = event.dataTransfer?.types
  if (!types) return false
  return Array.from(types).includes('Files')
}

function isEnabled(zone: Zone): boolean {
  return zone.options.enabled?.() ?? true
}

function pathOf(event: Event): readonly EventTarget[] {
  const path = typeof event.composedPath === 'function' ? event.composedPath() : []
  if (path.length > 0) return path
  // An event dispatched where the path is not available: walk up from the target.
  const chain: EventTarget[] = []
  for (let node = event.target as Node | null; node; node = node.parentNode) chain.push(node)
  return chain
}

/**
 * The zone that owns a drag event: the innermost enabled registered zone on
 * the event's composed path, or null when it is over none.
 */
function ownerOf(event: Event): Zone | null {
  for (const target of pathOf(event)) {
    const zone = zones.find((z) => z.element === target && isEnabled(z))
    if (zone) return zone
  }
  return null
}

function setOwner(next: Zone | null): void {
  if (next === owner) return
  const previous = owner
  owner = next
  previous?.options.onOverChange?.(false)
  next?.options.onOverChange?.(true)
}

function stopIdleTimer(): void {
  if (idleTimer !== null) clearTimeout(idleTimer)
  idleTimer = null
}

function endDrag(): void {
  depth = 0
  stopIdleTimer()
  setOwner(null)
}

function restartIdleTimer(): void {
  stopIdleTimer()
  idleTimer = setTimeout(endDrag, FILE_DRAG_IDLE_MS)
}

/** `dragenter` / `dragover`: claim the drag for the zone under it, or refuse it over no zone. */
function onDragOver(event: DragEvent): void {
  if (!isFileDrag(event)) return
  if (event.type === 'dragenter') depth += 1
  const next = ownerOf(event)
  setOwner(next)
  restartIdleTimer()
  // Cancelling dragover is what makes an element a drop target; over no zone
  // the effect `none` refuses the drop, so the browser does not open the file.
  event.preventDefault()
  if (event.dataTransfer) event.dataTransfer.dropEffect = next ? 'copy' : 'none'
}

function onDragLeave(event: DragEvent): void {
  if (!isFileDrag(event)) return
  depth = Math.max(0, depth - 1)
  if (depth === 0) endDrag()
}

/** Capture phase: the drag is over whoever handles the drop (and even if an inner listener stops it). */
function onDropCapture(event: DragEvent): void {
  if (!isFileDrag(event)) return
  endDrag()
}

/** Bubble phase: hand the files to the owning zone, unless a nearer listener took the drop. */
function onDropBubble(event: DragEvent): void {
  if (!isFileDrag(event) || event.defaultPrevented) return
  event.preventDefault()
  const zone = ownerOf(event)
  const files = Array.from(event.dataTransfer?.files ?? [])
  if (zone && files.length > 0) zone.options.onFiles(files, event)
}

function listen(): void {
  if (listening || typeof window === 'undefined') return
  listening = true
  window.addEventListener('dragenter', onDragOver, true)
  window.addEventListener('dragover', onDragOver, true)
  window.addEventListener('dragleave', onDragLeave, true)
  window.addEventListener('drop', onDropCapture, true)
  window.addEventListener('drop', onDropBubble)
}

function unlisten(): void {
  if (!listening) return
  listening = false
  window.removeEventListener('dragenter', onDragOver, true)
  window.removeEventListener('dragover', onDragOver, true)
  window.removeEventListener('dragleave', onDragLeave, true)
  window.removeEventListener('drop', onDropCapture, true)
  window.removeEventListener('drop', onDropBubble)
  endDrag()
}

/**
 * Registers `element` as a place that takes dropped files. Returns the
 * function that unregisters it (idempotent); a zone that owned the drag at
 * that moment is told it is no longer over.
 */
export function registerFileDropZone(element: Element, options: FileDropZoneOptions): () => void {
  const zone: Zone = { element, options }
  zones = [zone, ...zones]
  listen()
  let registered = true
  return () => {
    if (!registered) return
    registered = false
    zones = zones.filter((z) => z !== zone)
    if (owner === zone) setOwner(null)
    if (zones.length === 0) unlisten()
  }
}

export interface UseFileDropZoneReturn {
  /** Whether a file drag is over this zone and owned by it (no zone inside it is nearer). */
  isOver: Readonly<Ref<boolean>>
}

/**
 * {@link registerFileDropZone} for a component: the zone follows `target` as
 * it mounts, changes and unmounts, and is unregistered with the calling scope.
 */
export function useFileDropZone(
  target: MaybeRefOrGetter<Element | null | undefined>,
  options: FileDropZoneOptions,
): UseFileDropZoneReturn {
  const isOver = ref(false)
  let unregister: (() => void) | null = null

  function release(): void {
    unregister?.()
    unregister = null
    isOver.value = false
  }

  const stop = watch(
    () => toValue(target),
    (element) => {
      release()
      if (!element) return
      unregister = registerFileDropZone(element, {
        onFiles: (files, event) => options.onFiles(files, event),
        enabled: () => options.enabled?.() ?? true,
        onOverChange: (over) => {
          isOver.value = over
          options.onOverChange?.(over)
        },
      })
    },
    // Sync: the zone is registered the moment a template ref is filled, so a
    // drag that arrives right after mount already finds it.
    { immediate: true, flush: 'sync' },
  )

  if (getCurrentScope()) {
    onScopeDispose(() => {
      stop()
      release()
    })
  }

  return { isOver: readonly(isOver) }
}
