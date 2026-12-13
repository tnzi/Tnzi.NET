/**
 * What a turn changed in files, worked out from its tool calls alone (no repository is read).
 *
 * Each completed call that edits files gives its edits from the first source it has:
 *  1. what the CLI reported (`ToolCallInfo.fileChanges`): claude's `structuredPatch` as hunks with real line
 *     numbers, an ACP `diff` block as the old and new text (diffed here, numbered from line 1);
 *  2. an `apply_patch` text in its arguments (Codex): `*** Add File`, `*** Update File` (with `*** Move to`),
 *     `*** Delete File` sections and their `@@` hunks, without line numbers;
 *  3. the arguments of `Edit` / `MultiEdit` (old and new strings, diffed here) and `Write` (all of it added),
 *     without line numbers.
 * A failed or unfinished call changed nothing. Counts are the sum over the turn's edits of the lines each added and
 * removed: a turn that edits each file once counts as `git diff --stat` does; lines edited twice count twice.
 */
import type { ToolCallInfo } from './useChat'

export type DiffLineKind = 'context' | 'add' | 'remove'

export interface DiffLine {
  readonly kind: DiffLineKind
  readonly text: string
  /** The line's number in the old file; null for an added line or when the source gave no numbers. */
  readonly oldNumber: number | null
  /** The line's number in the new file; null for a removed line or when the source gave no numbers. */
  readonly newNumber: number | null
}

export interface DiffHunk {
  /** First line of the range in the old and the new file; null when the source gave no numbers. */
  readonly oldStart: number | null
  readonly newStart: number | null
  readonly lines: readonly DiffLine[]
}

export type FileEditKind = 'create' | 'update' | 'delete'

/** What one call did to one file. */
export interface FileEdit {
  readonly path: string
  /** The path it had before, when the call moved it. */
  readonly oldPath: string | null
  readonly kind: FileEditKind | null
  readonly hunks: readonly DiffHunk[]
  readonly added: number
  readonly removed: number
  /** The server left part of the change out (its caps), so the counts and lines are short. */
  readonly truncated: boolean
  readonly toolCallId: string | null
  /** Where the edit was read from: the CLI's report, a patch text, or the tool's arguments. */
  readonly source: 'reported' | 'patch' | 'arguments'
}

/** One file of a turn's changes. */
export interface TurnFileChange {
  /** Its path now. */
  readonly path: string
  /** The path it had before the turn, when the turn moved it. */
  readonly oldPath: string | null
  /** `create` when the turn created it, `delete` when it deleted it last, else `update`. */
  readonly kind: FileEditKind
  readonly added: number
  readonly removed: number
  /** How many edits the turn made to it. */
  readonly edits: number
}

export interface TurnChanges {
  /** The files in the order the turn first touched them. */
  readonly files: readonly TurnFileChange[]
  readonly added: number
  readonly removed: number
}

/** The most lines and characters of diff shown for one file of a turn. */
export const FILE_DIFF_MAX_LINES = 2000
export const FILE_DIFF_MAX_CHARS = 96_000

const bareName = (name: string | null | undefined): string => {
  const raw = name ?? ''
  const separator = raw.lastIndexOf('__')
  return separator >= 0 ? raw.slice(separator + 2) : raw
}

const asRecord = (value: unknown): Record<string, unknown> | null =>
  value && typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>) : null

const splitLines = (text: string): string[] => {
  if (text.length === 0) return []
  const lines = text.replace(/\r\n/g, '\n').split('\n')
  if (lines[lines.length - 1] === '') lines.pop()
  return lines
}

/** A call that finished and did not fail. */
export function callCompleted(call: ToolCallInfo): boolean {
  if (call.status) return call.status === 'completed'
  return call.isSuccess !== false && (call.isSuccess != null || call.durationMs != null)
}

/* ---------- line diff ---------- */

type Op = { kind: DiffLineKind; text: string }

/** Most cells of the longest-common-subsequence table; past it the middle is shown as removed then added. */
const LCS_MAX_CELLS = 1_000_000

function diffOps(before: readonly string[], after: readonly string[]): Op[] {
  let start = 0
  while (start < before.length && start < after.length && before[start] === after[start]) start += 1
  let endBefore = before.length
  let endAfter = after.length
  while (endBefore > start && endAfter > start && before[endBefore - 1] === after[endAfter - 1]) {
    endBefore -= 1
    endAfter -= 1
  }
  const a = before.slice(start, endBefore)
  const b = after.slice(start, endAfter)
  const middle: Op[] = []
  if (a.length * b.length > LCS_MAX_CELLS || a.length === 0 || b.length === 0) {
    for (const text of a) middle.push({ kind: 'remove', text })
    for (const text of b) middle.push({ kind: 'add', text })
  } else {
    // lengths[i][j]: longest common subsequence of a[i..] and b[j..]
    const width = b.length + 1
    const lengths = new Uint32Array((a.length + 1) * width)
    for (let i = a.length - 1; i >= 0; i -= 1) {
      for (let j = b.length - 1; j >= 0; j -= 1) {
        lengths[i * width + j] = a[i] === b[j]
          ? lengths[(i + 1) * width + j + 1]! + 1
          : Math.max(lengths[(i + 1) * width + j]!, lengths[i * width + j + 1]!)
      }
    }
    let i = 0
    let j = 0
    while (i < a.length && j < b.length) {
      if (a[i] === b[j]) {
        middle.push({ kind: 'context', text: a[i]! })
        i += 1
        j += 1
      } else if (lengths[(i + 1) * width + j]! >= lengths[i * width + j + 1]!) {
        middle.push({ kind: 'remove', text: a[i]! })
        i += 1
      } else {
        middle.push({ kind: 'add', text: b[j]! })
        j += 1
      }
    }
    for (; i < a.length; i += 1) middle.push({ kind: 'remove', text: a[i]! })
    for (; j < b.length; j += 1) middle.push({ kind: 'add', text: b[j]! })
  }
  return [
    ...before.slice(0, start).map((text) => ({ kind: 'context' as const, text })),
    ...middle,
    ...before.slice(endBefore).map((text) => ({ kind: 'context' as const, text })),
  ]
}

/**
 * The hunks that turn `before` into `after`, with `context` unchanged lines around each change (all of them with
 * `Infinity`). `numbered` gives line numbers counted from 1 (the texts are whole files); otherwise they are null.
 */
export function diffLines(before: string, after: string, options: { context?: number; numbered?: boolean } = {}): DiffHunk[] {
  const context = options.context ?? 3
  const numbered = options.numbered ?? true
  const ops = diffOps(splitLines(before), splitLines(after))
  const changed = ops.map((op) => op.kind !== 'context')
  if (!changed.some(Boolean)) return []

  const keep = ops.map((_, index) => {
    for (let k = Math.max(0, index - context); k <= Math.min(ops.length - 1, index + context); k += 1) {
      if (changed[k]) return true
    }
    return false
  })

  const hunks: DiffHunk[] = []
  let oldLine = 1
  let newLine = 1
  let current: { oldStart: number; newStart: number; lines: DiffLine[] } | null = null
  ops.forEach((op, index) => {
    if (keep[index]) {
      current ??= { oldStart: oldLine, newStart: newLine, lines: [] }
      current.lines.push({
        kind: op.kind,
        text: op.text,
        oldNumber: numbered && op.kind !== 'add' ? oldLine : null,
        newNumber: numbered && op.kind !== 'remove' ? newLine : null,
      })
    } else if (current) {
      hunks.push(current)
      current = null
    }
    if (op.kind !== 'add') oldLine += 1
    if (op.kind !== 'remove') newLine += 1
  })
  if (current) hunks.push(current)
  return numbered ? hunks : hunks.map((hunk) => ({ ...hunk, oldStart: null, newStart: null }))
}

/** Lines that start with ' ', '+' or '-' as diff lines, numbered from the given starts (null: unnumbered). */
function prefixedLines(lines: readonly string[], oldStart: number | null, newStart: number | null): DiffLine[] {
  let oldLine = oldStart
  let newLine = newStart
  const result: DiffLine[] = []
  for (const raw of lines) {
    const sign = raw[0]
    if (sign === '\\') continue // "\ No newline at end of file"
    const kind: DiffLineKind = sign === '+' ? 'add' : sign === '-' ? 'remove' : 'context'
    result.push({
      kind,
      text: sign === '+' || sign === '-' || sign === ' ' ? raw.slice(1) : raw,
      oldNumber: kind !== 'add' ? oldLine : null,
      newNumber: kind !== 'remove' ? newLine : null,
    })
    if (kind !== 'add' && oldLine != null) oldLine += 1
    if (kind !== 'remove' && newLine != null) newLine += 1
  }
  return result
}

const count = (hunks: readonly DiffHunk[], kind: DiffLineKind): number =>
  hunks.reduce((sum, hunk) => sum + hunk.lines.filter((line) => line.kind === kind).length, 0)

/* ---------- apply_patch ---------- */

export interface PatchFile {
  readonly path: string
  readonly oldPath: string | null
  readonly kind: FileEditKind
  readonly hunks: readonly DiffHunk[]
}

/**
 * The files of an `apply_patch` text (`*** Begin Patch` ... `*** End Patch`). Added files are all added lines; an update's
 * `@@` hunks have no line numbers (the format gives none).
 */
export function parseApplyPatch(text: string): PatchFile[] {
  const files: PatchFile[] = []
  let file: { path: string; oldPath: string | null; kind: FileEditKind; hunks: string[][] } | null = null
  let hunk: string[] | null = null
  const close = () => {
    if (!file) return
    files.push({
      path: file.path,
      oldPath: file.oldPath,
      kind: file.kind,
      hunks: file.hunks.filter((lines) => lines.length > 0).map((lines) => ({
        oldStart: null,
        newStart: null,
        lines: prefixedLines(lines, null, null),
      })),
    })
    file = null
    hunk = null
  }
  for (const line of text.replace(/\r\n/g, '\n').split('\n')) {
    const header = /^\*\*\* (Add|Update|Delete) File: (.+)$/.exec(line)
    if (header) {
      close()
      const kind: FileEditKind = header[1] === 'Add' ? 'create' : header[1] === 'Delete' ? 'delete' : 'update'
      hunk = []
      file = { path: header[2]!.trim(), oldPath: null, kind, hunks: [hunk] }
      continue
    }
    if (!file) continue
    const move = /^\*\*\* Move to: (.+)$/.exec(line)
    if (move) {
      file.oldPath = file.path
      file.path = move[1]!.trim()
      continue
    }
    if (line.startsWith('*** ')) {
      // *** End Patch, *** End of File
      if (line.startsWith('*** End Patch')) close()
      continue
    }
    if (line.startsWith('@@')) {
      hunk = []
      file.hunks.push(hunk)
      continue
    }
    if (file.kind === 'create') hunk?.push(line.startsWith('+') ? line : `+${line}`)
    else if (file.kind === 'update' && /^[ +-]/.test(line)) hunk?.push(line)
  }
  close()
  return files
}

/** The `apply_patch` text in a call's arguments, wherever the CLI put it. */
function patchText(input: unknown): string | null {
  const isPatch = (value: unknown): value is string => typeof value === 'string' && value.trimStart().startsWith('*** Begin Patch')
  if (isPatch(input)) return input
  const record = asRecord(input)
  if (!record) return null
  for (const key of ['input', 'patch']) {
    if (isPatch(record[key])) return record[key] as string
  }
  const command = record.command
  if (Array.isArray(command)) return (command.find(isPatch) as string | undefined) ?? null
  return null
}

/* ---------- per call ---------- */

/** The files one call changed, from the first source it has (see the module comment); empty when it changed none. */
export function toolCallFileEdits(call: ToolCallInfo): FileEdit[] {
  if (!callCompleted(call)) return []
  const toolCallId = call.id ?? null

  if (call.fileChanges?.length) {
    return call.fileChanges.map((change) => {
      const hunks: DiffHunk[] = change.hunks?.length
        ? change.hunks.map((h) => ({
            oldStart: h.oldStart,
            newStart: h.newStart,
            lines: prefixedLines(h.lines ?? [], h.oldStart, h.newStart),
          }))
        : diffLines(change.oldText ?? '', change.newText ?? '')
      return {
        path: change.path,
        oldPath: change.oldPath ?? null,
        kind: (change.kind === 'create' || change.kind === 'update' || change.kind === 'delete') ? change.kind : null,
        hunks,
        added: count(hunks, 'add'),
        removed: count(hunks, 'remove'),
        truncated: change.truncated === true,
        toolCallId,
        source: 'reported' as const,
      }
    })
  }

  const patch = patchText(call.input)
  if (patch) {
    return parseApplyPatch(patch).map((file) => ({
      ...file,
      added: count(file.hunks, 'add'),
      removed: count(file.hunks, 'remove'),
      truncated: false,
      toolCallId,
      source: 'patch' as const,
    }))
  }

  const input = asRecord(call.input)
  if (!input) return []
  // A call that names no file still changed lines (counted on its run's line); it is not listed as a file
  const path = typeof input.file_path === 'string' ? input.file_path : typeof input.path === 'string' ? input.path : ''
  const fromArguments = (hunks: DiffHunk[], kind: FileEditKind | null): FileEdit[] => [{
    path,
    oldPath: null,
    kind,
    hunks,
    added: count(hunks, 'add'),
    removed: count(hunks, 'remove'),
    truncated: false,
    toolCallId,
    source: 'arguments',
  }]
  const unnumbered = { context: Number.POSITIVE_INFINITY, numbered: false }
  switch (bareName(call.name)) {
    case 'Edit':
      return fromArguments(diffLines(String(input.old_string ?? ''), String(input.new_string ?? ''), unnumbered), 'update')
    case 'MultiEdit': {
      const edits = Array.isArray(input.edits) ? input.edits : []
      return fromArguments(
        edits.flatMap((edit) => {
          const e = asRecord(edit) ?? {}
          return diffLines(String(e.old_string ?? ''), String(e.new_string ?? ''), unnumbered)
        }),
        'update',
      )
    }
    case 'Write':
      return fromArguments(diffLines('', String(input.content ?? ''), unnumbered), null)
    default:
      return []
  }
}

/* ---------- per turn ---------- */

/** What a turn's calls (the sub-agents' too) changed, file by file, a moved file under its new path. */
export function turnFileChanges(toolCalls: readonly ToolCallInfo[] | null | undefined): TurnChanges {
  const files: Array<{ path: string; oldPath: string | null; kind: FileEditKind; added: number; removed: number; edits: number }> = []
  const byPath = new Map<string, (typeof files)[number]>()
  for (const call of toolCalls ?? []) {
    for (const edit of toolCallFileEdits(call)) {
      if (!edit.path) continue
      const from = edit.oldPath && byPath.get(edit.oldPath)
      let entry = from || byPath.get(edit.path)
      if (!entry) {
        entry = { path: edit.path, oldPath: edit.oldPath, kind: edit.kind === 'create' ? 'create' : 'update', added: 0, removed: 0, edits: 0 }
        files.push(entry)
      }
      if (from && edit.oldPath) {
        byPath.delete(edit.oldPath)
        entry.oldPath ??= entry.kind === 'create' ? null : edit.oldPath
        entry.path = edit.path
      }
      byPath.set(edit.path, entry)
      if (edit.kind === 'delete') entry.kind = 'delete'
      else if (entry.kind === 'delete') entry.kind = 'update'
      entry.added += edit.added
      entry.removed += edit.removed
      entry.edits += 1
    }
  }
  const result = files.filter((file) => file.edits > 0).map((file) => ({ ...file }))
  return {
    files: result,
    added: result.reduce((sum, file) => sum + file.added, 0),
    removed: result.reduce((sum, file) => sum + file.removed, 0),
  }
}

/**
 * Every edit the turn made to one file (named by its path now, as `turnFileChanges` gives it; edits under the names it
 * had before count too), in order, cut to `FILE_DIFF_MAX_LINES` lines and `FILE_DIFF_MAX_CHARS` characters.
 * `truncated` says lines were left out here or by the server.
 */
export function fileEditsInTurn(
  toolCalls: readonly ToolCallInfo[] | null | undefined,
  path: string,
  limits: { maxLines?: number; maxChars?: number } = {},
): { edits: FileEdit[]; truncated: boolean } {
  const maxLines = limits.maxLines ?? FILE_DIFF_MAX_LINES
  const maxChars = limits.maxChars ?? FILE_DIFF_MAX_CHARS
  const all = (toolCalls ?? []).flatMap(toolCallFileEdits)

  // The names the file had: walk the moves back from its name now
  const names = new Set([path])
  for (let i = all.length - 1; i >= 0; i -= 1) {
    const edit = all[i]!
    if (edit.oldPath && names.has(edit.path)) names.add(edit.oldPath)
  }

  let lines = 0
  let chars = 0
  let full = false
  const edits: FileEdit[] = []
  const mine = all.filter((edit) => names.has(edit.path))
  for (const edit of mine) {
    const hunks: DiffHunk[] = []
    for (const hunk of edit.hunks) {
      const kept: DiffLine[] = []
      for (const line of hunk.lines) {
        if (lines >= maxLines || chars + line.text.length > maxChars) {
          full = true
          break
        }
        kept.push(line)
        lines += 1
        chars += line.text.length
      }
      if (kept.length) hunks.push({ ...hunk, lines: kept })
      if (full) break
    }
    if (hunks.length || !full) edits.push({ ...edit, hunks })
    if (full) break
  }
  return { edits, truncated: full || edits.some((edit) => edit.truncated) }
}
