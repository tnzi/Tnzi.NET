import { afterEach, describe, it, expect } from 'vitest';
import {
  applyAiTheme,
  createScopedAiTheme,
  currentAiThemeCss,
  registerAiTheme,
  resetAiTheme,
} from '../../src/theme/apply';

function styleText(): string {
  return document.head.querySelector('style[data-tnzi-ai-themes]')?.textContent ?? '';
}

afterEach(() => {
  resetAiTheme();
  resetAiTheme('appearance');
});

describe('applyAiTheme', () => {
  it('writes the theme into one managed style element', () => {
    const remove = applyAiTheme({ common: { bg: '#123456' } });
    expect(styleText()).toContain('--tnzi-ai-bg: #123456;');
    expect(document.head.querySelectorAll('style[data-tnzi-ai-themes]')).toHaveLength(1);
    remove();
    expect(styleText()).not.toContain('#123456');
  });

  it('replaces a theme under the same key and stacks different keys', () => {
    applyAiTheme({ common: { bg: '#111111' } });
    applyAiTheme({ common: { bg: '#222222' } });
    applyAiTheme({ common: { text: '#333333' } }, { key: 'appearance' });
    const css = currentAiThemeCss();
    expect(css).not.toContain('#111111');
    expect(css).toContain('#222222');
    expect(css).toContain('#333333');
  });

  it('does not let a stale remover take out a newer theme', () => {
    const removeFirst = applyAiTheme({ common: { bg: '#111111' } });
    applyAiTheme({ common: { bg: '#222222' } });
    removeFirst();
    expect(currentAiThemeCss()).toContain('#222222');
  });
});

describe('registerAiTheme', () => {
  it('scopes a named theme to its attribute', () => {
    const remove = registerAiTheme('compact', { common: { heightSm: '24px' } });
    expect(currentAiThemeCss()).toContain("[data-tnzi-ai-theme='compact'] {\n  --tnzi-ai-height-sm: 24px;");
    remove();
    expect(currentAiThemeCss()).not.toContain('compact');
  });

  it.each(['Compact', '1st', "x'] *{", ''])('refuses the name %j', (name) => {
    expect(() => registerAiTheme(name, {})).toThrow(TypeError);
  });
});

describe('createScopedAiTheme', () => {
  it('gives each scope its own class and updates it in place', () => {
    const a = createScopedAiTheme({ common: { bg: '#aaaaaa' } });
    const b = createScopedAiTheme({ common: { bg: '#bbbbbb' } });
    expect(a.className).not.toBe(b.className);
    a.update({ common: { bg: '#cccccc' } });
    const css = currentAiThemeCss();
    expect(css).toContain(`.${a.className} {\n  --tnzi-ai-bg: #cccccc;`);
    expect(css).not.toContain('#aaaaaa');
    a.dispose();
    b.dispose();
    expect(currentAiThemeCss()).not.toContain('t-cfg-');
  });
});
