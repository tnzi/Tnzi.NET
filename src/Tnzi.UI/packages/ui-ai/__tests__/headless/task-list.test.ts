import { describe, expect, it } from 'vitest'
import {
  dockedTaskList,
  isTaskListCall,
  isTaskListReplacement,
  previousTaskList,
  readTaskList,
  taskItemLabel,
  taskListChanges,
  taskListHistory,
  taskProgress,
} from '../../src/headless/task-list'
import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat'

const todo = (id: string, todos: Array<[string, string]>, patch: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id,
  name: 'TodoWrite',
  status: 'completed',
  input: { todos: todos.map(([content, status]) => ({ content, status, activeForm: `Doing ${content}` })) },
  ...patch,
})

const reply = (id: string, toolCalls: ToolCallInfo[]): ChatMessage => ({ id, role: 'assistant', content: '', createdAt: '', toolCalls })
const question = (id: string): ChatMessage => ({ id, role: 'user', content: 'go', createdAt: '' })
const streamingReply = (id: string, toolCalls: ToolCallInfo[]): ChatMessage => ({ ...reply(id, toolCalls), isStreaming: true, status: 'streaming' })
const endedReply = (id: string, toolCalls: ToolCallInfo[]): ChatMessage => ({ ...reply(id, toolCalls), status: 'done' })

const FIVE: Array<[string, string]> = [['a', 'pending'], ['b', 'pending'], ['c', 'pending'], ['d', 'pending'], ['e', 'pending']]

describe('readTaskList', () => {
  it('reads TodoWrite, a projected ACP plan and Codex update_plan alike', () => {
    expect(readTaskList(todo('1', [['Run tests', 'in_progress']]))).toEqual([{ content: 'Run tests', activeForm: 'Doing Run tests', status: 'in_progress' }])
    expect(readTaskList({ name: 'TodoWrite', input: { todos: [{ content: 'Plan', status: 'completed' }] } }))
      .toEqual([{ content: 'Plan', activeForm: null, status: 'completed' }])
    expect(readTaskList({ name: 'update_plan', input: JSON.stringify({ explanation: 'x', plan: [{ step: 'Ship', status: 'in-progress' }, { step: ' ', status: 'pending' }] }) }))
      .toEqual([{ content: 'Ship', activeForm: null, status: 'in_progress' }])
  })

  it('is null for another tool or arguments without a list', () => {
    expect(readTaskList({ name: 'Bash', input: { todos: [] } })).toBeNull()
    expect(readTaskList({ name: 'TodoWrite', input: 'not json' })).toBeNull()
    expect(isTaskListCall({ name: 'mcp__srv__update_plan' })).toBe(true)
  })

  it('reads an item in progress in its in-progress words', () => {
    expect(taskItemLabel({ content: 'Run tests', activeForm: 'Running tests', status: 'in_progress' })).toBe('Running tests')
    expect(taskItemLabel({ content: 'Run tests', activeForm: 'Running tests', status: 'pending' })).toBe('Run tests')
  })
})

describe('taskListChanges', () => {
  it('lists added, started, completed and removed items', () => {
    const before = readTaskList(todo('1', [['a', 'in_progress'], ['b', 'pending'], ['c', 'pending']]))!
    const after = readTaskList(todo('2', [['a', 'completed'], ['b', 'in_progress'], ['d', 'pending']]))!
    expect(taskListChanges(before, after).map((c) => `${c.kind}:${c.item.content}`)).toEqual(['completed:a', 'started:b', 'added:d', 'removed:c'])
    expect(taskListChanges(null, after).every((c) => c.kind === 'added')).toBe(true)
  })
})

describe('isTaskListReplacement', () => {
  const before = readTaskList(todo('1', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']]))!

  it('is a replacement when nothing of the previous list is carried over, an emptied list included', () => {
    expect(isTaskListReplacement(before, readTaskList(todo('2', [['x', 'pending'], ['y', 'pending']]))!)).toBe(true)
    expect(isTaskListReplacement(before, [])).toBe(true)
  })

  it('is an update when one item is carried over, and never for the first list', () => {
    expect(isTaskListReplacement(before, readTaskList(todo('2', [['a', 'completed'], ['x', 'pending']]))!)).toBe(false)
    expect(isTaskListReplacement(null, before)).toBe(false)
    expect(isTaskListReplacement([], before)).toBe(false)
  })
})

describe('history and the docked list', () => {
  it('counts progress as the list goes, from the latest list', () => {
    const messages = [question('q'), streamingReply('r', [todo('1', FIVE)])]
    expect(taskProgress(dockedTaskList(messages)!.items)).toEqual({ done: 0, total: 5 })
    const later = [question('q'), streamingReply('r', [todo('1', FIVE), todo('2', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending'], ['d', 'pending'], ['e', 'pending']])])]
    expect(taskProgress(dockedTaskList(later)!.items)).toEqual({ done: 1, total: 5 })
  })

  it('docks the list while the reply that wrote it streams, a user message sent meanwhile included', () => {
    const streaming = streamingReply('r', [todo('1', FIVE)])
    expect(dockedTaskList([question('q'), streaming])!.toolCallId).toBe('1')
    expect(dockedTaskList([question('q'), { ...streaming, isStreaming: true, status: undefined }])).not.toBeNull()
    expect(dockedTaskList([question('q'), streaming, question('q2')])).not.toBeNull()
  })

  it('docks the list while a later reply of the same turn streams', () => {
    const wrote = [question('q'), endedReply('r1', [todo('1', FIVE)])]
    expect(dockedTaskList([...wrote, streamingReply('r2', [{ id: 'b1', name: 'Bash', status: 'running' }])])!.toolCallId).toBe('1')
  })

  it('keeps the list docked while the turn waits on the user (its reply streams with a card open) or on background tasks', () => {
    const asking = streamingReply('r', [todo('1', [['a', 'completed'], ['b', 'in_progress']]), { id: 'ask', name: 'AskUserQuestion', status: 'running' }])
    expect(dockedTaskList([question('q'), asking])).not.toBeNull()
    const parked: ChatMessage = { id: 'w', role: 'assistant', content: '', createdAt: '', status: 'waiting' }
    expect(dockedTaskList([question('q'), endedReply('r', [todo('1', FIVE)]), parked])).not.toBeNull()
  })

  it('does not dock the list once the turn that wrote it has ended with items unfinished', () => {
    const unfinished = todo('1', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])
    expect(dockedTaskList([question('q'), endedReply('r', [unfinished])])).toBeNull()
    expect(dockedTaskList([question('q'), reply('r', [unfinished])])).toBeNull()
    expect(dockedTaskList([question('q'), { ...endedReply('r', [unfinished]), status: 'stopped' }])).toBeNull()
    expect(dockedTaskList([question('q'), endedReply('r1', [unfinished]), endedReply('r2', [])])).toBeNull()
  })

  it('does not dock the list once the turn that wrote it has ended with every item done, and never an emptied one', () => {
    const done = todo('1', FIVE.map(([content]) => [content, 'completed']))
    expect(dockedTaskList([question('q'), streamingReply('r', [done])])).not.toBeNull()
    expect(dockedTaskList([question('q'), endedReply('r', [done])])).toBeNull()
    expect(dockedTaskList([question('q'), streamingReply('r', [todo('1', FIVE), todo('2', [])])])).toBeNull()
  })

  it('stays hidden once a later turn starts, until the agent writes the list again', () => {
    const wrote = [question('q'), endedReply('r', [todo('1', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])])]
    expect(dockedTaskList([...wrote, question('q2')])).toBeNull()
    expect(dockedTaskList([...wrote, question('q2'), streamingReply('r2', [{ id: 'b1', name: 'Bash', status: 'running' }])])).toBeNull()
    const rewritten = [...wrote, question('q2'), streamingReply('r2', [todo('2', [['a', 'completed'], ['b', 'completed'], ['c', 'in_progress']])])]
    expect(dockedTaskList(rewritten)!.toolCallId).toBe('2')
  })

  it('carries the list over a continuation of an interrupted turn while it runs', () => {
    const interrupted = { ...endedReply('r', [todo('1', FIVE)]), status: 'interrupted' as const }
    const continuation: ChatMessage = { ...question('c'), status: 'continuation' }
    expect(dockedTaskList([question('q'), interrupted])).toBeNull()
    expect(dockedTaskList([question('q'), interrupted, continuation, streamingReply('r2', [])])!.toolCallId).toBe('1')
  })

  it('leaves out a sub-agent list and a failed call, and finds the list before a call', () => {
    const messages = [
      reply('r1', [todo('1', [['a', 'pending']])]),
      reply('r2', [todo('2', [['x', 'pending']], { parentId: 'agent' }), todo('3', [['y', 'pending']], { status: 'failed' }), todo('4', [['a', 'completed']])]),
    ]
    const history = taskListHistory(messages)
    expect(history.map((s) => s.toolCallId)).toEqual(['1', '4'])
    expect(previousTaskList(history, { id: '4', name: 'TodoWrite', input: null })).toEqual([{ content: 'a', activeForm: 'Doing a', status: 'pending' }])
    expect(previousTaskList(history, { id: '1', name: 'TodoWrite', input: null })).toBeNull()
  })
})
