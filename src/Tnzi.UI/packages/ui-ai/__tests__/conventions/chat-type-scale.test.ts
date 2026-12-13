// @vitest-environment node
//
// The conversation components (chat, reasoning, approvals, cli) size their text
// with five steps only, and draw secondary text with the text tokens rather than
// by making the foreground translucent (docs/design/ui-ai-design-system.md 3.3
// and 8). Each failure names the variable to use instead.
//
// - Sizes: `font-size` is one of `var(--tnzi-ai-chat-font-size-{body,label,
//   caption,badge,code})`; a field reads `var(--tnzi-ai-field-font-size, <step>)`
//   so the 16px phone floor (iOS zooms the page on focus below it) can reach it;
//   an icon glyph sized by font-size reads `--tnzi-ai-control-icon-size-*`;
//   `inherit` keeps the parent's step. Templates use `text-chat-<step>`, never
//   `text-sm`, `text-[13px]` and the like.
// - Colours: no `color` with an alpha (rgba, hsla, `#rrggbbaa`, a mix with
//   transparent) and no `opacity` between 0 and 1 outside keyframes, except the
//   disabled token. Secondary text is `--tnzi-ai-text-secondary` /
//   `--tnzi-ai-text-tertiary`: they hold their contrast in dark mode and under
//   `prefers-contrast: more`, which a hand-written alpha does not.
import { describe, it, expect } from 'vitest';
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const COMPONENTS = fileURLToPath(new URL('../../src/components', import.meta.url));
const DIRS = ['chat', 'reasoning', 'approvals', 'cli'];

/**
 * The shell around the conversation that lives in `chat/`: sidebar lists, the
 * top bar's title, the landing and Recents pages. Their text (page headings,
 * 16px touch rows) is the page's, not the conversation's, so the five steps do
 * not bind them; the colour rules still do.
 */
const SHELL = new Set([
  'chat/TChatApp.vue',
  'chat/TThreadList.vue',
  'chat/TRailThreadList.vue',
  'chat/TRecentsPage.vue',
  'chat/TLandingPage.vue',
  'chat/TThreadTitle.vue',
]);

const STEPS = ['body', 'label', 'caption', 'badge', 'code'] as const;
const STEP_VALUES = STEPS.map((step) => `var(--tnzi-ai-chat-font-size-${step})`);
const ALLOWED_SIZE = new RegExp(
  '^(?:'
  + [
    `var\\(--tnzi-ai-chat-font-size-(?:${STEPS.join('|')})\\)`,
    `var\\(--tnzi-ai-field-font-size, var\\(--tnzi-ai-chat-font-size-(?:${STEPS.join('|')})\\)\\)`,
    'var\\(--tnzi-ai-control-icon-size-(?:tiny|sm|md|lg)\\)',
    'inherit',
  ].join('|')
  + ')$',
);

/** Which step a size most likely meant, for the failure message. */
function suggestion(value: string): string {
  const px = /(\d+(?:\.\d+)?)px/.exec(value)?.[1];
  const named: Record<string, number> = { '2xs': 11, xs: 12, sm: 13, md: 14, prose: 15, lg: 16, xl: 18 };
  const token = /font-size-(2xs|xs|sm|md|prose|lg|xl)\b|text-(xs|sm|base|lg|xl)\b/.exec(value);
  const size = px ? Number(px) : token?.[1] ? named[token[1]] : token?.[2] ? { xs: 12, sm: 14, base: 16, lg: 18, xl: 20 }[token[2]] : undefined;
  if (size === undefined) return `one of ${STEP_VALUES.join(', ')}`;
  const step = size <= 11 ? 'badge' : size <= 12 ? 'caption' : size <= 14 ? 'label (or code for monospace)' : 'body';
  return `var(--tnzi-ai-chat-font-size-${step.split(' ')[0]})${step.includes('code') ? ' or var(--tnzi-ai-chat-font-size-code) for monospace' : ''}`;
}

interface Source {
  name: string;
  template: string;
  css: string;
}

const sources: Source[] = DIRS.flatMap((dir) =>
  readdirSync(join(COMPONENTS, dir))
    .filter((file) => file.endsWith('.vue'))
    .map((file) => {
      const text = readFileSync(join(COMPONENTS, dir, file), 'utf8');
      const css = [...text.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map((m) => m[1]).join('\n').replace(/\/\*[\s\S]*?\*\//g, '');
      const template = /<template>([\s\S]*)<\/template>/.exec(text)?.[1] ?? '';
      return { name: `${dir}/${file}`, template, css };
    }),
);

/** The css with every `@keyframes` block removed (animating opacity is fine). */
function withoutKeyframes(css: string): string {
  let out = '';
  let index = 0;
  for (const match of css.matchAll(/@keyframes[^{]*\{/g)) {
    out += css.slice(index, match.index);
    let depth = 1;
    let i = match.index! + match[0].length;
    while (i < css.length && depth > 0) {
      if (css[i] === '{') depth += 1;
      else if (css[i] === '}') depth -= 1;
      i += 1;
    }
    index = i;
  }
  return out + css.slice(index);
}

const ALPHA_COLOUR = /rgba\(|hsla\(|rgb\([^)]*\/|hsl\([^)]*\/|#[0-9a-f]{4}\b|#[0-9a-f]{8}\b|\btransparent\b/i;

describe('conversation type scale', () => {
  it('has the components to check', () => {
    expect(sources.length).toBeGreaterThan(60);
    expect(sources.some(({ name }) => name === 'approvals/TApprovalCard.vue')).toBe(true);
  });

  it('sets font-size only to one of the five steps', () => {
    const offenders = sources
      .filter(({ name }) => !SHELL.has(name))
      .flatMap(({ name, css }) =>
        [...css.matchAll(/(?<![-\w])font-size\s*:\s*([^;}]+)/g)]
          .map((m) => m[1]!.trim())
          .filter((value) => !ALLOWED_SIZE.test(value))
          .map((value) => `${name}: font-size: ${value} -> use ${suggestion(value)}`),
      );
    expect(offenders).toEqual([]);
  });

  it('uses the font shorthand only to inherit', () => {
    const offenders = sources.flatMap(({ name, css }) =>
      [...css.matchAll(/(?<![-\w])font\s*:\s*([^;}]+)/g)]
        .map((m) => m[1]!.trim())
        .filter((value) => value !== 'inherit')
        .map((value) => `${name}: font: ${value} -> use font: inherit and font-size: one of the five steps`),
    );
    expect(offenders).toEqual([]);
  });

  it('sizes template text with text-chat-<step> only', () => {
    const offenders = sources
      .filter(({ name }) => !SHELL.has(name))
      .flatMap(({ name, template }) => [
        ...[...template.matchAll(/(?<![\w-])(?:[\w-]+:)*(text-(?:2xs|xs|sm|base|md|lg|[0-9]?xl)|text-\[[0-9.]+(?:px|rem|em)\]|type-tz-[\w-]+)(?![\w-])/g)]
          .map((m) => `${name}: class ${m[1]} -> use text-chat-${suggestion(m[1]!).replace(/^var\(--tnzi-ai-chat-font-size-(\w+)\).*$/, '$1')}`),
        ...[...template.matchAll(/font-size\s*:\s*([^;"']+)/g)]
          .map((m) => `${name}: inline font-size: ${m[1]!.trim()} -> use text-chat-<step>`),
      ]);
    expect(offenders).toEqual([]);
  });

  it('every step exists and comes from one root', () => {
    const tokens = readFileSync(fileURLToPath(new URL('../../src/styles/tokens.css', import.meta.url)), 'utf8');
    expect(tokens).toMatch(/--tnzi-ai-chat-font-size-root:\s*\d+px;/);
    for (const step of STEPS) {
      const declared = new RegExp(`--tnzi-ai-chat-font-size-${step}:\\s*([^;]+);`).exec(tokens)?.[1];
      expect(declared, step).toMatch(/var\(--tnzi-ai-chat-font-size-root\)/);
    }
  });
});

describe('conversation foreground colours', () => {
  it('draws no text colour with an alpha', () => {
    const offenders = sources.flatMap(({ name, css }) =>
      [...css.matchAll(/(?<![-\w])(color|-webkit-text-fill-color)\s*:\s*([^;}]+)/g)]
        .filter((m) => ALPHA_COLOUR.test(m[2]!))
        .map((m) => `${name}: ${m[1]}: ${m[2]!.trim()} -> use var(--tnzi-ai-text-secondary) or var(--tnzi-ai-text-tertiary)`),
    );
    expect(offenders).toEqual([]);
  });

  it('fades nothing with opacity, other than the disabled token', () => {
    const offenders = sources.flatMap(({ name, css }) =>
      [...withoutKeyframes(css).matchAll(/(?<![-\w])opacity\s*:\s*([^;}]+)/g)]
        .map((m) => m[1]!.trim())
        .filter((value) => !['0', '1', 'var(--tnzi-ai-disabled-opacity)'].includes(value))
        .map((value) => `${name}: opacity: ${value} -> secondary text uses var(--tnzi-ai-text-secondary) / var(--tnzi-ai-text-tertiary); a disabled control uses opacity: var(--tnzi-ai-disabled-opacity)`),
    );
    expect(offenders).toEqual([]);
  });

  it('uses no opacity or alpha-colour classes in templates', () => {
    const offenders = sources.flatMap(({ name, template }) =>
      [...template.matchAll(/(?<![\w-])((?:[\w-]+:)*(?:opacity-\d+|text-[\w-]+\/\d+))(?![\w-])/g)].map(
        (m) => `${name}: class ${m[1]} -> use a text token (text-tnzi-muted, var(--tnzi-ai-text-secondary)); disabled: opacity-[var(--tnzi-ai-disabled-opacity)]`,
      ),
    );
    expect(offenders).toEqual([]);
  });
});
