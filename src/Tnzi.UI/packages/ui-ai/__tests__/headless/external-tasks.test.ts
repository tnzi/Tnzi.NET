import { afterEach, describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import {
  countTaskChip,
  EXTERNAL_ATTENTION_TTL_MS,
  externalProgressMs,
  externalTaskDetail,
  externalTaskTone,
  formatTaskChip,
  isExternalDismissible,
  isExternalOpen,
  needsAttention,
  nextExternalExpiry,
  sortExternalTasks,
  useVisibleExternalTasks,
  visibleExternalTasks,
  type ExternalTask,
  type ExternalTaskStatus,
} from '../../src/headless/external-tasks'
import { en } from '../../src/locales/en'
import { zhCn } from '../../src/locales/zh-cn'

const NOW = Date.parse('2026-12-11T17:00:00Z')
const MIN = 60_000
const HOUR = 60 * MIN

const task = (id: string, status: ExternalTaskStatus, minutesAgo: number, extra: Partial<ExternalTask> = {}): ExternalTask => ({
  id,
  kind: 'delegate',
  name: `Session ${id}`,
  title: `Task ${id}`,
  status,
  changedAt: new Date(NOW - minutesAgo * MIN).toISOString(),
  ...extra,
})

const words = (locale: typeof en) => ({
  delegate: locale.tasks.chipDelegate,
  delegates: locale.tasks.chipDelegates,
  command: locale.tasks.chipCommand,
  commands: locale.tasks.chipCommands,
  agent: locale.tasks.chipAgent,
  agents: locale.tasks.chipAgents,
})

describe('external task states', () => {
  it('needs the user only when it waits on them or failed', () => {
    expect((['pending', 'running', 'awaiting', 'answered', 'failed'] as const).map((s) => needsAttention(task('a', s, 0))))
      .toEqual([false, false, true, false, true])
  })

  it('is open while handed over, worked on or waiting on the user', () => {
    expect((['pending', 'running', 'awaiting', 'answered', 'failed'] as const).map((s) => isExternalOpen(task('a', s, 0))))
      .toEqual([true, true, true, false, false])
  })

  it('may be cleared once it needs the user or is settled, never while it is delivered or worked on', () => {
    expect((['pending', 'running', 'awaiting', 'answered', 'failed'] as const).map((s) => isExternalDismissible(task('a', s, 0))))
      .toEqual([false, false, true, true, true])
  })
})

describe('order', () => {
  it('puts those that need the user first, then the rest, newest change first within each', () => {
    const sorted = sortExternalTasks([
      task('run-old', 'running', 30),
      task('fail-old', 'failed', 90),
      task('pending-new', 'pending', 1),
      task('await-new', 'awaiting', 5),
      task('answered', 'answered', 10),
    ])
    expect(sorted.map((t) => t.id)).toEqual(['await-new', 'fail-old', 'pending-new', 'answered', 'run-old'])
  })

  it('takes epoch ms as well as ISO, puts an unreadable time last in its group, and leaves the input alone', () => {
    const input = [
      task('bad', 'running', 0, { changedAt: 'not a date' }),
      task('ms', 'running', 0, { changedAt: NOW - 2 * MIN }),
      task('iso', 'running', 1),
    ]
    const copy = [...input]
    expect(sortExternalTasks(input).map((t) => t.id)).toEqual(['iso', 'ms', 'bad'])
    expect(input).toEqual(copy)
  })
})

describe('the 4-hour attention window', () => {
  it('leaves out an entry that needs the user 4 hours after its last change, and keeps the rest', () => {
    const shown = visibleExternalTasks([
      task('fail-fresh', 'failed', 4 * 60),
      task('fail-stale', 'failed', 4 * 60 + 1),
      task('await-stale', 'awaiting', 5 * 60),
      task('run-old', 'running', 24 * 60),
      task('answered-old', 'answered', 24 * 60),
    ], NOW)
    expect(shown.map((t) => t.id)).toEqual(['fail-fresh', 'run-old', 'answered-old'])
  })

  it('takes another window, and keeps an entry whose time does not parse', () => {
    const tasks = [task('fail', 'failed', 30), task('bad', 'awaiting', 0, { changedAt: '' })]
    expect(visibleExternalTasks(tasks, NOW, 10 * MIN).map((t) => t.id)).toEqual(['bad'])
    expect(EXTERNAL_ATTENTION_TTL_MS).toBe(4 * HOUR)
  })

  it('says when the next one ages out', () => {
    expect(nextExternalExpiry([task('a', 'failed', 60), task('b', 'awaiting', 30), task('c', 'running', 239)], NOW))
      .toBe(NOW - 60 * MIN + 4 * HOUR)
    expect(nextExternalExpiry([task('a', 'failed', 5 * 60), task('c', 'running', 0)], NOW)).toBeNull()
    expect(nextExternalExpiry(null, NOW)).toBeNull()
  })

  describe('useVisibleExternalTasks', () => {
    afterEach(() => vi.useRealTimers())

    it('drops an entry when its window closes, without a new list', async () => {
      vi.useFakeTimers()
      vi.setSystemTime(NOW)
      const tasks = ref<ExternalTask[]>([task('fail', 'failed', 4 * 60 - 1), task('run', 'running', 0)])
      const scope = effectScope()
      const shown = scope.run(() => useVisibleExternalTasks(() => tasks.value))!
      expect(shown.value.map((t) => t.id)).toEqual(['fail', 'run'])

      vi.advanceTimersByTime(MIN + 1)
      await nextTick()
      expect(shown.value.map((t) => t.id)).toEqual(['run'])

      tasks.value = [...tasks.value, task('await', 'awaiting', 0)]
      await nextTick()
      expect(shown.value.map((t) => t.id)).toEqual(['await', 'run'])
      scope.stop()
      expect(vi.getTimerCount()).toBe(0)
    })
  })
})

describe('the chip', () => {
  const running = [{ kind: 'agent' }, { kind: 'command' }, { kind: 'command' }]

  it('counts the run’s tasks by kind and the outside ones that are under way or need the user', () => {
    const counts = countTaskChip(running, [
      task('p', 'pending', 0),
      task('r', 'running', 0),
      task('w', 'awaiting', 0),
      task('f', 'failed', 0),
      task('a', 'answered', 0),
    ])
    expect(counts).toEqual({ agents: 1, commands: 2, delegates: 4, attention: 2 })
  })

  it('reads "2 delegates · 1 command" in English and "2 个委托 · 1 个命令" in Chinese, leaving out zeros', () => {
    const counts = { agents: 0, commands: 1, delegates: 2, attention: 0 }
    expect(formatTaskChip(counts, words(en))).toBe('2 delegates · 1 command')
    expect(formatTaskChip(counts, words(zhCn))).toBe('2 个委托 · 1 个命令')
    expect(formatTaskChip({ agents: 3, commands: 0, delegates: 1, attention: 1 }, words(en))).toBe('1 delegate · 3 sub-agents')
    expect(formatTaskChip({ agents: 0, commands: 0, delegates: 0, attention: 0 }, words(en))).toBe('')
  })
})

describe('progress, outcome and the product’s own status word', () => {
  const dictionary = (locale: typeof en) => ({ status: locale.tasks.externalStatus, outcome: locale.tasks.externalOutcome })

  it('needs the user when it came out blocked or at a decision of theirs, whatever the status', () => {
    const outcomes = (['done', 'blocked', 'needs-decision', 'declined'] as const)
      .map((kind) => needsAttention(task('a', 'answered', 0, { outcome: { kind } })))
    expect(outcomes).toEqual([false, true, true, false])
    expect(needsAttention(task('a', 'running', 0, { outcome: { kind: 'blocked' } }))).toBe(true)
  })

  it('draws the outcome’s tone over the status’s', () => {
    expect(externalTaskTone(task('a', 'answered', 0))).toBe('success')
    expect(externalTaskTone(task('a', 'answered', 0, { outcome: { kind: 'blocked' } }))).toBe('warning')
    expect(externalTaskTone(task('a', 'answered', 0, { outcome: { kind: 'declined' } }))).toBe('muted')
    expect(externalTaskTone(task('a', 'failed', 0, { outcome: { kind: 'done' } }))).toBe('success')
    expect(externalTaskTone(task('a', 'running', 0))).toBe('accent')
  })

  it('says where it stands by the product’s label, else the outcome, else the status, and why by the outcome’s note', () => {
    expect(externalTaskDetail(task('a', 'answered', 0, { reason: 'old' }), dictionary(en)))
      .toEqual(['Answered', 'Session a', 'old'])
    expect(externalTaskDetail(task('a', 'answered', 0, {
      reason: 'old', outcome: { kind: 'needs-decision', note: '  Pick a region  ' },
    }), dictionary(en))).toEqual(['Needs your decision', 'Session a', 'Pick a region'])
    expect(externalTaskDetail(task('a', 'answered', 0, { outcome: { kind: 'declined' } }), dictionary(zhCn)))
      .toEqual(['已婉拒', 'Session a'])
    expect(externalTaskDetail(task('a', 'running', 0, { statusLabel: 'Reviewing', outcome: { kind: 'blocked' } }), dictionary(en)))
      .toEqual(['Reviewing', 'Session a'])
    expect(externalTaskDetail(task('a', 'running', 0, { statusLabel: '   ' }), dictionary(en))[0]).toBe('In progress')
  })

  it('reads the progress time as epoch ms, NaN without one', () => {
    expect(externalProgressMs(task('a', 'running', 0, { progress: { text: 'x', at: 1_000 } }))).toBe(1_000)
    expect(externalProgressMs(task('a', 'running', 0, { progress: { text: 'x', at: '2026-12-11T17:00:00Z' } }))).toBe(NOW)
    expect(externalProgressMs(task('a', 'running', 0, { progress: { text: 'x' } }))).toBeNaN()
    expect(externalProgressMs(task('a', 'running', 0))).toBeNaN()
  })

  it('counts an answered entry that came out blocked on the chip, as one that needs the user', () => {
    const counts = countTaskChip([], [task('b', 'answered', 0, { outcome: { kind: 'blocked' } }), task('d', 'answered', 0)])
    expect(counts).toEqual({ agents: 0, commands: 0, delegates: 1, attention: 1 })
  })
})
