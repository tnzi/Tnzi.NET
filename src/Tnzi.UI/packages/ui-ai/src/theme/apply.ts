/**
 * Where compiled themes live in the page: one `<style data-tnzi-ai-themes>`
 * element, with a rule set per owner (the page's theme, a named theme, each
 * scoped provider). A stylesheet rather than inline styles because a theme has
 * a dark layer and a contrast layer, and an inline style cannot carry a
 * `.dark` selector or a media query; switching modes stays a class toggle.
 *
 * The element is appended to `<head>` after the package stylesheet, so a theme
 * wins over the defaults at equal specificity.
 */
import { aiThemeCss, compileAiTheme, type AiTheme, type CompileAiThemeOptions } from './compile';

const STYLE_ATTRIBUTE = 'data-tnzi-ai-themes';
const NAME_PATTERN = /^[a-z][a-z0-9-]*$/;

const rules = new Map<string, string>();
let styleElement: HTMLStyleElement | null = null;

function render(): void {
  if (typeof document === 'undefined') return;
  if (!styleElement || !styleElement.isConnected) {
    styleElement = document.head.querySelector<HTMLStyleElement>(`style[${STYLE_ATTRIBUTE}]`);
    if (!styleElement) {
      styleElement = document.createElement('style');
      styleElement.setAttribute(STYLE_ATTRIBUTE, '');
      document.head.appendChild(styleElement);
    }
  }
  styleElement.textContent = [...rules.values()].join('\n');
}

function setRules(owner: string, css: string): () => void {
  rules.set(owner, css);
  render();
  return () => {
    if (rules.get(owner) !== css) return;
    rules.delete(owner);
    render();
  };
}

export interface ApplyAiThemeOptions extends CompileAiThemeOptions {
  /**
   * Which page-wide slot this theme takes. Two calls with the same key replace
   * each other; different keys stack in call order (the published appearance
   * uses its own key, so an app's theme and the appearance compose).
   */
  key?: string;
}

/**
 * Applies a theme to the whole page. Returns a function that removes it.
 *
 * @example
 *   applyAiTheme(defineAiTheme({ common: { radiusBase: 6 }, Button: { fontWeight: '600' } }))
 */
export function applyAiTheme(theme: AiTheme, options: ApplyAiThemeOptions = {}): () => void {
  const compiled = compileAiTheme(theme, options);
  return setRules(`page:${options.key ?? 'app'}`, aiThemeCss(compiled, ':root'));
}

/** Removes the page theme applied under `key` (default: the app's own). */
export function resetAiTheme(key = 'app'): void {
  if (!rules.delete(`page:${key}`)) return;
  render();
}

/**
 * Registers a named theme: any element with `data-tnzi-ai-theme="<name>"`
 * (and what it contains) takes it, Vue or not. Returns a function that
 * unregisters it.
 */
export function registerAiTheme(name: string, theme: AiTheme, options: CompileAiThemeOptions = {}): () => void {
  if (!NAME_PATTERN.test(name)) {
    throw new TypeError(`Theme name "${name}" must be lower-case letters, digits and hyphens, starting with a letter.`);
  }
  const compiled = compileAiTheme(theme, options);
  return setRules(`named:${name}`, aiThemeCss(compiled, `[data-tnzi-ai-theme='${name}']`));
}

let nextScope = 0;

export interface ScopedAiTheme {
  /** The class to put on the scope's element. */
  className: string;
  /** Replaces the scope's theme. */
  update(theme: AiTheme): void;
  dispose(): void;
}

/** A theme for one subtree, under a generated class (what `TConfigProvider` uses). */
export function createScopedAiTheme(theme: AiTheme, options: CompileAiThemeOptions = {}): ScopedAiTheme {
  const className = `t-cfg-${++nextScope}`;
  const owner = `scope:${className}`;
  let remove: () => void = () => undefined;
  const update = (next: AiTheme): void => {
    const css = aiThemeCss(compileAiTheme(next, options), `.${className}`);
    remove();
    remove = setRules(owner, css);
  };
  update(theme);
  return { className, update, dispose: () => remove() };
}

/** Test hook: the stylesheet text currently in the page. */
export function currentAiThemeCss(): string {
  return [...rules.values()].join('\n');
}
