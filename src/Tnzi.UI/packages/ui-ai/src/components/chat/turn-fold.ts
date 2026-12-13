/**
 * A finished turn folded to its answer: the work that led to it (the thinking, the tool calls, the text the agent
 * wrote between them) goes behind one status line ("4 min · 30 steps"), opened again with a click.
 *
 * Only a turn known to have ended folds: one with a start and an end time (`turnStartedAt` / `turnEndedAt`, written by
 * the server or by the page that watched the turn from its start). A turn without them shows everything, with no
 * duration, as before. What stays in view when folded: the answer (the last piece of text), the steps a product or
 * the package keeps in view (`keep`: sub-agents and background tasks, a plan, a file handed over), the receipts of
 * what waited on the user (`ReplyPart` kind `receipt`, always in view and counted as steps), and on a
 * failed turn the run it failed in. Whether a turn is open is remembered for the page's life (`expandedTurns`).
 */
import { reactive } from 'vue'
import type { ChatMessage, ToolCallInfo } from '../../headless/useChat'
import type { ReplyPart } from './reply-segments'

export interface FoldedReply {
  /** The parts shown while folded, in reading order. */
  readonly shown: ReplyPart[]
  /** Steps the turn took: every tool call of its reply. */
  readonly steps: number
  /** Something is hidden while folded (else there is nothing to fold and no status line). */
  readonly hidesAnything: boolean
}

/** Turns opened on this page, by message id (ids are unique across conversations, so this is per conversation too). */
export const expandedTurns: Set<string> = reactive(new Set<string>())

/** How long a turn worked, in ms; null when it has no trustworthy start and end. */
export function turnDurationMs(message: Pick<ChatMessage, 'turnStartedAt' | 'turnEndedAt'>): number | null {
  if (!message.turnStartedAt || !message.turnEndedAt) return null
  const start = Date.parse(message.turnStartedAt)
  const end = Date.parse(message.turnEndedAt)
  return Number.isFinite(start) && Number.isFinite(end) && end >= start ? end - start : null
}

/** Whether a turn may fold: an answer that is over and says when it started and ended. */
export function isTurnFoldable(message: ChatMessage): boolean {
  if (message.role !== 'assistant' || message.isStreaming) return false
  if (message.status === 'streaming' || message.status === 'waiting') return false
  return turnDurationMs(message) != null
}

/**
 * The parts of a reply shown while folded. `keep` says which steps stay in view; `failed` keeps the last run whole
 * (the turn stops on its error, and on the step it failed in). `hasReasoning` counts the thinking as hidden work.
 */
export function foldReply(
  parts: readonly ReplyPart[],
  keep: (call: ToolCallInfo) => boolean,
  options: { failed?: boolean; hasReasoning?: boolean } = {},
): FoldedReply {
  const answerIndex = findLastIndex(parts, (part) => part.kind === 'text' && part.text.trim() !== '')
  const lastRunIndex = findLastIndex(parts, (part) => part.kind === 'run')
  let steps = 0
  let hidesAnything = options.hasReasoning === true
  const shown: ReplyPart[] = []
  const addRun = (calls: readonly ToolCallInfo[]) => {
    if (calls.length === 0) return
    const previous = shown[shown.length - 1]
    if (previous?.kind === 'run') shown[shown.length - 1] = { kind: 'run', toolCalls: [...previous.toolCalls, ...calls] }
    else shown.push({ kind: 'run', toolCalls: [...calls] })
  }

  parts.forEach((part, index) => {
    if (part.kind === 'run') {
      steps += part.toolCalls.length
      const kept = options.failed && index === lastRunIndex ? part.toolCalls : part.toolCalls.filter(keep)
      if (kept.length < part.toolCalls.length) hidesAnything = true
      addRun(kept)
      return
    }
    // A resolved permission, question or plan stays in view like the steps `keep` keeps; it is still a step.
    if (part.kind === 'receipt') {
      steps += 1
      shown.push(part)
      return
    }
    if (index === answerIndex || (part.last && answerIndex === -1)) {
      shown.push(part)
      return
    }
    if (part.text.trim()) hidesAnything = true
  })
  return { shown, steps, hidesAnything }
}

function findLastIndex<T>(items: readonly T[], test: (item: T) => boolean): number {
  for (let i = items.length - 1; i >= 0; i -= 1) {
    if (test(items[i]!)) return i
  }
  return -1
}
