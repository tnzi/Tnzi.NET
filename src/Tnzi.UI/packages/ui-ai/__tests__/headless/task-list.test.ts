import { describe, expect, it } from 'vitest'
import {
  dockedTaskList,
  isNewTaskList,
  isTaskListCall,
  isTaskListReplacement,
  previousTaskList,
  readTaskList,
  taskItemLabel,
  taskListCardItems,
  taskListChanges,
  taskListHistory,
  taskListPresentation,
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

describe('how a task-list call shows in the transcript', () => {
  const history = (...replies: ChatMessage[]) => taskListHistory(replies)

  it('is news as a whole for the first list, a list after an emptied one, and a replacement; never for an empty list', () => {
    const list = [{ content: 'a', activeForm: null, status: 'pending' as const }]
    expect(isNewTaskList(null, list)).toBe(true)
    expect(isNewTaskList([], list)).toBe(true)
    expect(isNewTaskList([{ content: 'z', activeForm: null, status: 'completed' }], list)).toBe(true)
    expect(isNewTaskList([{ content: 'a', activeForm: null, status: 'pending' }], list)).toBe(false)
    expect(isNewTaskList(null, [])).toBe(false)
  })

  it('shows the conversation\'s first list and a replacing list as cards', () => {
    const first = todo('t1', [['a', 'pending'], ['b', 'pending']])
    const replaced = todo('t2', [['x', 'in_progress']])
    const h = history(reply('r1', [first]), reply('r2', [replaced]))
    expect(taskListPresentation(h, first, false)).toBe('card')
    expect(taskListPresentation(h, replaced, false)).toBe('card')
  })

  it('shows an ordinary update as a step: ticked, started, added, removed while something carries over, or unchanged', () => {
    const first = todo('t1', [['a', 'pending'], ['b', 'pending'], ['c', 'pending']])
    const ticked = todo('t2', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])
    const reshaped = todo('t3', [['a', 'completed'], ['d', 'pending']])
    const same = todo('t4', [['a', 'completed'], ['d', 'pending']])
    const h = history(reply('r1', [first, ticked, reshaped, same]))
    for (const call of [ticked, reshaped, same]) expect(taskListPresentation(h, call, false)).toBe('step')
  })

  it('judges against earlier replies: a list in a later reply that updates an earlier one is a step', () => {
    const first = todo('t1', [['a', 'pending'], ['b', 'pending']])
    const later = todo('t2', [['a', 'completed'], ['b', 'in_progress']])
    const h = history(reply('r1', [first]), question('q'), reply('r2', [later]))
    expect(taskListPresentation(h, later, false)).toBe('step')
    // Without the conversation, its reply alone has no list before it
    expect(taskListPresentation(history(reply('r2', [later])), later, false)).toBe('card')
  })

  it('shows an emptied list, and a finished call that holds no list, as a step', () => {
    const first = todo('t1', [['a', 'completed']])
    const emptied = todo('t2', [])
    const garbled: ToolCallInfo = { id: 't3', name: 'TodoWrite', status: 'completed', input: 'not json' }
    const h = history(reply('r1', [first, emptied, garbled]))
    expect(taskListPresentation(h, emptied, false)).toBe('step')
    expect(taskListPresentation(h, garbled, false)).toBe('step')
    // The first list written after the emptied one is news again
    const again = todo('t4', [['a', 'pending']])
    expect(taskListPresentation(history(reply('r1', [first, emptied, again])), again, false)).toBe('card')
  })

  it('leaves a call undecided while the reply streams and it has not finished, whatever its arguments say so far', () => {
    const first = todo('t1', [['a', 'pending'], ['b', 'pending']])
    const partial: ToolCallInfo = { id: 't2', name: 'TodoWrite', status: 'running', input: '{"todos":[{"content":"x"' }
    const growing = todo('t2', [['x', 'pending']], { status: 'running' })
    expect(taskListPresentation(history(reply('r1', [first, partial])), partial, true)).toBe('pending')
    expect(taskListPresentation(history(reply('r1', [first, growing])), growing, true)).toBe('pending')
    expect(taskListPresentation(history(reply('r1', [growing])), growing, true)).toBe('pending')
    // Once it finished, or once the reply stopped streaming, it is decided
    expect(taskListPresentation(history(reply('r1', [first, { ...growing, status: 'completed' }])), { ...growing, status: 'completed' }, true)).toBe('card')
    expect(taskListPresentation(history(reply('r1', [first, partial])), partial, false)).toBe('step')
  })

  it('keeps a failed call and a sub-agent\'s call as cards, as before', () => {
    const first = todo('t1', [['a', 'pending']])
    const failed = todo('t2', [['a', 'completed']], { status: 'failed', isSuccess: false })
    const sub = todo('t3', [['a', 'completed']], { parentId: 'agent-1' })
    const h = history(reply('r1', [first, failed, sub]))
    expect(taskListPresentation(h, failed, true)).toBe('card')
    expect(taskListPresentation(h, sub, false)).toBe('card')
  })
})

describe('a docked list across a message the run took in mid-turn', () => {
  const run = (message: ChatMessage, runId: string | null): ChatMessage => (runId ? { ...message, runId } : message)
  const list = todo('1', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])

  it('stays docked while the run that wrote it goes on after the message, live or read back from history', () => {
    // Live: the reply that wrote the list ended where the message was taken in, the run answers on in a new row
    const live = [question('q'), run(endedReply('r1', [list]), 'run-1'), question('mid'), run(streamingReply('r2', []), 'run-1')]
    expect(dockedTaskList(live)!.toolCallId).toBe('1')
    // Read back after a reload: the stored replies carry their run, the resumed reply streams
    const stored = [question('q'), run(reply('r1', [list]), 'run-1'), question('mid'), run(streamingReply('live', []), 'run-1')]
    expect(dockedTaskList(stored)!.toolCallId).toBe('1')
    // Several messages taken in, and the run waiting on its background tasks after them
    const parked: ChatMessage = { id: 'w', role: 'assistant', content: '', createdAt: '', status: 'waiting', runId: 'run-1' }
    expect(dockedTaskList([...stored.slice(0, 3), run(endedReply('r2', []), 'run-1'), question('mid2'), parked])).not.toBeNull()
  })

  it('follows the work into the run that continues an interrupted one, a message that run takes in included', () => {
    const interrupted = { ...run(endedReply('r1', [list]), 'run-1'), status: 'interrupted' as const }
    const continuation: ChatMessage = { ...question('c'), status: 'continuation' }
    const continued = [question('q'), interrupted, continuation, run(endedReply('r2', []), 'run-2'), question('mid')]
    expect(dockedTaskList([...continued, run(streamingReply('r3', []), 'run-2')])!.toolCallId).toBe('1')
    expect(dockedTaskList([...continued, run(streamingReply('r3', []), 'run-3')])).toBeNull()
  })

  it('goes once that run has ended', () => {
    expect(dockedTaskList([question('q'), run(endedReply('r1', [list]), 'run-1'), question('mid'), run(endedReply('r2', []), 'run-1')])).toBeNull()
  })

  it('does not come back for a later turn, a new run, until the agent writes the list again', () => {
    const ended = [question('q'), run(endedReply('r1', [list]), 'run-1')]
    expect(dockedTaskList([...ended, question('q2'), run(streamingReply('r2', []), 'run-2')])).toBeNull()
    expect(dockedTaskList([...ended, question('q2')])).toBeNull()
    // A message taken in by the later run does not bring back the earlier run's list
    expect(dockedTaskList([...ended, question('q2'), run(endedReply('r2', []), 'run-2'), question('mid'), run(streamingReply('r3', []), 'run-2')])).toBeNull()
    expect(dockedTaskList([...ended, question('q2'), run(streamingReply('r2', [todo('2', [['a', 'completed'], ['b', 'completed'], ['c', 'in_progress']])]), 'run-2')])!.toolCallId).toBe('2')
  })

  it('treats a user message as a new turn when the replies carry no run', () => {
    expect(dockedTaskList([question('q'), endedReply('r1', [list]), question('mid'), streamingReply('r2', [])])).toBeNull()
    expect(dockedTaskList([question('q'), run(endedReply('r1', [list]), 'run-1'), question('mid'), streamingReply('r2', [])])).toBeNull()
  })
})

describe('what a task-list card shows', () => {
  const history = (...replies: ChatMessage[]) => taskListHistory(replies)
  const contents = (items: readonly { content: string; status: string }[]) => items.map((item) => `${item.status}:${item.content}`)
  const first = todo('t1', [['a', 'pending'], ['b', 'pending'], ['c', 'pending']])

  it('shows its own list while nothing came after it', () => {
    expect(contents(taskListCardItems(history(reply('r1', [first])), first))).toEqual(['pending:a', 'pending:b', 'pending:c'])
  })

  it('follows an update in the same reply and in a later one', () => {
    const ticked = todo('t2', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])
    expect(contents(taskListCardItems(history(reply('r1', [first, ticked])), first))).toEqual(['completed:a', 'in_progress:b', 'pending:c'])
    const later = todo('t3', [['a', 'completed'], ['b', 'completed'], ['c', 'in_progress']])
    const h = history(reply('r1', [first, ticked]), question('q'), reply('r2', [later]))
    expect(contents(taskListCardItems(h, first))).toEqual(['completed:a', 'completed:b', 'in_progress:c'])
  })

  it('follows items renamed, added and dropped while one carries over, without the dropped ones', () => {
    const reshaped = todo('t2', [['a', 'completed'], ['b (renamed)', 'in_progress'], ['d', 'pending']])
    expect(contents(taskListCardItems(history(reply('r1', [first, reshaped])), first))).toEqual(['completed:a', 'in_progress:b (renamed)', 'pending:d'])
  })

  it('stops at a replacement, keeping the last state its own list had; the replacement follows its own list', () => {
    const ticked = todo('t2', [['a', 'completed'], ['b', 'in_progress'], ['c', 'pending']])
    const replaced = todo('t3', [['x', 'in_progress'], ['y', 'pending']])
    const onward = todo('t4', [['x', 'completed'], ['y', 'in_progress']])
    const h = history(reply('r1', [first, ticked]), reply('r2', [replaced, onward]))
    expect(contents(taskListCardItems(h, first))).toEqual(['completed:a', 'in_progress:b', 'pending:c'])
    expect(contents(taskListCardItems(h, replaced))).toEqual(['completed:x', 'in_progress:y'])
  })

  it('stops at an emptied list, and does not take up the list written after it', () => {
    const ticked = todo('t2', [['a', 'completed'], ['b', 'pending'], ['c', 'pending']])
    const again = todo('t4', [['a', 'completed'], ['b', 'completed'], ['c', 'completed']])
    const h = history(reply('r1', [first, ticked, todo('t3', []), again]))
    expect(contents(taskListCardItems(h, first))).toEqual(['completed:a', 'pending:b', 'pending:c'])
    expect(contents(taskListCardItems(h, again))).toEqual(['completed:a', 'completed:b', 'completed:c'])
  })

  it('is not moved by a call still streaming, a failed call or a sub-agent\'s call', () => {
    const streaming = todo('t2', [['a', 'completed'], ['b', 'completed'], ['c', 'completed']], { status: 'running' })
    const failed = todo('t3', [['a', 'completed'], ['b', 'completed'], ['c', 'completed']], { status: 'failed', isSuccess: false })
    const sub = todo('t4', [['a', 'completed'], ['b', 'completed'], ['c', 'completed']], { parentId: 'agent' })
    const h = history(reply('r1', [first]), streamingReply('r2', [failed, sub, streaming]))
    expect(contents(taskListCardItems(h, first))).toEqual(['pending:a', 'pending:b', 'pending:c'])
    // Once that call finished, it does
    const done = history(reply('r1', [first]), streamingReply('r2', [{ ...streaming, status: 'completed' }]))
    expect(contents(taskListCardItems(done, first))).toEqual(['completed:a', 'completed:b', 'completed:c'])
  })

  it('shows what a call outside the history wrote: a failed call, a sub-agent\'s', () => {
    const failed = todo('t2', [['z', 'pending']], { status: 'failed', isSuccess: false })
    expect(contents(taskListCardItems(history(reply('r1', [first, failed])), failed))).toEqual(['pending:z'])
  })
})
