// @vitest-environment node
//
// Node, for file reads (see token-map.test.ts for why not `?raw`).
import { describe, it, expect } from 'vitest';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { AI_TOKEN_NAMES } from '../../src/theme/token-names';
import { AI_COMPONENT_TOKENS } from '../../src/theme/component-tokens';
import { DEFAULT_METRICS, commonTokenVar, compileAiTheme } from '../../src/theme/compile';

const SRC = fileURLToPath(new URL('../../src', import.meta.url));
const tokensCss = readFileSync(join(SRC, 'styles/tokens.css'), 'utf8');

/** The first block of tokens.css: what is declared on :root. */
function rootBlock(): string {
  const start = tokensCss.indexOf(':root,\n[data-tnzi-ai-unthemed] {');
  const end = tokensCss.indexOf('\n}\n', start);
  return tokensCss.slice(start, end);
}

const rootDeclared = new Map<string, string>(
  Array.from(rootBlock().matchAll(/--tnzi-ai-([a-z0-9-]+)\s*:\s*([^;]+);/g), (m) => [m[1]!, m[2]!.trim()]),
);

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? walk(path) : [path];
  });
}

const styleSources = walk(SRC)
  .filter((path) => path.endsWith('.vue') || path.endsWith('.css'))
  .map((path) => readFileSync(path, 'utf8'))
  .join('\n');

describe('the token list', () => {
  it('has tokens to check', () => {
    expect(rootDeclared.size).toBeGreaterThan(200);
  });

  it('is exactly what tokens.css declares on :root', () => {
    const listed = new Set<string>(AI_TOKEN_NAMES);
    expect([...rootDeclared.keys()].filter((name) => !listed.has(name))).toEqual([]);
    expect([...listed].filter((name) => !rootDeclared.has(name))).toEqual([]);
  });

  it('turns each name into a camelCase key and back to the same variable', () => {
    const wrong = AI_TOKEN_NAMES.filter((name) => {
      const key = name.replace(/-([a-z0-9])/g, (_, c: string) => c.toUpperCase());
      return commonTokenVar(key) !== `--tnzi-ai-${name}`;
    });
    expect(wrong).toEqual([]);
  });

  it('can be set through a theme, one key per token', () => {
    const common = Object.fromEntries(
      AI_TOKEN_NAMES.map((name) => [name.replace(/-([a-z0-9])/g, (_, c: string) => c.toUpperCase()), '1px']),
    );
    expect(Object.keys(compileAiTheme({ common } as never).light)).toHaveLength(AI_TOKEN_NAMES.length);
  });
});

describe('DEFAULT_METRICS', () => {
  it('matches the stylesheet defaults it scales', () => {
    const wrong = Object.entries(DEFAULT_METRICS)
      .filter(([name, px]) => rootDeclared.get(name) !== `${px}px`)
      .map(([name, px]) => `${name}: list ${px}px, stylesheet ${rootDeclared.get(name)}`);
    expect(wrong).toEqual([]);
  });

  it('covers every px metric of the design-system families', () => {
    const families = /^(height|control-(padding-x|font-size|icon-size|gap|radius)|row-height|font-size|type-.*-(size|line-height)|space|pad|gap|radius-(inner|control|surface|modal)|width|menu-width|popover-width)-/;
    const missing = [...rootDeclared.entries()]
      .filter(([name, value]) => families.test(`${name}-`) && /^\d+px$/.test(value))
      .map(([name]) => name)
      .filter((name) => !(name in DEFAULT_METRICS));
    expect(missing).toEqual([]);
  });
});

describe('component tokens', () => {
  const entries = Object.entries(AI_COMPONENT_TOKENS) as [string, { prefix: string; keys: readonly string[] }][];

  it('are never declared on :root (a component reads them with a fallback)', () => {
    const declared = entries.flatMap(({ 1: { prefix, keys } }) => keys.map((key) => `${prefix}-${key}`)).filter((name) => rootDeclared.has(name));
    expect(declared).toEqual([]);
  });
  it('are each read by some component, with a fallback', () => {
    const unread = entries
      .flatMap(([block, { prefix, keys }]) => keys.map((key) => [block, `--tnzi-ai-${prefix}-${key}`] as const))
      .filter(([, name]) => !styleSources.includes(`var(${name},`))
      .map(([block, name]) => `${block}: ${name}`);
    expect(unread).toEqual([]);
  });
});
