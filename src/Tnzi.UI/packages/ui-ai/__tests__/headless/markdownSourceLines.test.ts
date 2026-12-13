/**
 * Source line annotation of rendered markdown, and reading a selection back to
 * source lines. `shiki` is stubbed (the highlighter is a module singleton) so the
 * highlighted fence path is exercised deterministically.
 */
import { describe, it, expect, vi } from 'vitest';
import { ref, nextTick } from 'vue';
import MarkdownIt from 'markdown-it';

const codeToHtml = vi.fn((code: string, opts: { lang: string }) =>
  `<pre class="shiki" data-lang="${opts.lang}"><code>${code}</code></pre>`,
);

vi.mock('shiki', () => ({
  createHighlighter: async () => ({ codeToHtml }),
}));

const { useStreamMarkdown } = await import('../../src/headless/useStreamMarkdown');
const {
  markdownSourceLines,
  parseSourceLines,
  sourceLinesOf,
  SOURCE_LINES_ATTR,
} = await import('../../src/headless/markdownSourceLines');
const {
  normalizeCjkSpacing,
  normalizeTimeFormat,
  stripInvisibleControlChars,
} = await import('../../src/utils/markdown-normalizers');

function renderOnce(source: string, sourceLines: boolean | (() => boolean) = true): string {
  const md = useStreamMarkdown({ sourceLines });
  md.append(source);
  md.flush();
  return md.html.value;
}

function mount(html: string): HTMLElement {
  const root = document.createElement('div');
  root.innerHTML = html;
  document.body.appendChild(root);
  return root;
}

/** The `data-source-lines` of the first element matching `selector`. */
function linesOf(root: HTMLElement, selector: string): string | null {
  return root.querySelector(selector)?.getAttribute(SOURCE_LINES_ATTR) ?? null;
}

const DOC = [
  '# Title',            // 1
  '',                   // 2
  'First paragraph',    // 3
  'continues here.',    // 4
  '',                   // 5
  '- one',              // 6
  '- two',              // 7
  '',                   // 8
  '> quoted',           // 9
  '',                   // 10
  '---',                // 11
  '',                   // 12
  '| a | b |',          // 13
  '|---|---|',          // 14
  '| 1 | 2 |',          // 15
  '',                   // 16
  '    indented code',  // 17
  '',                   // 18
  '```text',            // 19
  'fenced',             // 20
  '```',                // 21
].join('\n');

describe('source lines off', () => {
  it('adds nothing by default', () => {
    const md = useStreamMarkdown();
    md.append(DOC);
    md.flush();
    expect(md.html.value).not.toContain(SOURCE_LINES_ATTR);
  });

  it('leaves the shared parser clean for a later render without the option', () => {
    renderOnce(DOC, true);
    expect(renderOnce(DOC, false)).not.toContain(SOURCE_LINES_ATTR);
  });
});

describe('source lines on', () => {
  it('annotates each kind of block with its 1-based inclusive lines', () => {
    const root = mount(renderOnce(DOC));
    expect(linesOf(root, 'h1')).toBe('1-1');
    expect(linesOf(root, 'p')).toBe('3-4');
    expect(linesOf(root, 'ul')).toBe('6-7');
    expect(linesOf(root, 'li')).toBe('6-6');
    expect(linesOf(root, 'li + li')).toBe('7-7');
    expect(linesOf(root, 'blockquote')).toBe('9-9');
    expect(linesOf(root, 'blockquote p')).toBe('9-9');
    expect(linesOf(root, 'hr')).toBe('11-11');
    expect(linesOf(root, 'table')).toBe('13-15');
    expect(linesOf(root, 'thead tr')).toBe('13-13');
    expect(linesOf(root, 'tbody tr')).toBe('15-15');
    expect(linesOf(root, 'pre:not(.t-md-code__fallback)')).toBe('17-17');
    expect(linesOf(root, '.t-md-code')).toBe('19-21');
    root.remove();
  });

  it('does not count the blank line a list item absorbs', () => {
    const root = mount(renderOnce('- a\n\n- b\n\nafter'));
    const items = root.querySelectorAll('li');
    expect(items[0]!.getAttribute(SOURCE_LINES_ATTR)).toBe('1-1');
    expect(items[1]!.getAttribute(SOURCE_LINES_ATTR)).toBe('3-3');
    expect(linesOf(root, 'ul')).toBe('1-3');
    expect(linesOf(root, ':scope > p')).toBe('5-5');
    root.remove();
  });

  it('counts a CRLF as one line break', () => {
    const root = mount(renderOnce('one\r\n\r\ntwo\r\nthree'));
    const paragraphs = root.querySelectorAll('p');
    expect(paragraphs[1]!.getAttribute(SOURCE_LINES_ATTR)).toBe('3-4');
    root.remove();
  });

  it('annotates an unclosed fence while it streams', () => {
    const root = mount(renderOnce('text\n\n```js\nconst a = 1;\nconst b'));
    expect(linesOf(root, '.t-md-code')).toBe('3-5');
    root.remove();
  });

  it('puts the lines on a highlighted fence and keeps them out of the shared cache', async () => {
    const source = '```typescript\nconst cachedOnce = 1;\n```';
    const first = useStreamMarkdown();
    first.append(source);
    first.finish();
    await vi.waitFor(() => expect(first.html.value).toContain('class="shiki"'));
    expect(first.html.value).not.toContain(SOURCE_LINES_ATTR);

    const shifted = renderOnce(`intro\n\n${source}`);
    const root = mount(shifted);
    expect(root.querySelector('.t-md-code .shiki')).not.toBeNull();
    expect(linesOf(root, '.t-md-code')).toBe('3-5');
    expect(root.querySelector('.t-md-code__body [data-source-lines]')).toBeNull();
    root.remove();
  });

  it('follows a ref: switching it renders again', async () => {
    const on = ref(false);
    const md = useStreamMarkdown({ sourceLines: on });
    md.append('para');
    md.finish();
    expect(md.html.value).not.toContain(SOURCE_LINES_ATTR);
    on.value = true;
    await nextTick();
    expect(md.html.value).toContain(`${SOURCE_LINES_ATTR}="1-1"`);
    on.value = false;
    await nextTick();
    expect(md.html.value).not.toContain(SOURCE_LINES_ATTR);
  });
});

describe('markdownSourceLines on a consumer markdown-it', () => {
  it('annotates only when the env asks, unless `always`', () => {
    const gated = new MarkdownIt().use(markdownSourceLines);
    expect(gated.render('a')).not.toContain(SOURCE_LINES_ATTR);
    expect(gated.render('a', { tnziSourceLines: true })).toContain(`${SOURCE_LINES_ATTR}="1-1"`);

    const always = new MarkdownIt().use(markdownSourceLines, { always: true });
    expect(always.render('a\n\nb')).toContain(`${SOURCE_LINES_ATTR}="3-3"`);
  });
});

describe('markdown normalizers keep line numbers', () => {
  const source = [
    'Meeting 10',
    ': 30 today',
    '',
    'Open 9 AM',
    'to 5 PM',
    '',
    '( 9:00 -',
    '10:00 )',
    '你好world​',
  ].join('\n');

  it.each([
    ['normalizeTimeFormat', normalizeTimeFormat],
    ['normalizeCjkSpacing', normalizeCjkSpacing],
    ['stripInvisibleControlChars', stripInvisibleControlChars],
  ])('%s never joins or splits lines', (_name, normalize) => {
    expect(normalize(source).split('\n')).toHaveLength(source.split('\n').length);
  });

  it('so annotated lines of normalized text match the original', () => {
    const normalized = stripInvisibleControlChars(normalizeCjkSpacing(normalizeTimeFormat(source)));
    const before = mount(renderOnce(source));
    const after = mount(renderOnce(normalized));
    const lines = (root: HTMLElement): (string | null)[] =>
      [...root.querySelectorAll('p')].map((p) => p.getAttribute(SOURCE_LINES_ATTR));
    expect(lines(after)).toEqual(lines(before));
    expect(lines(after)).toEqual(['1-2', '4-5', '7-9']);
    before.remove();
    after.remove();
  });
});

describe('parseSourceLines', () => {
  it('reads a range or a single line', () => {
    expect(parseSourceLines('12-14')).toEqual({ start: 12, end: 14 });
    expect(parseSourceLines('7')).toEqual({ start: 7, end: 7 });
    expect(parseSourceLines(' 3 - 4 ')).toEqual({ start: 3, end: 4 });
  });

  it('rejects anything else', () => {
    for (const value of [null, undefined, '', 'x', '0-2', '5-3', '1-2-3', '-1']) {
      expect(parseSourceLines(value)).toBeNull();
    }
  });
});

describe('sourceLinesOf', () => {
  it('walks up from a text node to the nearest annotated element', () => {
    const root = mount(renderOnce('para\n\n- **bold** item\n- two'));
    const bold = root.querySelector('strong')!.firstChild!;
    expect(sourceLinesOf(bold, root)).toEqual({ start: 3, end: 3 });
    root.remove();
  });

  it('spans a range from its first block to its last', () => {
    const root = mount(renderOnce(DOC));
    const range = document.createRange();
    range.setStart(root.querySelector('p')!.firstChild!, 2);
    range.setEnd(root.querySelector('blockquote p')!.firstChild!, 3);
    expect(sourceLinesOf(range, root)).toEqual({ start: 3, end: 9 });
    root.remove();
  });

  it('reads an element boundary through the child it points at', () => {
    const root = mount(renderOnce('a\n\nb\n\nc'));
    const paragraphs = [...root.querySelectorAll('p')];
    const childIndex = (node: Node): number => [...root.childNodes].indexOf(node as ChildNode);
    const range = document.createRange();
    // Between the root's children: the start points at the first paragraph,
    // the end (just after the second) back at the second.
    range.setStart(root, childIndex(paragraphs[0]!));
    range.setEnd(root, childIndex(paragraphs[1]!) + 1);
    expect(sourceLinesOf(range, root)).toEqual({ start: 1, end: 3 });
    root.remove();
  });

  it('merges every range of a selection', () => {
    const root = mount(renderOnce('a\n\nb\n\nc'));
    const paragraphs = root.querySelectorAll('p');
    const rangeOf = (node: Node): Range => {
      const range = document.createRange();
      range.selectNodeContents(node);
      return range;
    };
    const ranges = [rangeOf(paragraphs[2]!), rangeOf(paragraphs[0]!)];
    const selection = { rangeCount: ranges.length, getRangeAt: (i: number) => ranges[i]! } as unknown as Selection;
    expect(sourceLinesOf(selection, root)).toEqual({ start: 1, end: 5 });
    expect(sourceLinesOf({ rangeCount: 0, getRangeAt: () => null } as unknown as Selection)).toBeNull();
    root.remove();
  });

  it('does not look past the root, and is null outside annotated markdown', () => {
    const outer = document.createElement('div');
    outer.setAttribute(SOURCE_LINES_ATTR, '1-99');
    const inner = document.createElement('span');
    inner.textContent = 'plain';
    outer.appendChild(inner);
    expect(sourceLinesOf(inner.firstChild, inner)).toBeNull();
    expect(sourceLinesOf(inner.firstChild)).toEqual({ start: 1, end: 99 });
    expect(sourceLinesOf(null)).toBeNull();
    expect(sourceLinesOf(document.createTextNode('loose'))).toBeNull();
  });
});
