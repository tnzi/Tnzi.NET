import { describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import {
  collectTasks,
  countTasks,
  findToolCall,
  findToolCallOwner,
  formatTaskDuration,
  isBackgroundCommand,
  isSubAgentCall,
  mergeTaskCalls,
  mergeTaskDetail,
  mergeToolCall,
  replyToolCalls,
  subAgentSteps,
  taskActivity,
  taskCommand,
  taskElapsedMs,
  taskExitCode,
  taskKind,
  taskStatus,
  taskTimeline,
  taskTitle,
  taskToolCount,
  upsertToolCalls,
} from '../../src/headless/cli-tasks'
import { useNow } from '../../src/headless/useNow'
import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat'

const agent = (id: string, patch: Partial<ToolCallInfo> = {}, task: ToolCallInfo['task'] = {}): ToolCallInfo => ({
  id,
  name: 'Agent',
  status: 'completed',
  textOffset: 0,
  ...patch,
  task: { kind: 'agent', status: 'running', steps: [], ...task },
})

const command = (id: string, task: ToolCallInfo['task'] = {}, input: unknown = { command: 'pnpm test' }): ToolCallInfo => ({
  id,
  name: 'Bash',
  status: 'completed',
  textOffset: 0,
  input,
  task: { kind: 'command', background: true, status: 'running', ...task },
})

const call = (id: string, parentId?: string, patch: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id,
  name: 'Read',
  status: 'completed',
  ...(parentId ? { parentId } : { textOffset: 0 }),
  ...patch,
})

const message = (id: string, toolCalls: ToolCallInfo[]): ChatMessage => ({
  id,
  role: 'assistant',
  content: '',
  createdAt: '2026-11-09T15:00:00Z',
  toolCalls,
})

describe('kinds of task', () => {
  it('tells a sub-agent from a background command and from a command run in place', () => {
    expect(isSubAgentCall(agent('a'))).toBe(true)
    expect(isSubAgentCall(command('b'))).toBe(false)
    expect(isBackgroundCommand(command('b'))).toBe(true)
    expect(isBackgroundCommand(command('c', { background: false }))).toBe(false)
    expect(isBackgroundCommand(call('d'))).toBe(false)
    // An entry stored before tasks had a kind is a sub-agent when it reads like one
    expect(isSubAgentCall({ ...call('e'), task: { agentType: 'Explore' } })).toBe(true)
  })

  it('normalises the status and names a task by its description, type or command', () => {
    expect(taskStatus({ status: 'completed' })).toBe('completed')
    expect(taskStatus({ status: 'something-new' })).toBe('running')
    expect(taskStatus(null)).toBe('running')
    expect(taskTitle(agent('a', {}, { description: ' Survey ', agentType: 'Explore' }))).toBe('Survey')
    expect(taskTitle(agent('a', {}, { agentType: 'Explore' }))).toBe('Explore')
    expect(taskTitle(command('b', {}, { command: 'pnpm build --watch' }))).toBe('pnpm build --watch')
    expect(taskTitle(call('c'))).toBe('')
  })
})

describe('a sub-agent’s own view', () => {
  it('keeps the calls a sub-agent made out of the reply, unless their dispatch is not in it', () => {
    const calls = [agent('a'), call('r1', 'a'), call('main'), call('orphan', 'elsewhere')]

    expect(replyToolCalls(calls).map((c) => c.id)).toEqual(['a', 'main', 'orphan'])
  })

  it('reads its steps in order: text, runs of calls, a nested sub-agent, and calls its steps do not list', () => {
    const outer = agent('a', {}, {
      steps: [
        { type: 'tool', toolCallId: 'r1' },
        { type: 'tool', toolCallId: 'r2' },
        { type: 'text', text: 'Notes.' },
        { type: 'tool', toolCallId: 'b' },
        { type: 'text', text: '  ' },
      ],
    })
    const calls = [outer, call('r1', 'a'), call('r2', 'a'), agent('b', { parentId: 'a', textOffset: null }), call('late', 'a')]

    const steps = subAgentSteps(outer, calls)

    expect(steps.map((s) => s.kind)).toEqual(['tools', 'text', 'sub-agent', 'tools'])
    expect(steps[0]).toMatchObject({ toolCalls: [{ id: 'r1' }, { id: 'r2' }] })
    expect(steps[2]).toMatchObject({ toolCall: { id: 'b' } })
    expect(steps[3]).toMatchObject({ toolCalls: [{ id: 'late' }] })
  })

  it('counts tool calls as reported, else the calls under it', () => {
    expect(taskToolCount(agent('a', {}, { toolUseCount: 5 }), [])).toBe(5)
    expect(taskToolCount(agent('a'), [call('r1', 'a'), call('r2', 'a'), call('x')])).toBe(2)
  })
})

describe('time', () => {
  it('counts a running task from its start and a finished one by what was reported', () => {
    const start = Date.parse('2026-11-09T15:00:00Z')
    expect(taskElapsedMs({ status: 'running', startedAt: '2026-11-09T15:00:00Z', durationMs: 2000 }, start + 18_000)).toBe(18_000)
    expect(taskElapsedMs({ status: 'running', startedAt: '2026-11-09T15:00:00Z', durationMs: 90_000 }, start + 65_000)).toBe(90_000)
    expect(taskElapsedMs({ status: 'completed', startedAt: '2026-11-09T15:00:00Z', durationMs: 4200 }, start + 999_999)).toBe(4200)
    expect(taskElapsedMs({ status: 'running' }, start)).toBeNull()
    expect(taskElapsedMs(null)).toBeNull()
  })

  it('says it short enough for the end of a row', () => {
    expect(formatTaskDuration(18_400)).toBe('18s')
    expect(formatTaskDuration(372_000)).toBe('6m')
    expect(formatTaskDuration(3_720_000)).toBe('1h 02m')
    expect(formatTaskDuration(null)).toBe('')
    expect(formatTaskDuration(-1)).toBe('')
  })

  it('ticks once a second while active, and stops', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-11-09T15:00:00Z'))
    const active = ref(true)
    const scope = effectScope()
    const now = scope.run(() => useNow(() => active.value))!

    vi.advanceTimersByTime(3_000)
    expect(now.value).toBe(Date.parse('2026-11-09T15:00:03Z'))

    active.value = false
    await nextTick()
    vi.advanceTimersByTime(5_000)
    expect(now.value).toBe(Date.parse('2026-11-09T15:00:03Z'))
    scope.stop()
    vi.useRealTimers()
  })
})

describe('merging reports', () => {
  it('lets values win, extends steps, and keeps an outcome', () => {
    const older = { status: 'completed', description: 'Survey', steps: [{ type: 'tool', toolCallId: 'r1' }] }

    expect(mergeTaskDetail(older, { status: 'running', activity: 'late', steps: [{ type: 'text', text: 'More.' }] })).toEqual({
      status: 'completed',
      description: 'Survey',
      activity: 'late',
      steps: [{ type: 'tool', toolCallId: 'r1' }, { type: 'text', text: 'More.' }],
    })
    expect(mergeTaskDetail({ status: 'running', steps: [{ type: 'tool', toolCallId: 'r1' }] }, {
      status: 'completed',
      model: 'claude-haiku-5-5',
      steps: [{ type: 'tool', toolCallId: 'r1' }, { type: 'tool', toolCallId: 'r2' }],
    })).toMatchObject({ status: 'completed', model: 'claude-haiku-5-5', steps: [{ toolCallId: 'r1' }, { toolCallId: 'r2' }] })
    expect(mergeTaskDetail(null, { status: 'running' })).toEqual({ status: 'running' })
    expect(mergeTaskDetail({ status: 'running' }, null)).toEqual({ status: 'running' })
  })

  it('lets a stand-in update bring only the task’s state', () => {
    const real = agent('a', { input: { prompt: 'x' }, textOffset: 12 })
    const standIn: ToolCallInfo = { id: 'a', name: '', status: 'running', textOffset: 0, task: { status: 'completed', result: 'Done.' } }

    const merged = mergeToolCall(real, standIn)

    expect(merged).toMatchObject({ name: 'Agent', status: 'completed', textOffset: 12, input: { prompt: 'x' } })
    expect(merged.task).toMatchObject({ status: 'completed', result: 'Done.', kind: 'agent' })
    expect(upsertToolCalls([real], [call('r1', 'a')]).map((c) => c.id)).toEqual(['a', 'r1'])
  })

  it('finds the message an update belongs to, by its id or its dispatch', () => {
    const messages = [message('m1', [agent('a'), call('r1', 'a')]), message('m2', [call('x')])]

    expect(findToolCallOwner(messages, call('r2', 'a'), 'm2')?.id).toBe('m1')
    expect(findToolCallOwner(messages, agent('a'), 'm2')?.id).toBe('m1')
    expect(findToolCallOwner(messages, call('y'), 'm2')).toBeNull()
    expect(findToolCallOwner(messages, call('x'), 'm2')).toBeNull()
    expect(findToolCall(messages, 'r1')).toMatchObject({ message: { id: 'm1' }, toolCall: { id: 'r1' } })
    expect(findToolCall(messages, 'nope')).toBeNull()
  })

  it('folds a stand-in from a later message into the call where the task was started', () => {
    const standIn: ToolCallInfo = {
      id: 'a', name: '', status: 'running', textOffset: 3,
      task: { status: 'completed', result: 'Report.', steps: [{ type: 'tool', toolCallId: 'r2' }] },
    }
    const messages = [
      message('m1', [agent('a', {}, { background: true, steps: [{ type: 'tool', toolCallId: 'r1' }] }), call('r1', 'a')]),
      message('m2', [call('main'), standIn, call('r2', 'a')]),
    ]

    const merged = mergeTaskCalls(messages)

    expect(merged[1]!.toolCalls!.map((c) => c.id)).toEqual(['main'])
    expect(merged[0]!.toolCalls!.map((c) => c.id)).toEqual(['a', 'r1', 'r2'])
    expect(merged[0]!.toolCalls![0]!.task).toMatchObject({
      status: 'completed', result: 'Report.', background: true,
      steps: [{ toolCallId: 'r1' }, { toolCallId: 'r2' }],
    })
    expect(mergeTaskCalls([messages[1]!])[0]).toBe(messages[1])
  })
})

describe('a background command that reports progress in a later run', () => {
  // The real call, as the run that started the command stored it
  const started = (): ToolCallInfo => command('toolu_srv', {
    taskId: 'srv', description: 'npm run dev', startedAt: '2026-11-09T15:00:00Z', steps: [],
  }, { command: 'npm run dev', run_in_background: true })

  it('stays a background command, started when it started, whatever a stand-in says', () => {
    // A stand-in stored by an older backend, which wrote what it did not know as `background: false` and the progress frame's time
    const standIn: ToolCallInfo = {
      id: 'toolu_srv', name: '', status: 'running', textOffset: 0,
      task: { taskId: 'srv', background: false, status: 'running', startedAt: '2026-11-09T16:30:00Z', activity: 'Compiling', steps: [] },
    }

    const merged = mergeToolCall(started(), standIn)

    expect(merged.task).toMatchObject({ background: true, startedAt: '2026-11-09T15:00:00Z', activity: 'Compiling' })
    expect(isBackgroundCommand(merged)).toBe(true)
  })

  it('stays listed and stoppable after the stand-in is folded in (the stand-in as the backend writes it now)', () => {
    // Unknown facts are absent on the wire: no `background`, no `startedAt`
    const standIn: ToolCallInfo = {
      id: 'toolu_srv', name: '', status: 'running', textOffset: 0,
      task: { taskId: 'srv', status: 'running', activity: 'Compiling', durationMs: 61000, steps: [] },
    }
    const messages = [message('m1', [started()]), message('m2', [call('main'), standIn])]

    const tasks = collectTasks(mergeTaskCalls(messages))

    expect(tasks.map((t) => [t.id, t.messageId, t.kind, t.status])).toEqual([['toolu_srv', 'm1', 'command', 'running']])
    expect(tasks[0]!.detail).toMatchObject({ taskId: 'srv', background: true, startedAt: '2026-11-09T15:00:00Z', activity: 'Compiling' })
  })

  it('keeps the earliest start of two reports, and a known start over none', () => {
    expect(mergeTaskDetail({ startedAt: '2026-11-09T15:00:00Z' }, { startedAt: '2026-11-09T16:30:00Z' })?.startedAt).toBe('2026-11-09T15:00:00Z')
    expect(mergeTaskDetail({ startedAt: '2026-11-09T16:30:00Z' }, { startedAt: '2026-11-09T15:00:00Z' })?.startedAt).toBe('2026-11-09T15:00:00Z')
    expect(mergeTaskDetail({}, { startedAt: '2026-11-09T16:30:00Z' })?.startedAt).toBe('2026-11-09T16:30:00Z')
    expect(mergeTaskDetail({ background: false }, { background: true })?.background).toBe(true)
  })
})

describe('a conversation’s tasks', () => {
  it('lists sub-agents and background commands in order, nested ones after the one that dispatched them', () => {
    const messages = [
      message('m1', [
        command('c1', { status: 'completed' }),
        agent('a', {}, { description: 'Outer', status: 'completed' }),
        agent('b', { parentId: 'a' }, { description: 'Inner' }),
        call('r', 'a'),
        command('fg', { background: false }),
      ]),
      message('m2', [agent('c', {}, { description: 'Later', status: 'failed' })]),
    ]

    expect(collectTasks(messages).map((e) => [e.id, e.messageId, e.kind, e.depth, e.status])).toEqual([
      ['c1', 'm1', 'command', 0, 'completed'],
      ['a', 'm1', 'agent', 0, 'completed'],
      ['b', 'm1', 'agent', 1, 'running'],
      ['c', 'm2', 'agent', 0, 'failed'],
    ])
  })
})

describe('tasks the list used to miss', () => {
  it('lists a background task of another kind than command, as a command', () => {
    const shell: ToolCallInfo = {
      id: 'ps', name: 'PowerShell', status: 'completed', textOffset: 0,
      input: { command: 'dotnet test' },
      task: { kind: 'local_powershell', background: true, status: 'running', description: 'Run the tests' },
    }
    expect(isBackgroundCommand(shell)).toBe(true)
    expect(taskKind(shell)).toBe('command')
    expect(collectTasks([message('m1', [shell])]).map((e) => [e.id, e.kind])).toEqual([['ps', 'command']])
  })

  it('lists a task whose call the CLI never streamed (a nameless entry with nothing named behind it)', () => {
    // A sub-agent's own sub-agent started a background command: the backend has only the task's frames
    const orphan: ToolCallInfo = {
      id: 'toolu_deep', name: '', status: 'running', parentId: 'inner',
      task: { kind: 'command', background: true, status: 'running', description: 'Build dependents and run architecture tests' },
    }
    const entries = collectTasks([
      message('m1', [agent('outer', {}, { description: 'Worker' }), agent('inner', { parentId: 'outer' }, { description: 'Inner' }), orphan]),
    ])
    expect(entries.map((e) => [e.id, e.kind, e.depth])).toEqual([
      ['outer', 'agent', 0],
      ['inner', 'agent', 1],
      ['toolu_deep', 'command', 2],
    ])
    expect(findToolCall([message('m1', [orphan])], 'toolu_deep')?.toolCall).toBe(orphan)
  })

  it('lists a stand-in whose own message is not loaded, but not one whose call is on screen', () => {
    const standIn: ToolCallInfo = { id: 'c1', name: '', task: { kind: 'command', background: true, status: 'running', description: 'Wait for results' } }
    expect(collectTasks([message('m2', [standIn])]).map((e) => e.id)).toEqual(['c1'])
    expect(collectTasks([message('m1', [command('c1')]), message('m2', [standIn])]).map((e) => e.messageId)).toEqual(['m1'])
    expect(findToolCall([message('m1', [command('c1')]), message('m2', [standIn])], 'c1')?.message.id).toBe('m1')
  })

  it('still leaves out commands run in place and stand-ins that only carry a state', () => {
    const progressOnly: ToolCallInfo = { id: 'x', name: '', task: { status: 'stopped' } }
    expect(collectTasks([message('m1', [command('fg', { background: false }), progressOnly])])).toEqual([])
  })
})

describe('what a task shows', () => {
  it('reads the command line and the exit code of a command', () => {
    const done = command('c', { status: 'completed', result: 'Background command "Build" completed (exit code 0)' })
    expect(taskCommand(done)).toBe('pnpm test')
    expect(taskExitCode(done.task)).toBe(0)
    expect(taskExitCode({ result: 'failed (exit code 137)' })).toBe(137)
    expect(taskExitCode({ result: 'stream ended' })).toBeNull()
    expect(taskCommand(command('c', {}, 'not an object'))).toBe('')
  })

  it('says what a running task does now: the CLI\'s activity, else its latest text, never for a finished one', () => {
    expect(taskActivity(agent('a', {}, { activity: 'Running tests' }))).toBe('Running tests')
    expect(taskActivity(agent('a', {}, { steps: [{ type: 'text', text: 'Looking at the build.\nMore.' }, { type: 'tool', toolCallId: 'r' }] }))).toBe('Looking at the build.')
    expect(taskActivity(agent('a', {}, { status: 'completed', activity: 'Running tests' }))).toBe('')
    expect(taskActivity(command('c'))).toBe('')
  })

  it('lays a sub-agent\'s work out one call per step', () => {
    const dispatch = agent('a', {}, { steps: [{ type: 'text', text: 'Start' }, { type: 'tool', toolCallId: 'r1' }, { type: 'tool', toolCallId: 'r2' }, { type: 'tool', toolCallId: 'b' }] })
    const calls = [dispatch, call('r1', 'a'), call('r2', 'a'), agent('b', { parentId: 'a' })]
    expect(taskTimeline(dispatch, calls).map((s) => (s.kind === 'text' ? s.text : `${s.kind}:${s.toolCall.id}`))).toEqual([
      'Start', 'tool:r1', 'tool:r2', 'sub-agent:b',
    ])
  })

  it('counts running and finished tasks', () => {
    const entries = collectTasks([message('m', [command('c1'), command('c2', { status: 'failed' }), agent('a')])])
    expect(countTasks(entries)).toEqual({ running: 2, finished: 1 })
  })
})
