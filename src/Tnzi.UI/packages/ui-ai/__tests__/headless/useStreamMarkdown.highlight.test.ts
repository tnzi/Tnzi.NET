/**
 * What a streamed answer costs to highlight. A stream is parsed again from the
 * top every frame; a code block that is already closed must not be highlighted
 * again in each of those frames, or the cost of a frame grows with the number
 * of finished blocks until the page stops responding.
 *
 * Its own file because the highlighter is a module singleton: `shiki` is
 * stubbed here with a counting highlighter that loads at once.
 */
import { describe, it, expect, vi, beforeAll } from 'vitest';

const codeToHtml = vi.fn((code: string, opts: { lang: string }) =>
  `<pre class="shiki" data-lang="${opts.lang}"><code>${code}</code></pre>`,
);

vi.mock('shiki', () => ({
  createHighlighter: async () => ({ codeToHtml }),
}));

const { useStreamMarkdown } = await import('../../src/headless/useStreamMarkdown');

let unique = 0;
/** A closed TypeScript block whose text no other test uses (the cache is shared). */
function block(lines = 4): string {
  unique += 1;
  const body = Array.from({ length: lines }, (_, i) => `const v${unique}_${i} = ${i};`).join('\n');
  return `\`\`\`typescript\n${body}\n\`\`\`\n\n`;
}

beforeAll(async () => {
  const warm = useStreamMarkdown();
  warm.append(block());
  warm.finish();
  await vi.waitFor(() => expect(warm.html.value).toContain('class="shiki"'));
});

describe('useStreamMarkdown highlighting while streaming', () => {
  it('does not highlight closed blocks again as text keeps streaming after them', () => {
    const blocks = 10;
    const { html, append, flush } = useStreamMarkdown();
    append(Array.from({ length: blocks }, () => block()).join(''));
    flush();
    expect(codeToHtml).toHaveBeenCalled();
    codeToHtml.mockClear();

    for (let frame = 0; frame < 50; frame += 1) {
      append(`word${frame} `);
      flush();
    }

    expect(codeToHtml).not.toHaveBeenCalled();
    expect(html.value.match(/class="shiki"/g)).toHaveLength(blocks);
    expect(html.value).toContain('word49');
  });

  it('highlights each block once over a whole stream, however many frames it takes', () => {
    const blocks = 20;
    const source = Array.from({ length: blocks }, () => `Some prose.\n\n${block(8)}`).join('');
    codeToHtml.mockClear();

    const { html, append, flush, finish } = useStreamMarkdown();
    const chunk = 16;
    let frames = 0;
    for (let at = 0; at < source.length; at += chunk) {
      append(source.slice(at, at + chunk));
      flush();
      frames += 1;
    }
    finish();

    expect(frames).toBeGreaterThan(blocks * 5);
    expect(html.value.match(/class="shiki"/g)).toHaveLength(blocks);
    // Closed blocks are highlighted once each. The block still open is
    // highlighted in each frame it grows in, which no longer depends on the
    // blocks before it: the total stays under one call per frame plus one per
    // block, where highlighting every block in every frame came to
    // about blocks * frames / 2.
    // A block's full text is highlighted at most twice: once in the frame its
    // last line arrived before its closing fence did, once when it closed.
    const finished = [...source.matchAll(/```typescript\n([\s\S]*?)```/g)].map((m) => m[1]);
    expect(finished).toHaveLength(blocks);
    for (const code of finished) {
      const calls = codeToHtml.mock.calls.filter(([c]) => c === code).length;
      expect(calls).toBeGreaterThanOrEqual(1);
      expect(calls).toBeLessThanOrEqual(2);
    }
    expect(codeToHtml.mock.calls.length).toBeLessThanOrEqual(frames + blocks);
  });

  it('still highlights a block that is not closed yet, and keeps it current', () => {
    const { html, append, flush } = useStreamMarkdown();
    append('```typescript\nconst open = 1;\n');
    flush();
    expect(html.value).toContain('class="shiki"');
    expect(html.value).toContain('const open = 1;');
    append('const more = 2;\n');
    flush();
    expect(html.value).toContain('const more = 2;');
  });

  it('renders the same HTML from the cache as from a fresh highlight', () => {
    const text = `Intro\n\n${block()}Outro`;
    const first = useStreamMarkdown();
    first.append(text);
    first.finish();
    codeToHtml.mockClear();

    const second = useStreamMarkdown();
    second.append(text);
    second.finish();

    expect(codeToHtml).not.toHaveBeenCalled();
    expect(second.html.value).toBe(first.html.value);
  });

  it('keeps blocks of the same code in different languages apart', () => {
    const code = `print_${unique += 1}()`;
    const { html, append, finish } = useStreamMarkdown();
    append(`\`\`\`python\n${code}\n\`\`\`\n\n\`\`\`bash\n${code}\n\`\`\`\n`);
    finish();
    expect(html.value).toContain('data-lang="python"');
    expect(html.value).toContain('data-lang="bash"');
  });

  it('keeps a frame cheap when it follows many finished blocks (benchmark)', () => {
    // Each highlight costs ~2 ms here, as a real one costs ~18 ms for a 32-line
    // block: highlighting every finished block in every frame would take
    // 40 blocks x 30 frames x 2 ms = 2.4 s.
    const slow = (code: string, opts: { lang: string }): string => {
      const until = performance.now() + 2;
      while (performance.now() < until) { /* busy */ }
      return `<pre class="shiki" data-lang="${opts.lang}"><code>${code}</code></pre>`;
    };
    codeToHtml.mockImplementation(slow);
    try {
      const { html, append, flush } = useStreamMarkdown();
      append(Array.from({ length: 40 }, () => block(32)).join(''));
      flush();

      const started = performance.now();
      for (let frame = 0; frame < 30; frame += 1) {
        append(`word${frame} `);
        flush();
      }
      const elapsed = performance.now() - started;

      expect(html.value.match(/class="shiki"/g)).toHaveLength(40);
      expect(elapsed).toBeLessThan(400);
    } finally {
      codeToHtml.mockImplementation((code: string, opts: { lang: string }) =>
        `<pre class="shiki" data-lang="${opts.lang}"><code>${code}</code></pre>`);
    }
  });

  it('waits longer before the next frame after a render that took long, and finish still renders at once', async () => {
    const { html, append, flush, finish } = useStreamMarkdown();
    append('first ');
    // This render "takes" 100 ms.
    const clock = vi.spyOn(performance, 'now').mockReturnValueOnce(0).mockReturnValueOnce(100);
    flush();
    clock.mockRestore();
    expect(html.value).toContain('first');

    append('second ');
    await new Promise((r) => setTimeout(r, 60));
    expect(html.value).not.toContain('second');
    await vi.waitFor(() => expect(html.value).toContain('second'), { timeout: 1000 });

    // A cheap render brings back one render per frame.
    append('third ');
    await new Promise((r) => setTimeout(r, 60));
    expect(html.value).toContain('third');

    append('fourth');
    finish();
    expect(html.value).toContain('fourth');
  });
});
