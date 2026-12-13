/**
 * Tasks of a conversation that run outside it and that the product reports: today a delegation, a message this
 * conversation handed to another conversation (or session) without waiting for its answer.
 *
 * The framework does not fetch them. The product maps what it knows into {@link ExternalTask} entries and passes the
 * list in (`TTaskIndicator`, `TBackgroundTasks`, `TChatApp`'s `externalTasks`), refreshing it as it polls. The
 * functions here decide what of that list is shown, in which order, and how it is counted on the indicator's chip.
 *
 * Two states need the user (`awaiting`: the other side waits on them; `failed`), and so do the outcomes `blocked` and
 * `needs-decision` the product may report with an entry (`outcome`): they come first and stay for
 * {@link EXTERNAL_ATTENTION_TTL_MS} after they last changed, unless the user clears them earlier (the components emit
 * that to the product, which drops the entries). Every other entry is shown for as long as the product passes it.
 */
import { computed, getCurrentScope, onScopeDispose, ref, watch, type ComputedRef } from 'vue'

/** What kind of outside task an entry is. One kind so far; the chip counts each kind on its own. */
export type ExternalTaskKind = 'delegate'

/**
 * Where an outside task stands:
 * - `pending`: handed over, not yet delivered to the other side;
 * - `running`: the other side works on it;
 * - `awaiting`: the other side waits for the user (a question, a confirmation);
 * - `answered`: the other side answered; settled;
 * - `failed`: it could not be delivered or the other side failed.
 */
export type ExternalTaskStatus = 'pending' | 'running' | 'awaiting' | 'answered' | 'failed'

/**
 * How an outside task came out, as the other side reported it (beyond the bare `status`):
 * - `done`: it did what was asked;
 * - `blocked`: it cannot go on without something from the user;
 * - `needs-decision`: it stopped at a choice that is the user's;
 * - `declined`: it would not do it (a refusal or a counter-proposal is a valid answer).
 */
export type ExternalTaskOutcomeKind = 'done' | 'blocked' | 'needs-decision' | 'declined'

/** The outcome of an outside task: its kind and, optionally, a one-line note ("Needs the staging password"). */
export interface ExternalTaskOutcome {
  readonly kind: ExternalTaskOutcomeKind
  readonly note?: string | null
}

/** The latest progress the other side reported on an outside task, and when. */
export interface ExternalTaskProgress {
  /** One line: what it is doing now ("Running the migrations"). */
  readonly text: string
  /** When it was reported: an ISO date-time or epoch ms. Optional; without it the row shows no time for it. */
  readonly at?: string | number | null
}

/** One outside task, as the product reports it. */
export interface ExternalTask {
  /** Stable id: events name the task by it. */
  readonly id: string
  readonly kind: ExternalTaskKind
  /** Who or where it went: the other conversation's or session's name. */
  readonly name: string
  /** What it is about: the delegated message's title or first line. */
  readonly title: string
  readonly status: ExternalTaskStatus
  /** When its status last changed: an ISO date-time or epoch ms. Orders the list and ages attention entries out. */
  readonly changedAt: string | number
  /** Why it stands where it does (what failed, what the other side asks). Optional. */
  readonly reason?: string | null
  /** Where the other side is opened; a row with one is a link (a modified click opens it in a new tab). Optional. */
  readonly href?: string | null
  /** The product can stop it: the row offers Stop (`stop-external`). */
  readonly stoppable?: boolean
  /** The latest progress note, shown as a line of its own under the row. Optional. */
  readonly progress?: ExternalTaskProgress | null
  /**
   * How it came out. Its word replaces the status word, its icon and tone the status's, and its note is shown in
   * place of `reason`; `blocked` and `needs-decision` need the user ({@link needsAttention}). Optional.
   */
  readonly outcome?: ExternalTaskOutcome | null
  /** The product's own word for where it stands, shown instead of the status (or outcome) word. Optional. */
  readonly statusLabel?: string | null
}

/** Outcomes that need the user, whatever the status. */
const ATTENTION_OUTCOMES: ReadonlySet<ExternalTaskOutcomeKind> = new Set(['blocked', 'needs-decision'])

/**
 * The tone a row is drawn in: the outcome's when there is one, else the status's.
 * `accent` under way, `warning` waiting on the user, `success` done, `danger` failed, `muted` settled otherwise.
 */
export type ExternalTaskTone = 'accent' | 'warning' | 'success' | 'danger' | 'muted'

/** {@link ExternalTaskTone} of an entry. */
export function externalTaskTone(task: ExternalTask): ExternalTaskTone {
  switch (task.outcome?.kind) {
    case 'done': return 'success'
    case 'blocked':
    case 'needs-decision': return 'warning'
    case 'declined': return 'muted'
  }
  switch (task.status) {
    case 'pending':
    case 'running': return 'accent'
    case 'awaiting': return 'warning'
    case 'answered': return 'success'
    case 'failed': return 'danger'
    default: return 'muted'
  }
}

/**
 * The second line's parts of an entry, in order: where it stands (the product's `statusLabel`, else the outcome's
 * word, else the status's), where it went, and why (the outcome's note, else `reason`). Empty parts are left out.
 * `words` are the dictionary's status and outcome words.
 */
export function externalTaskDetail(
  task: ExternalTask,
  words: {
    readonly status: Readonly<Record<string, string>>
    readonly outcome: Readonly<Record<string, string>>
  },
): string[] {
  const outcome = task.outcome
  const stands = task.statusLabel?.trim()
    || (outcome ? words.outcome[outcome.kind] ?? outcome.kind : words.status[task.status] ?? task.status)
  const why = outcome?.note?.trim() || task.reason?.trim()
  return [stands, task.name.trim(), why].filter((part): part is string => !!part)
}

/** `progress.at` as epoch ms; NaN when it is absent or does not parse. */
export function externalProgressMs(task: ExternalTask): number {
  const at = task.progress?.at
  if (at === null || at === undefined || at === '') return Number.NaN
  return typeof at === 'number' ? at : Date.parse(at)
}

/** How long an entry that needs the user (`awaiting`, `failed`) stays after its last change: 4 hours. */
export const EXTERNAL_ATTENTION_TTL_MS = 4 * 60 * 60 * 1000

/**
 * Whether an entry needs the user: the other side waits on them, it failed, or it came out blocked or at a decision
 * that is the user's.
 */
export function needsAttention(task: ExternalTask): boolean {
  return task.status === 'awaiting'
    || task.status === 'failed'
    || (!!task.outcome && ATTENTION_OUTCOMES.has(task.outcome.kind))
}

/** Whether an entry is still under way (handed over, delivered and worked on, or waiting on the user). */
export function isExternalOpen(task: ExternalTask): boolean {
  return task.status === 'pending' || task.status === 'running' || task.status === 'awaiting'
}

/** Whether the user may clear an entry from the list: one that needs them or is settled. */
export function isExternalDismissible(task: ExternalTask): boolean {
  return task.status !== 'pending' && task.status !== 'running'
}

/** `changedAt` as epoch ms; NaN when it does not parse. */
export function externalChangedMs(task: ExternalTask): number {
  return typeof task.changedAt === 'number' ? task.changedAt : Date.parse(task.changedAt)
}

/**
 * The entries to show, in order: those that need the user first, then the rest, each group by last change, newest
 * first (an entry whose time does not parse goes last in its group). Entries that need the user and last changed more
 * than `attentionTtlMs` ago are left out. Returns a new list.
 */
export function visibleExternalTasks(
  tasks: readonly ExternalTask[] | null | undefined,
  now: number = Date.now(),
  attentionTtlMs: number = EXTERNAL_ATTENTION_TTL_MS,
): ExternalTask[] {
  const shown = (tasks ?? []).filter((task) => {
    if (!needsAttention(task)) return true
    const changed = externalChangedMs(task)
    return Number.isNaN(changed) || now - changed <= attentionTtlMs
  })
  return sortExternalTasks(shown)
}

/** Entries that need the user first, then the rest; newest change first within each. Returns a new list. */
export function sortExternalTasks(tasks: readonly ExternalTask[]): ExternalTask[] {
  const time = (task: ExternalTask): number => {
    const ms = externalChangedMs(task)
    return Number.isNaN(ms) ? Number.NEGATIVE_INFINITY : ms
  }
  return [...tasks].sort((a, b) => {
    const attention = Number(needsAttention(b)) - Number(needsAttention(a))
    return attention !== 0 ? attention : time(b) - time(a)
  })
}

/**
 * When the next shown entry that needs the user ages out, in epoch ms; null when none will. A component that shows
 * the list re-reads it then (instead of ticking every second for an expiry hours away).
 */
export function nextExternalExpiry(
  tasks: readonly ExternalTask[] | null | undefined,
  now: number = Date.now(),
  attentionTtlMs: number = EXTERNAL_ATTENTION_TTL_MS,
): number | null {
  let next: number | null = null
  for (const task of tasks ?? []) {
    if (!needsAttention(task)) continue
    const changed = externalChangedMs(task)
    if (Number.isNaN(changed)) continue
    const expires = changed + attentionTtlMs
    if (expires > now && (next === null || expires < next)) next = expires
  }
  return next
}

/** What the indicator's chip counts: tasks of the conversation's own run, and outside tasks by kind. */
export interface TaskChipCounts {
  /** Running sub-agents. */
  readonly agents: number
  /** Running background commands. */
  readonly commands: number
  /** Shown outside tasks that are under way or need the user (not the answered ones), by kind. */
  readonly delegates: number
  /** Shown outside tasks that need the user. */
  readonly attention: number
}

/**
 * The chip's counts. `running` are the run's running tasks by kind (from `collectTasks`); `external` the outside
 * tasks as shown ({@link visibleExternalTasks}).
 */
export function countTaskChip(
  running: readonly { readonly kind: string }[],
  external: readonly ExternalTask[],
): TaskChipCounts {
  const shown = external.filter((task) => isExternalOpen(task) || needsAttention(task))
  return {
    agents: running.filter((entry) => entry.kind === 'agent').length,
    commands: running.filter((entry) => entry.kind !== 'agent').length,
    delegates: shown.filter((task) => task.kind === 'delegate').length,
    attention: shown.filter(needsAttention).length,
  }
}

/** Words for the chip's parts: a count of one, and of several (`{count}`). */
export interface TaskChipWords {
  readonly delegate: string
  readonly delegates: string
  readonly command: string
  readonly commands: string
  readonly agent: string
  readonly agents: string
}

/**
 * The chip's text, its non-zero counts joined: "2 delegates · 1 command", "2 个委托 · 1 个命令". Outside tasks first,
 * then commands, then sub-agents. Empty when everything is zero.
 */
export function formatTaskChip(counts: TaskChipCounts, words: TaskChipWords, separator = ' · '): string {
  const part = (count: number, one: string, many: string): string =>
    count === 1 ? one : many.replace('{count}', String(count))
  return [
    counts.delegates ? part(counts.delegates, words.delegate, words.delegates) : '',
    counts.commands ? part(counts.commands, words.command, words.commands) : '',
    counts.agents ? part(counts.agents, words.agent, words.agents) : '',
  ].filter(Boolean).join(separator)
}

/**
 * The outside tasks to show, kept current: {@link visibleExternalTasks} over the given list, re-read when the next
 * entry that needs the user ages out (one timer to that moment, not a tick). The timer ends with the calling scope.
 */
export function useVisibleExternalTasks(
  tasks: () => readonly ExternalTask[] | null | undefined,
  attentionTtlMs: () => number = () => EXTERNAL_ATTENTION_TTL_MS,
): ComputedRef<ExternalTask[]> {
  const now = ref(Date.now())
  let timer: ReturnType<typeof setTimeout> | undefined
  const clear = (): void => {
    if (timer) clearTimeout(timer)
    timer = undefined
  }
  watch(
    [tasks, attentionTtlMs, now],
    () => {
      clear()
      const next = nextExternalExpiry(tasks(), now.value, attentionTtlMs())
      // setTimeout takes at most 2^31-1 ms; a later expiry is re-planned when that fires
      if (next !== null) timer = setTimeout(() => (now.value = Date.now()), Math.min(next - now.value + 1, 2_147_483_647))
    },
    // deep 2: a reactive list changed in place (an entry pushed, its status set) plans again too
    { immediate: true, deep: 2 },
  )
  if (getCurrentScope()) onScopeDispose(clear)
  return computed(() => {
    // A new list re-reads the clock, so an entry that aged out while nothing changed is not shown again
    void tasks()
    return visibleExternalTasks(tasks(), Math.max(now.value, Date.now()), attentionTtlMs())
  })
}
