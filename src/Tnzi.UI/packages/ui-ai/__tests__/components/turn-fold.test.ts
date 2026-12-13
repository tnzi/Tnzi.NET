import { describe, expect, it } from 'vitest'
import { foldReply, isTurnFoldable, turnDurationMs } from '../../src/components/chat/turn-fold'
import { replyParts, segmentReply } from '../../src/components/chat/reply-segments'
import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat'

const call = (id: string, textOffset: number, patch: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id, name: 'Read', status: 'completed', textOffset, input: { file_path: `/w/${id}` }, ...patch,
})

const ended = (patch: Partial<ChatMessage> = {}): ChatMessage => ({
  id: 'm', role: 'assistant', content: 'x', createdAt: '', status: 'done',
  turnStartedAt: '2026-12-11T10:00:00Z', turnEndedAt: '2026-12-11T10:04:10Z', ...patch,
})

describe('isTurnFoldable', () => {
  it('folds only an answer that is over and has both times', () => {
    expect(isTurnFoldable(ended())).toBe(true)
    expect(turnDurationMs(ended())).toBe(250_000)
    expect(isTurnFoldable(ended({ turnEndedAt: null }))).toBe(false)
    expect(isTurnFoldable(ended({ isStreaming: true, status: 'streaming' }))).toBe(false)
    expect(isTurnFoldable(ended({ status: 'waiting' }))).toBe(false)
    expect(isTurnFoldable(ended({ turnEndedAt: '2026-12-11T09:00:00Z' }))).toBe(false)
  })
})

describe('foldReply', () => {
  const content = 'Let me look.\n\nFound it, fixing.\n\nDone: the answer.'
  const at1 = content.indexOf('\n\nFound')
  const at2 = content.indexOf('\n\nDone')
  const calls = [
    ...Array.from({ length: 20 }, (_, i) => call(`r${i}`, at1)),
    call('agent', at2, { name: 'Agent', task: { kind: 'agent', status: 'completed' } }),
    ...Array.from({ length: 9 }, (_, i) => call(`e${i}`, at2)),
  ]
  const parts = replyParts(segmentReply(content, calls))
  const keep = (c: ToolCallInfo) => c.name === 'Agent'

  it('keeps the answer and the kept steps, and counts every step', () => {
    const folded = foldReply(parts, keep)
    expect(folded.steps).toBe(30)
    expect(folded.hidesAnything).toBe(true)
    expect(folded.shown.map((p) => (p.kind === 'text' ? `text:${p.text.trim()}` : `run:${p.toolCalls.map((c) => c.id).join(',')}`)))
      .toEqual(['run:agent', 'text:Done: the answer.'])
  })

  it('on a failed turn keeps the run it failed in whole', () => {
    const failing = replyParts(segmentReply('Trying.', [call('a', 7), call('b', 7, { status: 'failed' })]))
    const folded = foldReply(failing, () => false, { failed: true })
    expect(folded.shown.some((p) => p.kind === 'run' && p.toolCalls.length === 2)).toBe(true)
  })

  it('has nothing to hide for a plain answer, but thinking counts', () => {
    const plain = replyParts(segmentReply('Just text.', []))
    expect(foldReply(plain, keep).hidesAnything).toBe(false)
    expect(foldReply(plain, keep, { hasReasoning: true }).hidesAnything).toBe(true)
  })

  it('keeps receipts of what waited on the user in view, in place, and counts them as steps', () => {
    const text = 'Checking.\n\nAsked you.\n\nDone.'
    const a1 = text.indexOf('\n\nAsked')
    const a2 = text.indexOf('\n\nDone')
    const withReceipts = [
      call('r0', a1),
      call('ask', a1, { name: 'AskUserQuestion', interaction: { kind: 'question', status: 'Allowed', answers: { 'Which?': ['A'] } } }),
      call('r1', a1),
      call('bash', a2, { name: 'Bash', interaction: { kind: 'permission', status: 'Denied' } }),
    ]
    const receiptParts = replyParts(segmentReply(text, withReceipts))
    expect(receiptParts.filter((p) => p.kind === 'receipt')).toHaveLength(2)
    const folded = foldReply(receiptParts, keep)
    expect(folded.steps).toBe(4)
    expect(folded.hidesAnything).toBe(true)
    expect(folded.shown.map((p) => (p.kind === 'receipt' ? `receipt:${p.toolCall.id}` : p.kind))).toEqual([
      'receipt:ask', 'receipt:bash', 'text',
    ])
    // A reply that is only a receipt and its answer has nothing to fold.
    const only = replyParts(segmentReply('Done.', [call('ask', 0, { interaction: { kind: 'question', status: 'Allowed' } })]))
    expect(foldReply(only, keep)).toMatchObject({ steps: 1, hidesAnything: false })
  })
})
