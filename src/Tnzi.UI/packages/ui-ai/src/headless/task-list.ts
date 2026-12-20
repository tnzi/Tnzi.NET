/**
 * The agent's task list: what it set out to do and how far it got, from its task-list tool calls.
 *
 * Three CLIs say it three ways and they read as one here: Claude Code's `TodoWrite` (`todos`: `content`, `status`,
 * `activeForm`), an ACP agent's `plan` update (the server makes it a `TodoWrite` call of the same shape) and Codex's
 * `update_plan` (`plan`: `step`, `status`). Every call carries the whole list; the latest one is where things stand.
 */
import { inject, provide, type InjectionKey, type Ref } from 'vue'
import type { ChatMessage, ToolCallInfo } from './useChat'

export type TaskItemStatus = 'pending' | 'in_progress' | 'completed'

export interface TaskItem {
  /** What the item is ("Run the tests"). */
  readonly content: string
  /** How it reads while in progress ("Running the tests"), when the agent gave one. */
  readonly activeForm: string | null
  readonly status: TaskItemStatus
}

export type TaskListChangeKind = 'added' | 'started' | 'completed' | 'removed'

export interface TaskListChange {
  readonly kind: TaskListChangeKind
  readonly item: TaskItem
}

/** A task list as it stood after one call, and where it was written. */
export interface TaskListSnapshot {
  readonly items: readonly TaskItem[]
  readonly toolCallId: string | null
  readonly messageId: string
  /**
   * The call is over: it finished, or its reply no longer streams. A call of a streaming reply that has not finished
   * may still be getting its arguments; a card does not follow it (`taskListCardItems`). Absent counts as settled.
   */
  readonly settled?: boolean
}

/** The names of the task-list tools (matched on the bare name, so an MCP prefix does not matter). */
export const TASK_LIST_TOOLS: readonly string[] = ['TodoWrite', 'update_plan']

const bareName = (name: string | null | undefined): string => {
  const raw = name ?? ''
  const separator = raw.lastIndexOf('__')
  return separator >= 0 ? raw.slice(separator + 2) : raw
}

/** Whether a call writes the task list. */
export function isTaskListCall(call: Pick<ToolCallInfo, 'name'>): boolean {
  return TASK_LIST_TOOLS.includes(bareName(call.name))
}

function toStatus(value: unknown): TaskItemStatus {
  const text = typeof value === 'string' ? value.toLowerCase().replace(/[\s-]/g, '_') : ''
  if (text === 'completed' || text === 'done' || text === 'complete') return 'completed'
  if (text === 'in_progress' || text === 'inprogress' || text === 'running' || text === 'active') return 'in_progress'
  return 'pending'
}

/** The list a task-list call wrote; null for another call or arguments that hold no list. */
export function readTaskList(call: Pick<ToolCallInfo, 'name' | 'input'>): TaskItem[] | null {
  if (!isTaskListCall(call)) return null
  let input = call.input
  if (typeof input === 'string') {
    try {
      input = JSON.parse(input)
    } catch {
      return null
    }
  }
  const record = input && typeof input === 'object' ? (input as Record<string, unknown>) : null
  const entries = Array.isArray(record?.todos) ? record.todos : Array.isArray(record?.plan) ? record.plan : null
  if (!entries) return null
  return entries.flatMap((entry) => {
    const e = entry && typeof entry === 'object' ? (entry as Record<string, unknown>) : null
    const content = typeof e?.content === 'string' ? e.content : typeof e?.step === 'string' ? e.step : ''
    if (!content.trim()) return []
    const activeForm = typeof e?.activeForm === 'string' && e.activeForm.trim() ? e.activeForm : null
    return [{ content: content.trim(), activeForm, status: toStatus(e?.status) }]
  })
}

/**
 * How an item reads as work under way: its in-progress words while it runs, its content otherwise. Only the list
 * docked above the composer (`TTaskDock`) reads items this way; in the transcript, where several lists stay in view
 * together, an item always reads as its `content`, so one task never shows under two names.
 */
export function taskItemLabel(item: TaskItem): string {
  return item.status === 'in_progress' && item.activeForm ? item.activeForm : item.content
}

/** Done and total items. */
export function taskProgress(items: readonly TaskItem[]): { done: number; total: number } {
  return { done: items.filter((item) => item.status === 'completed').length, total: items.length }
}

/**
 * What changed from one list to the next, items matched by their content: new items (`added`), items that went in
 * progress (`started`) or were completed (`completed`), and items that are gone (`removed`), in the new list's order
 * with the removed ones last. With no previous list every item counts as added.
 */
export function taskListChanges(previous: readonly TaskItem[] | null, next: readonly TaskItem[]): TaskListChange[] {
  const before = new Map((previous ?? []).map((item) => [item.content, item]))
  const changes: TaskListChange[] = []
  for (const item of next) {
    const old = before.get(item.content)
    before.delete(item.content)
    if (!old) changes.push({ kind: 'added', item })
    else if (old.status !== item.status && item.status === 'completed') changes.push({ kind: 'completed', item })
    else if (old.status !== item.status && item.status === 'in_progress') changes.push({ kind: 'started', item })
  }
  for (const item of before.values()) changes.push({ kind: 'removed', item })
  return changes
}

/**
 * Whether `next` replaces `previous` rather than updating it: the previous list had items and none of them is in the
 * new one (matched by content, as `taskListChanges` does), an emptied list included. The removed items of a
 * replacement are the whole old list, not news about the new one.
 */
export function isTaskListReplacement(previous: readonly TaskItem[] | null, next: readonly TaskItem[]): boolean {
  if (!previous || previous.length === 0) return false
  const before = new Set(previous.map((item) => item.content))
  return !next.some((item) => before.has(item.content))
}

/** How a task-list call shows in the transcript (`taskListPresentation`). */
export type TaskListPresentation = 'card' | 'step' | 'pending'

/**
 * Whether `next` is news as a whole rather than an update: it has items and nothing came before it (the
 * conversation's first list, or the first after the list was emptied), or it replaces the list before it
 * (`isTaskListReplacement`).
 */
export function isNewTaskList(previous: readonly TaskItem[] | null, next: readonly TaskItem[]): boolean {
  if (next.length === 0) return false
  return !previous || previous.length === 0 || isTaskListReplacement(previous, next)
}

/**
 * How a task-list call shows in the transcript:
 * - `'card'`: in view as a card of its own. A list that is news as a whole (`isNewTaskList`), and, as before, a call
 *   that failed or that a sub-agent made (its own view has no conversation history to compare with).
 * - `'step'`: an ordinary quiet step of its run, opening on what changed: an update (items ticked, started, added
 *   or removed while something carries over, or nothing changed), an emptied list, and a finished call whose
 *   arguments hold no list.
 * - `'pending'`: not decided yet, so not drawn: the reply streams and the call has not finished (its arguments may
 *   still be arriving). Deciding early would draw a card that then folds into a step, or the reverse.
 *
 * "Before it" is the conversation's history (`taskListHistory`), earlier replies included: a list in a later reply
 * that carries items over from an earlier one is an update.
 */
export function taskListPresentation(
  history: readonly TaskListSnapshot[],
  call: Pick<ToolCallInfo, 'id' | 'name' | 'input' | 'status' | 'isSuccess' | 'parentId'>,
  streaming: boolean,
): TaskListPresentation {
  if (call.status === 'failed' || call.isSuccess === false || call.parentId) return 'card'
  const finished = call.status === 'completed' || call.isSuccess === true
  if (streaming && !finished) return 'pending'
  const items = readTaskList(call)
  if (!items || items.length === 0) return 'step'
  return isNewTaskList(previousTaskList(history, call), items) ? 'card' : 'step'
}

/** Every task list the agent wrote in the conversation, oldest first (its own calls, not a sub-agent's). */
export function taskListHistory(messages: readonly ChatMessage[]): TaskListSnapshot[] {
  const snapshots: TaskListSnapshot[] = []
  for (const message of messages) {
    if (message.role !== 'assistant') continue
    const streaming = !!message.isStreaming || message.status === 'streaming'
    for (const call of message.toolCalls ?? []) {
      if (call.parentId || call.status === 'failed' || call.isSuccess === false) continue
      const items = readTaskList(call)
      if (!items) continue
      const settled = !streaming || call.status === 'completed' || call.isSuccess === true
      snapshots.push({ items, toolCallId: call.id ?? null, messageId: message.id, settled })
    }
  }
  return snapshots
}

/* Where the list a call wrote stands in the history: by the call's id, else by what it wrote. */
function snapshotIndex(history: readonly TaskListSnapshot[], call: Pick<ToolCallInfo, 'id' | 'name' | 'input'>): number {
  if (call.id) return history.findIndex((snapshot) => snapshot.toolCallId === call.id)
  const written = JSON.stringify(readTaskList(call))
  return history.findIndex((snapshot) => JSON.stringify(snapshot.items) === written)
}

/**
 * What a task-list card shows: the list it stands for, as the latest update of that list left it. A card stands for a
 * list, not for the call that drew it: from the call's own list it follows every later settled call that updates it
 * (`settled`: a call still streaming does not move it), in later replies too, and stops at the first call that
 * empties the list or replaces it (`isTaskListReplacement`), keeping the last state its own list had; a replacement
 * is a card of its own. A call not in the history (failed, a sub-agent's) shows what it wrote.
 */
export function taskListCardItems(
  history: readonly TaskListSnapshot[],
  call: Pick<ToolCallInfo, 'id' | 'name' | 'input'>,
): TaskItem[] {
  const index = snapshotIndex(history, call)
  if (index < 0) return readTaskList(call) ?? []
  let items = history[index]!.items
  for (const snapshot of history.slice(index + 1)) {
    if (snapshot.settled === false) continue
    if (snapshot.items.length === 0 || isTaskListReplacement(items, snapshot.items)) break
    items = snapshot.items
  }
  return [...items]
}

/** The list before the one a call wrote (null when it is the first), found in the conversation's history. */
export function previousTaskList(history: readonly TaskListSnapshot[], call: Pick<ToolCallInfo, 'id' | 'name' | 'input'>): TaskItem[] | null {
  const index = snapshotIndex(history, call)
  return index > 0 ? [...history[index - 1]!.items] : null
}

/**
 * Whether a reply is still part of a running turn: it streams (a turn paused on a card or a question the user must
 * answer keeps its reply streaming, since the run waits inside it), or it only waits for the agent's background tasks
 * (`'waiting'`), after which the agent answers again by itself.
 */
function isReplyRunning(message: ChatMessage): boolean {
  return message.role === 'assistant' && (!!message.isStreaming || message.status === 'streaming' || message.status === 'waiting')
}

/**
 * Whether the user message at `index` was taken in mid-turn by run `runId` rather than starting a turn of its own:
 * the run carried on after it, so the reply that follows it was written by the same run (`ChatMessage.runId`; a new
 * turn is a new run). Without run ids (a built-in engine, a transport that does not set them) a user message starts
 * a turn.
 */
function takenInByRun(messages: readonly ChatMessage[], index: number, runId: string | null | undefined): boolean {
  if (!runId) return false
  const next = messages.slice(index + 1).find((message) => message.role === 'assistant')
  return next?.runId === runId
}

/**
 * The list to keep in view above the composer, as work under way: the latest one while the run that wrote it goes
 * on, that is while the reply that wrote it, or a later reply of the same turn, is still running (`isReplyRunning`).
 * A user message ends the turn, unless the run took it in mid-turn and carried on (`takenInByRun`: the replies on
 * both sides of it share their `runId`), or it is the platform's `'continuation'` prompt, which carries on the same
 * work in a run of its own (a message that run takes in mid-turn keeps the list docked too). Once the run has ended the list is no longer docked, finished or not: an agent that stops without ticking
 * its last items has nothing running, and the list stays in the transcript where it was written. An emptied list is
 * never docked; the dock comes back when the agent writes the list again.
 */
export function dockedTaskList(messages: readonly ChatMessage[]): TaskListSnapshot | null {
  const history = taskListHistory(messages)
  const latest = history[history.length - 1]
  if (!latest || latest.items.length === 0) return null
  const at = messages.findIndex((message) => message.id === latest.messageId)
  if (at < 0) return null
  if (isReplyRunning(messages[at]!)) return latest
  // The run carrying the work on: the one that wrote the list, then the one continuing it after an interruption
  let runId = messages[at]!.runId
  for (let i = at + 1; i < messages.length; i++) {
    const message = messages[i]!
    if (message.role === 'user' && message.status === 'continuation') {
      runId = messages.slice(i + 1).find((next) => next.role === 'assistant')?.runId ?? null
    } else if (message.role === 'user' && !takenInByRun(messages, i, runId)) return null
    if (isReplyRunning(message)) return latest
  }
  return null
}

const TASK_LIST_HISTORY_KEY: InjectionKey<Readonly<Ref<readonly TaskListSnapshot[]>>> = Symbol('tnzi-ai-task-list-history')

/**
 * Hands the conversation's task lists (`taskListHistory(messages)`) to the task-list steps below, so each can say what
 * changed since the list before it, in an earlier reply too. `TChatApp` does this; without it a step compares with the
 * lists of its own reply only.
 */
export function provideTaskListHistory(history: Readonly<Ref<readonly TaskListSnapshot[]>>): void {
  provide(TASK_LIST_HISTORY_KEY, history)
}

/** The conversation's task lists, or null outside `provideTaskListHistory`. */
export function useTaskListHistory(): Readonly<Ref<readonly TaskListSnapshot[]>> | null {
  return inject(TASK_LIST_HISTORY_KEY, null)
}
