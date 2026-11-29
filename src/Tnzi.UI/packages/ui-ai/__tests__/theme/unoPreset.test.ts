import { describe, it, expect } from 'vitest';
import { presetTnziAi } from '../../src/uno/preset';

const preset = presetTnziAi();

function css(cls: string): Record<string, string> | undefined {
  for (const [pattern, build] of preset.rules) {
    const match = cls.match(pattern);
    if (match) return build(match);
  }
  return undefined;
}

describe('presetTnziAi', () => {
  it.each([
    ['h-tz-sm', { height: 'var(--tnzi-ai-height-sm)' }],
    ['h-tz-control', { height: 'var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm))' }],
    ['text-tz-prose', { 'font-size': 'var(--tnzi-ai-font-size-prose)' }],
    ['type-tz-body-lg', { 'font-size': 'var(--tnzi-ai-type-body-lg-size)', 'line-height': 'var(--tnzi-ai-type-body-lg-line-height)' }],
    ['font-tz-heading', { 'font-weight': 'var(--tnzi-ai-font-weight-heading)' }],
    ['rounded-tz-surface', { 'border-radius': 'var(--tnzi-ai-radius-surface)' }],
    ['bg-tz-fill-card', { background: 'var(--tnzi-ai-fill-card)' }],
    ['w-tz-md', { width: 'var(--tnzi-ai-width-md)' }],
    ['px-tz-lg', { 'padding-left': 'var(--tnzi-ai-space-lg)', 'padding-right': 'var(--tnzi-ai-space-lg)' }],
    ['p-tz-pad-md', { padding: 'var(--tnzi-ai-pad-md)' }],
    ['gap-tz-gap-sm', { gap: 'var(--tnzi-ai-gap-sm)' }],
  ])('%s', (cls, expected) => {
    expect(css(cls)).toEqual(expected);
  });

  it('matches nothing outside its vocabulary', () => {
    expect(css('h-tz-xl')).toBeUndefined();
    expect(css('text-tz-huge')).toBeUndefined();
    expect(css('rounded-tz-lg')).toBeUndefined();
  });
});
