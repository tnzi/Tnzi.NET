import { describe, it, expect } from 'vitest';
import { aiThemeCss, compileAiTheme, defineAiTheme, radiiFromBase, DEFAULT_METRICS, DERIVED_TOKENS } from '../../src/theme/compile';
import { contrastRatio } from '../../src/theme/controls-theme';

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
      common: { sidebarBg: '#fff' },
      dark: { common: { sidebarBg: '#000' } },
      contrast: { common: { borderStrong: '#333' }, dark: { common: { borderStrong: '#ccc' } } },
    });
    expect(out.light).toEqual({ '--tnzi-ai-sidebar-bg': '#fff' });
    expect(out.dark).toEqual({ '--tnzi-ai-sidebar-bg': '#000' });
    expect(out.contrastLight).toEqual({ '--tnzi-ai-border-strong': '#333' });
    expect(out.contrastDark).toEqual({ '--tnzi-ai-border-strong': '#ccc' });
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
    const out = compileAiTheme({ Button: { nope: '1px' }, common: { sidebarBg: '#fff' } } as never, { unknownKeys: 'drop' });
    expect(out.light).toEqual({ '--tnzi-ai-sidebar-bg': '#fff' });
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
    common: { sidebarBg: '#fff' },
    dark: { common: { sidebarBg: '#000' } },
    contrast: { common: { borderStrong: '#333' } },
  });

  it('puts the page theme on :root and its dark layer on the mode classes', () => {
    const css = aiThemeCss(compiled, ':root');
    expect(css).toContain(':root {\n  --tnzi-ai-sidebar-bg: #fff;\n}');
    expect(css).toContain(".dark, [data-theme='dark'] {\n  --tnzi-ai-sidebar-bg: #000;\n}");
    expect(css).toContain('@media (prefers-contrast: more) {\n:root {\n  --tnzi-ai-border-strong: #333;\n}');
  });

  it('nests a scope under the mode classes', () => {
    const css = aiThemeCss(compiled, '.t-cfg-9');
    expect(css).toContain(".dark .t-cfg-9, [data-theme='dark'] .t-cfg-9 {");
  });

  it('writes no empty rules', () => {
    expect(aiThemeCss(compileAiTheme({}), ':root')).toBe('');
  });
});

describe('the accent family', () => {
  it('derives the washes, the text colour and what goes on the fill from a hex accent, per mode', () => {
    const out = compileAiTheme({ common: { accent: '#f5c400' } });
    expect(out.light).toMatchObject({
      '--tnzi-ai-accent': '#f5c400',
      '--tnzi-ai-accent-soft': 'rgb(245 196 0 / 0.12)',
      '--tnzi-ai-accent-glow': 'rgb(245 196 0 / 0.32)',
      '--tnzi-ai-accent-border': 'rgb(245 196 0 / 0.32)',
      '--tnzi-ai-on-accent': '#141414',
    });
    const lightText = out.light['--tnzi-ai-accent-text']!;
    expect(contrastRatio(lightText, '#ebebeb')).toBeGreaterThanOrEqual(4.5);
    expect(out.dark['--tnzi-ai-accent-soft']).toBe('rgb(245 196 0 / 0.18)');
    expect(contrastRatio(out.dark['--tnzi-ai-accent-text']!, '#1c1c1c')).toBeGreaterThanOrEqual(4.5);
  });

  it('puts white on a dark accent', () => {
    expect(compileAiTheme({ common: { accent: '#1d4ed8' } }).light['--tnzi-ai-on-accent']).toBe('#ffffff');
  });

  it('lets an explicit member of the family win over the derived one', () => {
    const out = compileAiTheme({ common: { accent: '#f5c400', accentText: '#7a5b00' }, dark: { common: { accentText: '#ffe066' } } });
    expect(out.light['--tnzi-ai-accent-text']).toBe('#7a5b00');
    expect(out.dark['--tnzi-ai-accent-text']).toBe('#ffe066');
  });

  it('derives the dark family from a dark accent of its own', () => {
    const out = compileAiTheme({ common: { accent: '#1d4ed8' }, dark: { common: { accent: '#93c5fd' } } });
    expect(out.dark['--tnzi-ai-accent-soft']).toBe('rgb(147 197 253 / 0.18)');
    expect(out.dark['--tnzi-ai-on-accent']).toBe('#141414');
  });

  it('takes another CSS colour only with its text and on-accent colours', () => {
    expect(() => compileAiTheme({ common: { accent: 'oklch(0.6 0.2 250)' } })).toThrow(/accentText.*onAccent/);
    const out = compileAiTheme({ common: { accent: 'oklch(0.6 0.2 250)', accentText: '#1d4ed8', onAccent: '#fff' } });
    expect(out.light['--tnzi-ai-accent-soft']).toBe('color-mix(in srgb, oklch(0.6 0.2 250) 12%, transparent)');
    expect(out.dark['--tnzi-ai-accent-soft']).toBe('color-mix(in srgb, oklch(0.6 0.2 250) 18%, transparent)');
    expect(out.light['--tnzi-ai-accent-text']).toBe('#1d4ed8');
  });
});

describe('tokens composed from other tokens', () => {
  it('are declared again where a theme changes one of their inputs, so a scope reaches them', () => {
    const out = compileAiTheme({ common: { accent: '#1d4ed8' } });
    expect(out.light['--tnzi-ai-focus-border']).toBe('var(--tnzi-ai-accent-text)');
    expect(out.light['--tnzi-ai-focus-ring-color']).toBe('var(--tnzi-ai-accent-soft)');
    expect(out.light['--tnzi-ai-focus-ring']).toBe('0 0 0 var(--tnzi-ai-focus-ring-width) var(--tnzi-ai-focus-ring-color)');
    expect(out.light['--tnzi-ai-focus-outline']).toBe('var(--tnzi-ai-focus-outline-width) solid var(--tnzi-ai-accent-text)');
    expect(out.light['--tnzi-ai-focus-ring-error']).toBeUndefined();
  });

  it('follow an input set in any layer, and keep a per-mode template per mode', () => {
    const out = compileAiTheme({ dark: { common: { warning: '#ff9f0a' } } });
    expect(out.light['--tnzi-ai-focus-border-warning']).toBe('var(--tnzi-ai-warning)');
    expect(out.light['--tnzi-ai-reasoning-bg']).toBe(DERIVED_TOKENS['reasoning-bg']![0]);
    expect(out.dark['--tnzi-ai-reasoning-bg']).toBe(DERIVED_TOKENS['reasoning-bg']![1]);
  });

  it('are left alone when the theme sets them itself', () => {
    const out = compileAiTheme({ common: { text: '#111111', chatUserText: '#222222' } });
    expect(out.light['--tnzi-ai-chat-user-text']).toBe('#222222');
    expect(out.light['--tnzi-ai-chat-assistant-text']).toBe('var(--tnzi-ai-text)');
  });

  it('carry the five conversation sizes with their root, in a scope and under scale', () => {
    const rooted = compileAiTheme({ common: { chatFontSizeRoot: '16px' } }).light;
    expect(rooted['--tnzi-ai-chat-font-size-root']).toBe('16px');
    expect(rooted['--tnzi-ai-chat-font-size-body']).toBe('var(--tnzi-ai-chat-font-size-root)');
    expect(rooted['--tnzi-ai-chat-font-size-caption']).toBe('calc(var(--tnzi-ai-chat-font-size-root) * 12 / 15)');
    const scaled = compileAiTheme({ common: { scale: 1.2 } }).light;
    expect(scaled['--tnzi-ai-chat-font-size-root']).toBe('18px');
    expect(scaled['--tnzi-ai-chat-font-size-label']).toBe('calc(var(--tnzi-ai-chat-font-size-root) * 13 / 15)');
  });

  it('are not written when nothing they read changes', () => {
    expect(compileAiTheme({ common: { heightSm: '30px' } }).light).toEqual({ '--tnzi-ai-height-sm': '30px' });
  });
});
