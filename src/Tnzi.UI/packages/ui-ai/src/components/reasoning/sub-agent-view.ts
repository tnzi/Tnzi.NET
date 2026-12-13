/**
 * Which sub-agent's own view is open, shared by the places that open it (a sub-agent's step in a run, a row of
 * `TBackgroundTasks`) and the panel that shows it (`TTaskPanel`).
 *
 * A sub-agent's work is its own conversation: the prompt it was given, what it is doing, the steps it took and the
 * report it handed back. The main conversation shows it as one step of a run; opening that step shows the rest
 * beside the conversation, in a panel the product places (`TChatApp` puts it in its side panel, see
 * `subAgentAside`). Where no panel is placed (`panel` answers false), the step opens in place instead, inside its run.
 *
 * The view also carries how to stop a task (a sub-agent or a background command) of the conversation, so the panel
 * and the list offer a Stop button only where stopping works.
 *
 * Despite its name the view opens any task: a background command opens the same panel (`TTaskPanel`) as a sub-agent.
 *
 * Leaving a level (Escape, Back, a phone's back, Close) puts focus back on what opened it: the element given to `open`
 * (else the one focused then), or, when that one is gone, an element marked `data-task-opener="<id>"` (a step's row,
 * a list's row). Focus moves without scrolling, so the conversation stays where it was.
 */
import { computed, inject, nextTick, provide, ref, watch, type ComputedRef, type InjectionKey, type Ref } from 'vue'
import { isImeComposing } from '@tnzi/core/utils'
import type { ToolCallInfo } from '../../headless/useChat'
import type { TaskEntry } from '../../headless/cli-tasks'

/** Stops one task of the conversation; resolves whether the server took the request. */
export type StopTaskHandler = (taskId: string) => Promise<boolean> | boolean | void

export interface SubAgentView {
  /** The sub-agent shown (the id of the call that dispatched it); null when none is open. */
  readonly current: Readonly<Ref<string | null>>
  /** The sub-agents opened on the way to the current one (a nested one opened from its parent's view), oldest first. */
  readonly trail: Readonly<Ref<readonly string[]>>
  /** Whether a panel shows the open sub-agent; when not, steps open in place. */
  readonly panel: ComputedRef<boolean>
  /** Stops a task; null when the conversation cannot. */
  readonly stopTask: ComputedRef<StopTaskHandler | null>
  /** Whether a phone's back steps out of the view, one level per press, as Escape does. */
  readonly backLayer: ComputedRef<boolean>
  /** Task ids asked to stop, until the task says it stopped. */
  readonly stopping: Readonly<Ref<ReadonlySet<string>>>
  /**
   * Show a sub-agent. From another sub-agent's view (`from`), Back returns there. `opener` is the element it was opened
   * from, where focus returns when the view leaves it; default: the element focused now.
   */
  open(id: string, options?: { readonly from?: string | null; readonly opener?: HTMLElement | null }): void
  /** The element the view of `id` was opened from, while that view is open (`id` is current or on the trail). */
  opener(id: string): HTMLElement | null
  /** Return to the sub-agent this one was opened from; closes when there is none. */
  back(): void
  close(): void
  /** Ask to stop a task; marks it stopping until `stopped` is called or the request is refused. */
  stop(taskId: string): Promise<boolean>
  /** The task said it stopped (or finished): it is no longer stopping. */
  settled(taskId: string): void
}

export interface SubAgentViewOptions {
  /** Whether a panel shows the open sub-agent. Default: true. */
  readonly panel?: () => boolean
  /** How to stop a task; none = no Stop buttons. */
  readonly stopTask?: () => StopTaskHandler | null | undefined
  /**
   * Whether a phone's back (button or edge swipe) steps out of the view, one level per press, as Escape does. Turn it
   * on where the view is a screen of its own (`TChatApp`: its side panel on a narrow screen). Default: false.
   */
  readonly backLayer?: () => boolean
}

/** The element that has focus, unless that is nothing in particular (the body). */
function focusedElement(): HTMLElement | null {
  if (typeof document === 'undefined') return null
  const active = document.activeElement
  return active instanceof HTMLElement && active !== document.body ? active : null
}

/** A view's state. `TChatApp` makes one and provides it; a custom shell does the same with `provideSubAgentView`. */
export function createSubAgentView(options: SubAgentViewOptions = {}): SubAgentView {
  const current = ref<string | null>(null)
  const trail = ref<string[]>([])
  const stopping = ref<ReadonlySet<string>>(new Set())
  const panel = computed(() => options.panel?.() ?? true)
  const stopTask = computed(() => options.stopTask?.() ?? null)
  const backLayer = computed(() => options.backLayer?.() ?? false)
  /* Not reactive: only read when a level is left. Replaced, never changed in place. */
  let openers: ReadonlyMap<string, HTMLElement> = new Map()
  const withOpener = (base: ReadonlyMap<string, HTMLElement>, id: string, el: HTMLElement | null) => {
    const next = new Map(base)
    if (el) next.set(id, el)
    else next.delete(id)
    return next
  }

  const without = (id: string): ReadonlySet<string> => {
    const next = new Set(stopping.value)
    next.delete(id)
    return next
  }

  return {
    current,
    trail,
    panel,
    stopTask,
    backLayer,
    stopping,
    open(id, openOptions) {
      const opener = openOptions?.opener === undefined ? focusedElement() : openOptions.opener
      if (openOptions?.from && openOptions.from !== id) {
        trail.value = [...trail.value, openOptions.from]
        openers = withOpener(openers, id, opener)
      } else {
        trail.value = []
        openers = withOpener(new Map(), id, opener)
      }
      current.value = id
    },
    opener(id) {
      return openers.get(id) ?? null
    },
    back() {
      const previous = trail.value[trail.value.length - 1]
      if (current.value) openers = withOpener(openers, current.value, null)
      trail.value = trail.value.slice(0, -1)
      current.value = previous ?? null
    },
    close() {
      openers = new Map()
      trail.value = []
      current.value = null
    },
    async stop(taskId) {
      const handler = stopTask.value
      if (!handler || !taskId) return false
      stopping.value = new Set([...stopping.value, taskId])
      let accepted = false
      try {
        accepted = (await handler(taskId)) !== false
      } catch {
        accepted = false
      }
      if (!accepted) stopping.value = without(taskId)
      return accepted
    },
    settled(taskId) {
      if (stopping.value.has(taskId)) stopping.value = without(taskId)
    },
  }
}

const SUB_AGENT_VIEW_KEY: InjectionKey<SubAgentView> = Symbol('tnzi-ai-sub-agent-view')

/** Provide a view to the subtree (steps, panel and list inside it share it). */
export function provideSubAgentView(view: SubAgentView): SubAgentView {
  provide(SUB_AGENT_VIEW_KEY, view)
  return view
}

/** The view provided above; null outside one (steps then open in place and nothing offers Stop). */
export function useSubAgentView(): SubAgentView | null {
  return inject(SUB_AGENT_VIEW_KEY, null)
}

const MESSAGE_TOOL_CALLS_KEY: InjectionKey<Readonly<Ref<readonly ToolCallInfo[]>>> = Symbol('tnzi-ai-message-tool-calls')

/** The tool calls of the message being drawn (a sub-agent's own calls are found among them). */
export function provideMessageToolCalls(toolCalls: Readonly<Ref<readonly ToolCallInfo[]>>): void {
  provide(MESSAGE_TOOL_CALLS_KEY, toolCalls)
}

/** The tool calls of the message being drawn; empty outside a message. */
export function useMessageToolCalls(): Readonly<Ref<readonly ToolCallInfo[]>> {
  return inject(MESSAGE_TOOL_CALLS_KEY, ref([]))
}

/** Marks an element that opens a task's view (value: the task's call id), so focus can find it again. */
export const TASK_OPENER_ATTRIBUTE = 'data-task-opener'

/*
 * Where Escape belongs to something else: a field (it edits, or cancels its own edit), a menu or a list box (it closes
 * them), a dialog (it closes the dialog).
 */
const OWNS_ESCAPE = [
  'input',
  'textarea',
  'select',
  '[contenteditable]:not([contenteditable="false"])',
  '[role="textbox"]',
  '[role="combobox"]',
  '[role="searchbox"]',
  '[role="menu"]',
  '[role="menubar"]',
  '[role="listbox"]',
  '[role="dialog"]',
  '[role="alertdialog"]',
].join(', ')

/**
 * Whether a key press is the Escape that steps out of a task's view: a plain Escape no one took yet
 * (`defaultPrevented`), not committing an input method's text, with focus outside anything that owns Escape, and no
 * modal dialog open.
 */
export function isTaskViewEscape(event: KeyboardEvent): boolean {
  if (event.key !== 'Escape' || event.defaultPrevented || isImeComposing(event)) return false
  if (event.ctrlKey || event.metaKey || event.altKey || event.shiftKey) return false
  const target = event.target
  if (target instanceof Element && target.closest(OWNS_ESCAPE)) return false
  const doc = target instanceof Node ? target.ownerDocument ?? (target as Document) : globalThis.document
  return !doc?.querySelector?.('[aria-modal="true"]')
}

/**
 * The element to put focus back on after leaving the view of `id`: the one it was opened from when it is still on the
 * page, else the first element marked as opening it, looked for in `near` first (the region that showed the view: a
 * row of the side panel's list beats the same task's step in the conversation), then in the whole document.
 */
export function findTaskOpener(id: string, remembered: HTMLElement | null, near?: ParentNode | null): HTMLElement | null {
  if (remembered?.isConnected) return remembered
  if (typeof document === 'undefined') return null
  /* Compared as an attribute value, not put into a selector: an id may hold any character. */
  const marked = (root: ParentNode): HTMLElement | null =>
    [...root.querySelectorAll<HTMLElement>(`[${TASK_OPENER_ATTRIBUTE}]`)].find((el) => el.getAttribute(TASK_OPENER_ATTRIBUTE) === id) ?? null
  const nearby = near && (!(near instanceof Node) || near.isConnected) ? marked(near) : null
  return nearby ?? marked(document)
}

export interface LeaveTaskViewOptions {
  /** The region that shows the view (the side panel), where the opener is looked for first. */
  readonly near?: ParentNode | null
  /** Where focus goes when the opener is gone and a level is still open (the panel). */
  readonly fallback?: () => HTMLElement | null
}

/**
 * Leaves the view one level (`back`: to the sub-agent this one was opened from, else closed) or all the way (`close`),
 * then puts focus on what opened the level left (`findTaskOpener`), or, when that is gone and a level is still open,
 * on `fallback()`. Focus moves without scrolling. Resolves once focus has moved.
 */
export async function leaveTaskView(
  view: SubAgentView,
  how: 'back' | 'close',
  options: LeaveTaskViewOptions = {},
): Promise<void> {
  const leaving = how === 'back' ? view.current.value : view.trail.value[0] ?? view.current.value
  if (!leaving) return
  const remembered = view.opener(leaving)
  if (how === 'back') view.back()
  else view.close()
  /* The host reacts to the change (the side panel turns back to its previous tab, or closes) before focus can land. */
  await nextTick()
  await nextTick()
  if (typeof document === 'undefined') return
  const target = findTaskOpener(leaving, remembered, options.near) ?? (view.current.value ? options.fallback?.() ?? null : null)
  target?.focus({ preventScroll: true })
}

/** Stopping tasks from a list of them: the list's own handler (`stopTask`) wins over the view's. */
export interface TaskStopping {
  /** Whether the row of a running task offers Stop. */
  canStop(entry: TaskEntry): boolean
  /** Whether the task was asked to stop and has not said it stopped. */
  isStopping(entry: TaskEntry): boolean
  stop(entry: TaskEntry): Promise<void>
}

/**
 * How a list of tasks (`TBackgroundTasks`, `TTaskIndicator`) stops them: with `stopTask()` when it gives one, else with
 * the view's. A task that ended (it is among `finished()`) is no longer stopping.
 */
export function useTaskStopping(
  view: SubAgentView | null,
  stopTask: () => StopTaskHandler | null | undefined,
  finished: () => readonly TaskEntry[],
): TaskStopping {
  const local = ref<ReadonlySet<string>>(new Set())
  const drop = (taskId: string): void => {
    if (local.value.has(taskId)) local.value = new Set([...local.value].filter((id) => id !== taskId))
  }

  watch(finished, (done) => {
    for (const entry of done) {
      const taskId = entry.detail.taskId
      if (!taskId) continue
      view?.settled(taskId)
      drop(taskId)
    }
  })

  return {
    canStop: (entry) => entry.status === 'running' && !!entry.detail.taskId && !!(stopTask() ?? view?.stopTask.value),
    isStopping: (entry) =>
      !!entry.detail.taskId && (local.value.has(entry.detail.taskId) || !!view?.stopping.value.has(entry.detail.taskId)),
    async stop(entry) {
      const taskId = entry.detail.taskId
      if (!taskId) return
      const handler = stopTask()
      if (!handler) {
        await view?.stop(taskId)
        return
      }
      local.value = new Set([...local.value, taskId])
      let accepted = false
      try {
        accepted = (await handler(taskId)) !== false
      } catch {
        accepted = false
      }
      if (!accepted) drop(taskId)
    },
  }
}
