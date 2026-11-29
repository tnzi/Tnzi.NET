import { describe, it, expect } from 'vitest';
import { aiThemeCss, compileAiTheme, defineAiTheme, radiiFromBase, DEFAULT_METRICS } from '../../src/theme/compile';

describe('compileAiTheme', () => {
  it('names common tokens by the stylesheet and component tokens by their block', () => {
    const out = compileAiTheme(
      defineAiTheme({
        common: { fillSecondary: 'rgba(0, 0, 0, 0.07)', fontSize2xs: '10px', heightSm: '30px' },
        Button: { fontWeight: '600' },
        Tag: { heightSm: '20px' },
      }),
    );
    expect(out.light).toEqual({
      '--tnzi-ai-fill-secondary': 'rgba(0, 0, 0, 0.07)',
      '--tnzi-ai-font-size-2xs': '10px',
      '--tnzi-ai-height-sm': '30px',
      '--tnzi-ai-button-font-weight': '600',
      '--tnzi-ai-tag-height-sm': '20px',
    });
    expect(out.dark).toEqual({});
  });

  it('keeps the dark and contrast layers apart', () => {
    const out = compileAiTheme({
      common: { bg: '#fff' },
      dark: { common: { bg: '#000' } },
      contrast: { common: { border: '#333' }, dark: { common: { border: '#ccc' } } },
    });
    expect(out.light).toEqual({ '--tnzi-ai-bg': '#fff' });
    expect(out.dark).toEqual({ '--tnzi-ai-bg': '#000' });
    expect(out.contrastLight).toEqual({ '--tnzi-ai-border': '#333' });
    expect(out.contrastDark).toEqual({ '--tnzi-ai-border': '#ccc' });
  });

  it('spreads radiusBase over every corner role', () => {
    const out = compileAiTheme({ common: { radiusBase: 6 } });
    expect(out.light['--tnzi-ai-radius-inner']).toBe('3px');
    expect(out.light['--tnzi-ai-radius-control']).toBe('6px');
    expect(out.light['--tnzi-ai-radius-surface']).toBe('9px');
    expect(out.light['--tnzi-ai-radius-modal']).toBe('15px');
    expect(out.light['--tnzi-ai-control-radius-tiny']).toBe('4px');
    expect(out.light['--tnzi-ai-control-radius-lg']).toBe('8px');
    expect(radiiFromBase(8)['radius-surface']).toBe(DEFAULT_METRICS['radius-surface']);
  });

  it('lets an explicit corner win over the base', () => {
    const out = compileAiTheme({ common: { radiusBase: 6, radiusSurface: '14px' } });
    expect(out.light['--tnzi-ai-radius-surface']).toBe('14px');
  });

  it('scales every metric and every px value it is given', () => {
    const out = compileAiTheme({ common: { scale: 1.25, padSm: '10px', fillCard: 'rgba(0,0,0,.03)' } });
    expect(out.light['--tnzi-ai-height-sm']).toBe('35px');
    expect(out.light['--tnzi-ai-font-size-sm']).toBe('16.5px');
    expect(out.light['--tnzi-ai-pad-sm']).toBe('12.5px');
    expect(out.light['--tnzi-ai-fill-card']).toBe('rgba(0,0,0,.03)');
  });

  it('writes nothing for the metrics at scale 1', () => {
    expect(compileAiTheme({ common: { scale: 1 } }).light).toEqual({});
  });

  it('throws on an unknown block or component key, or drops it when asked', () => {
    expect(() => compileAiTheme({ Button: { nope: '1px' } } as never)).toThrow(/Unknown theme key "Button.nope"/);
    expect(() => compileAiTheme({ Bogus: {} } as never)).toThrow(/Unknown theme key "Bogus"/);
    const out = compileAiTheme({ Button: { nope: '1px' }, common: { bg: '#fff' } } as never, { unknownKeys: 'drop' });
    expect(out.light).toEqual({ '--tnzi-ai-bg': '#fff' });
    expect(out.dropped).toEqual(['Button.nope']);
  });

  it('refuses a common key that is not a camelCase name', () => {
    expect(() => compileAiTheme({ common: { 'bg;x': '#fff' } } as never)).toThrow(/Unknown theme key/);
    expect(() => compileAiTheme({ common: { 'Bg': '#fff' } } as never)).toThrow(/Unknown theme key/);
  });

  it.each(['red; color: blue', 'a}b', '</style>', 'x /* y', 'url(\\61)', ''])('refuses %j, which is not one CSS value', (value) => {
    expect(() => compileAiTheme({ common: { bg: value } })).toThrow(TypeError);
  });

  it('refuses a scale or base that is not a usable number', () => {
    expect(() => compileAiTheme({ common: { scale: 0 } })).toThrow();
    expect(() => compileAiTheme({ common: { scale: -1 } })).toThrow();
    expect(() => compileAiTheme({ common: { radiusBase: Number.NaN } })).toThrow();
  });
});

describe('aiThemeCss', () => {
  const compiled = compileAiTheme({
    common: { bg: '#fff' },
    dark: { common: { bg: '#000' } },
    contrast: { common: { border: '#333' } },
  });

  it('puts the page theme on :root and its dark layer on the mode classes', () => {
    const css = aiThemeCss(compiled, ':root');
    expect(css).toContain(':root {\n  --tnzi-ai-bg: #fff;\n}');
    expect(css).toContain(".dark, [data-theme='dark'] {\n  --tnzi-ai-bg: #000;\n}");
    expect(css).toContain('@media (prefers-contrast: more) {\n:root {\n  --tnzi-ai-border: #333;\n}');
  });

  it('nests a scope under the mode classes', () => {
    const css = aiThemeCss(compiled, '.t-cfg-9');
    expect(css).toContain(".dark .t-cfg-9, [data-theme='dark'] .t-cfg-9 {");
  });

  it('writes no empty rules', () => {
    expect(aiThemeCss(compileAiTheme({}), ':root')).toBe('');
  });
});
