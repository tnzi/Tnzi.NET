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

describe('an accent in a scope', () => {
  it('brings its family and the focus styles into the scope, per mode', () => {
    const scope = createScopedAiTheme({ common: { accent: '#f5c400' } });
    const css = currentAiThemeCss();
    const light = new RegExp(`\\.${scope.className} \\{[^}]*--tnzi-ai-focus-ring: 0 0 0 var\\(--tnzi-ai-focus-ring-width\\) var\\(--tnzi-ai-focus-ring-color\\);[^}]*\\}`);
    expect(css).toMatch(light);
    expect(css).toMatch(new RegExp(`\\.${scope.className} \\{[^}]*--tnzi-ai-on-accent: #141414;`));
    expect(css).toMatch(new RegExp(`\\.dark \\.${scope.className}, \\[data-theme='dark'\\] \\.${scope.className} \\{[^}]*--tnzi-ai-accent-text: #`));
    scope.dispose();
  });
});

describe('the managed style element', () => {
  function watchWrites(): () => number {
    const element = document.head.querySelector('style[data-tnzi-ai-themes]')!;
    const observer = new MutationObserver(() => undefined);
    observer.observe(element, { childList: true, characterData: true, subtree: true });
    return () => {
      const count = observer.takeRecords().length;
      observer.disconnect();
      return count;
    };
  }

  it('is rewritten once when a scope changes, and not at all when it compiles to the same rules', () => {
    const scope = createScopedAiTheme({ common: { sidebarBg: '#aaaaaa' } });
    let writes = watchWrites();
    scope.update({ common: { sidebarBg: '#aaaaaa' } });
    expect(writes()).toBe(0);
    writes = watchWrites();
    scope.update({ common: { sidebarBg: '#bbbbbb' } });
    expect(writes()).toBeLessThanOrEqual(2);
    expect(styleText()).toContain('#bbbbbb');
    const before = styleText();
    writes = watchWrites();
    scope.update({ common: { sidebarBg: '#bbbbbb' } });
    expect(writes()).toBe(0);
    expect(styleText()).toBe(before);
    scope.dispose();
  });

  it('is left alone when the page theme is applied again unchanged', () => {
    applyAiTheme({ common: { sidebarBg: '#123123' } });
    const writes = watchWrites();
    applyAiTheme({ common: { sidebarBg: '#123123' } });
    expect(writes()).toBe(0);
  });
});
