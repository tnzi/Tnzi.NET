/**
 * Markdown source lines - mapping rendered markdown back to the lines of its source.
 *
 * Two halves:
 *  - `markdownSourceLines`, a markdown-it plugin that writes each block
 *    element's source line range into a `data-source-lines` attribute;
 *  - `sourceLinesOf` / `parseSourceLines`, pure DOM helpers that read those
 *    attributes back from a node, a Range or a Selection.
 *
 * Attribute format: `data-source-lines="START-END"`, 1-based and inclusive,
 * always both numbers (a one-line block is `"12-12"`). The numbers count lines
 * of the exact string handed to markdown-it, so a consumer that rewrites its
 * text before rendering must use line-preserving rewrites (the package's
 * markdown normalizers are) or the numbers no longer match the file.
 * Trailing blank lines a block absorbs (markdown-it gives a list item the blank
 * line after it) are not counted.
 *
 * The rule is gated by the render env, so a shared markdown-it instance can
 * serve renders with and without it: off, it costs one property read per render.
 */

import type { MarkdownIt as MarkdownItInstance } from 'markdown-it';

/** The attribute each annotated block element carries. */
export const SOURCE_LINES_ATTR = 'data-source-lines';

/** The markdown-it render env key that turns annotation on for one render. */
export const SOURCE_LINES_ENV_KEY = 'tnziSourceLines';

/** A 1-based, inclusive range of source lines. */
export interface SourceLineRange {
  start: number;
  end: number;
}

export interface MarkdownSourceLinesOptions {
  /**
   * Annotate every render, whatever its env. Default false: only a render whose
   * env has `[SOURCE_LINES_ENV_KEY]: true` is annotated.
   */
  always?: boolean;
}

/* Rendered as inline text or raw markup, never as an element of their own:
   an attribute on them would be dropped (inline) or never written (html_block). */
const UNANNOTATED_TYPES = new Set(['inline', 'html_block']);

/**
 * markdown-it plugin: give block elements a `data-source-lines` attribute from
 * their token's line map. The fence renderer of this package reads the attribute
 * from the token too; a custom fence renderer must do the same to keep it.
 */
export function markdownSourceLines(md: MarkdownItInstance, options: MarkdownSourceLinesOptions = {}): void {
  const always = options.always === true;
  md.core.ruler.push('tnzi_source_lines', (state) => {
    const env = state.env as Record<string, unknown> | undefined;
    if (!always && env?.[SOURCE_LINES_ENV_KEY] !== true) return;
    // After markdown-it's `normalize` rule: every line break is a single `\n`,
    // and a CRLF or lone CR still counts as one break, so lines match the input.
    const lines = state.src.split('\n');
    const isBlank = (line: number): boolean => /^[ \t]*$/.test(lines[line] ?? '');
    for (const token of state.tokens) {
      if (!token.block || !token.map || token.nesting === -1 || UNANNOTATED_TYPES.has(token.type)) continue;
      const [first, next] = token.map;
      let last = next;
      while (last - 1 > first && isBlank(last - 1)) last -= 1;
      token.attrSet(SOURCE_LINES_ATTR, `${first + 1}-${Math.max(last, first + 1)}`);
    }
  });
}

/** Read a `data-source-lines` value: `"12-14"` or a lone `"12"`. Anything else is null. */
export function parseSourceLines(value: string | null | undefined): SourceLineRange | null {
  if (!value) return null;
  const match = /^\s*(\d+)\s*(?:-\s*(\d+)\s*)?$/.exec(value);
  if (!match) return null;
  const start = Number(match[1]);
  const end = match[2] === undefined ? start : Number(match[2]);
  if (start < 1 || end < start) return null;
  return { start, end };
}

/** The range on the nearest annotated element at or above `node`, not looking past `root`. */
function nearestRange(node: Node | null, root: Node | null): SourceLineRange | null {
  let current: Node | null = node;
  while (current) {
    if (current.nodeType === 1) {
      const range = parseSourceLines((current as Element).getAttribute(SOURCE_LINES_ATTR));
      if (range) return range;
    }
    if (current === root) return null;
    current = current.parentNode;
  }
  return null;
}

/**
 * The node a Range boundary points at. A boundary inside an element sits between
 * two children: the start looks at the child after it, the end at the child before.
 */
function boundaryNode(container: Node, offset: number, side: 'start' | 'end'): Node {
  if (container.nodeType !== 1) return container;
  const children = container.childNodes;
  const child = side === 'start' ? children[offset] : children[offset - 1];
  return child ?? container;
}

function isRangeLike(value: unknown): value is Range {
  return typeof value === 'object' && value !== null
    && 'startContainer' in value && 'endContainer' in value && 'startOffset' in value;
}

function isSelectionLike(value: unknown): value is Selection {
  return typeof value === 'object' && value !== null && 'rangeCount' in value && 'getRangeAt' in value;
}

function merge(a: SourceLineRange | null, b: SourceLineRange | null): SourceLineRange | null {
  if (!a) return b;
  if (!b) return a;
  return { start: Math.min(a.start, b.start), end: Math.max(a.end, b.end) };
}

/**
 * The source lines behind a node, a Range or a Selection inside markdown
 * rendered with source lines on. Each boundary resolves to its nearest
 * annotated ancestor (the finest block around it), and the result spans from
 * the first to the last of them; a Selection with several ranges spans them all.
 *
 * `root` stops the walk up (pass the rendered container), so an annotated
 * element outside it is never used. Null when nothing annotated is found.
 */
export function sourceLinesOf(
  target: Node | Range | Selection | null | undefined,
  root?: Node | null,
): SourceLineRange | null {
  if (!target) return null;
  const stop = root ?? null;
  if (isSelectionLike(target)) {
    let result: SourceLineRange | null = null;
    for (let i = 0; i < target.rangeCount; i += 1) {
      result = merge(result, sourceLinesOf(target.getRangeAt(i), stop));
    }
    return result;
  }
  if (isRangeLike(target)) {
    const start = nearestRange(boundaryNode(target.startContainer, target.startOffset, 'start'), stop);
    const end = nearestRange(boundaryNode(target.endContainer, target.endOffset, 'end'), stop);
    return merge(start, end);
  }
  return nearestRange(target, stop);
}
