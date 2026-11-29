// @vitest-environment node
//
// Every stylesheet of the package draws with the design-system tokens: no
// literal font size, corner or elevation shadow (the token sheet itself aside)
// (docs/design/ui-ai-design-system.md, section 8). A literal here is a value a
// product's theme cannot reach, which is how ten corner radii and twenty font
// sizes accumulated before the tokens existed.
import { describe, it, expect } from 'vitest';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const SRC = fileURLToPath(new URL('../../src', import.meta.url));
/** The token sheet declares the literals everything else reads. */
const EXEMPT = new Set(['styles/tokens.css']);

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? walk(path) : [path];
  });
}

function styles(path: string): string {
  const text = readFileSync(path, 'utf8');
  const css = path.endsWith('.css') ? text : [...text.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map((m) => m[1]).join('\n');
  return css.replace(/\/\*[\s\S]*?\*\//g, '');
}

const files = walk(SRC)
  .map((path) => ({ path, name: relative(SRC, path).replace(/\\/g, '/') }))
  .filter(({ name }) => (name.endsWith('.vue') || name.endsWith('.css')) && !EXEMPT.has(name))
  .map(({ path, name }) => ({ name, css: styles(path) }));

function offenders(pattern: RegExp, allowed: (value: string) => boolean = () => false): string[] {
  return files.flatMap(({ name, css }) =>
    [...css.matchAll(pattern)].filter((m) => !allowed(m[1]!.trim())).map((m) => `${name}: ${m[0].trim()}`),
  );
}

describe('design-token literals in the whole package', () => {
  it('has styles to check', () => {
    expect(files.length).toBeGreaterThan(150);
    expect(files.some(({ name }) => name.startsWith('components/chat/'))).toBe(true);
  });

  it('sets no font size in px', () => {
    expect(offenders(/font-size:\s*([0-9.]+px)/g)).toEqual([]);
  });

  it('sets no corner in px (50% for a circle is fine)', () => {
    expect(offenders(/border-radius:\s*([^;]+);/g, (value) => !/\d+(\.\d+)?px/.test(value) || /^var\(/.test(value) || /^calc\(var\(/.test(value))).toEqual([]);
  });

  it('casts no literal elevation shadow (rings and insets drawn as shadows are fine)', () => {
    expect(
      offenders(/box-shadow:\s*([^;]+);/g, (value) => value.startsWith('var(') || value === 'none' || value.startsWith('inset') || /^0 0 0 /.test(value)),
    ).toEqual([]);
  });
});
