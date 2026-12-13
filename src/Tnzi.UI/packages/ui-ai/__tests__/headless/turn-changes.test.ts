import { describe, expect, it } from 'vitest'
import {
  diffLines,
  fileEditsInTurn,
  parseApplyPatch,
  toolCallFileEdits,
  turnFileChanges,
} from '../../src/headless/turn-changes'
import type { ToolCallInfo } from '../../src/headless/useChat'

const reported = (id: string, path: string, lines: string[], patch: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id,
  name: 'Edit',
  status: 'completed',
  input: { file_path: path, old_string: 'ignored', new_string: 'ignored too' },
  fileChanges: [{ path, kind: 'update', hunks: [{ oldStart: 10, oldLines: 2, newStart: 10, newLines: 3, lines }] }],
  ...patch,
})

const PATCH = [
  '*** Begin Patch',
  '*** Add File: src/new.ts',
  '+export const a = 1',
  '+export const b = 2',
  '*** Update File: src/old.ts',
  '*** Move to: src/renamed.ts',
  '@@ function f()',
  ' keep',
  '-gone',
  '+come',
  '*** Delete File: src/dead.ts',
  '*** End Patch',
].join('\n')

describe('diffLines', () => {
  it('numbers lines from 1 and keeps three lines of context around a change', () => {
    const before = ['1', '2', '3', '4', '5', '6', '7', '8', '9'].join('\n')
    const after = ['1', '2', '3', '4', 'five', '6', '7', '8', '9'].join('\n')
    const [hunk, ...rest] = diffLines(before, after)
    expect(rest).toEqual([])
    expect(hunk!.oldStart).toBe(2)
    expect(hunk!.lines.map((l) => `${l.kind}:${l.text}:${l.oldNumber ?? '-'}:${l.newNumber ?? '-'}`)).toEqual([
      'context:2:2:2', 'context:3:3:3', 'context:4:4:4', 'remove:5:5:-', 'add:five:-:5', 'context:6:6:6', 'context:7:7:7', 'context:8:8:8',
    ])
  })

  it('gives nothing for equal texts and all-added lines for a new text', () => {
    expect(diffLines('a\nb\n', 'a\r\nb')).toEqual([])
    const [hunk] = diffLines('', 'x\ny\n', { numbered: false })
    expect(hunk!.lines.map((l) => [l.kind, l.newNumber])).toEqual([['add', null], ['add', null]])
  })
})

describe('parseApplyPatch', () => {
  it('reads added, moved and deleted files', () => {
    const files = parseApplyPatch(PATCH)
    expect(files.map((f) => [f.path, f.oldPath, f.kind])).toEqual([
      ['src/new.ts', null, 'create'],
      ['src/renamed.ts', 'src/old.ts', 'update'],
      ['src/dead.ts', null, 'delete'],
    ])
    expect(files[0]!.hunks[0]!.lines.map((l) => l.kind)).toEqual(['add', 'add'])
    expect(files[1]!.hunks[0]!.lines.map((l) => `${l.kind}:${l.text}`)).toEqual(['context:keep', 'remove:gone', 'add:come'])
  })
})

describe('toolCallFileEdits', () => {
  it('prefers what the CLI reported, with its real line numbers', () => {
    const [edit] = toolCallFileEdits(reported('c1', '/w/a.ts', [' x', '-a', '+b', '+c']))
    expect(edit).toMatchObject({ path: '/w/a.ts', added: 2, removed: 1, source: 'reported', toolCallId: 'c1' })
    expect(edit!.hunks[0]!.lines.map((l) => [l.oldNumber, l.newNumber])).toEqual([[10, 10], [11, null], [null, 11], [null, 12]])
  })

  it('diffs a reported old and new text (ACP)', () => {
    const [edit] = toolCallFileEdits({ id: 'a', name: 'edit', status: 'completed', fileChanges: [{ path: 'f', oldText: 'a\nb\n', newText: 'a\nc\n' }] })
    expect(edit).toMatchObject({ added: 1, removed: 1, source: 'reported' })
  })

  it('reads an apply_patch text wherever the CLI put it', () => {
    for (const input of [PATCH, { input: PATCH }, { patch: PATCH }, { command: ['apply_patch', PATCH] }]) {
      expect(toolCallFileEdits({ id: 'p', name: 'shell', status: 'completed', input }).map((e) => e.path))
        .toEqual(['src/new.ts', 'src/renamed.ts', 'src/dead.ts'])
    }
  })

  it('falls back to the Edit, MultiEdit and Write arguments', () => {
    expect(toolCallFileEdits({ id: 'e', name: 'Edit', status: 'completed', input: { file_path: 'a', old_string: 'x\ny', new_string: 'x\nz' } })[0])
      .toMatchObject({ added: 1, removed: 1, source: 'arguments' })
    expect(toolCallFileEdits({ id: 'm', name: 'MultiEdit', status: 'completed', input: { file_path: 'b', edits: [{ old_string: 'a', new_string: 'b' }, { old_string: '', new_string: 'c' }] } })[0])
      .toMatchObject({ added: 2, removed: 1 })
    expect(toolCallFileEdits({ id: 'w', name: 'mcp__x__Write', status: 'completed', input: { file_path: 'c', content: '1\n2\n' } })[0])
      .toMatchObject({ added: 2, removed: 0 })
  })

  it('counts nothing for a failed or unfinished call, or one that edits nothing', () => {
    expect(toolCallFileEdits(reported('f', 'a', ['+x'], { status: 'failed' }))).toEqual([])
    expect(toolCallFileEdits(reported('r', 'a', ['+x'], { status: 'running' }))).toEqual([])
    expect(toolCallFileEdits({ id: 'b', name: 'Bash', status: 'completed', input: { command: 'ls' } })).toEqual([])
  })
})

describe('turnFileChanges', () => {
  it('lists each file once, sub-agent calls included, in the order first touched', () => {
    const calls: ToolCallInfo[] = [
      reported('1', '/w/a.ts', ['-a', '+b']),
      reported('2', '/w/b.ts', ['+x', '+y']),
      reported('3', '/w/a.ts', ['+c'], { parentId: 'agent-1' }),
      { id: '4', name: 'Read', status: 'completed', input: { file_path: '/w/c.ts' } },
    ]
    const changes = turnFileChanges(calls)
    expect(changes.files.map((f) => [f.path, f.added, f.removed, f.edits])).toEqual([['/w/a.ts', 2, 1, 2], ['/w/b.ts', 2, 0, 1]])
    expect([changes.added, changes.removed]).toEqual([4, 1])
  })

  it('follows a moved file to its new name', () => {
    const calls: ToolCallInfo[] = [
      reported('1', 'src/old.ts', ['+first']),
      { id: '2', name: 'apply_patch', status: 'completed', input: PATCH },
    ]
    const changes = turnFileChanges(calls)
    expect(changes.files.map((f) => [f.path, f.oldPath, f.kind])).toEqual([
      ['src/renamed.ts', 'src/old.ts', 'update'],
      ['src/new.ts', null, 'create'],
      ['src/dead.ts', null, 'delete'],
    ])
    expect(changes.files[0]!.added).toBe(2)
  })
})

describe('fileEditsInTurn', () => {
  it('gives every edit of a file, under the names it had too', () => {
    const calls: ToolCallInfo[] = [reported('1', 'src/old.ts', ['+first']), { id: '2', name: 'apply_patch', status: 'completed', input: PATCH }]
    const { edits, truncated } = fileEditsInTurn(calls, 'src/renamed.ts')
    expect(edits.map((e) => e.toolCallId)).toEqual(['1', '2'])
    expect(truncated).toBe(false)
  })

  it('stops at the line and character limits and says so', () => {
    const many = Array.from({ length: 30 }, (_, i) => `+line ${i}`)
    const calls = [reported('1', 'a', many), reported('2', 'a', ['+more'])]
    const byLines = fileEditsInTurn(calls, 'a', { maxLines: 10 })
    expect(byLines.edits).toHaveLength(1)
    expect(byLines.edits[0]!.hunks[0]!.lines).toHaveLength(10)
    expect(byLines.truncated).toBe(true)
    expect(fileEditsInTurn(calls, 'a', { maxChars: 20 }).truncated).toBe(true)
    expect(fileEditsInTurn(calls, 'a').truncated).toBe(false)
  })

  it('passes on what the server cut', () => {
    const call = reported('1', 'a', ['+x'])
    call.fileChanges![0]!.truncated = true
    expect(fileEditsInTurn([call], 'a').truncated).toBe(true)
  })
})
