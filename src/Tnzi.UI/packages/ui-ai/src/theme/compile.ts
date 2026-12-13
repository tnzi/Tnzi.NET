/**
 * The theme object and its compiler: a typed description of what a product
 * changes, turned into the `--tnzi-ai-*` variables the stylesheet reads.
 *
 * ```ts
 * const theme = defineAiTheme({
 *   common: { radiusBase: 6, fontSizeSm: '14px', fillPrimary: '#f5c400' },
 *   Button: { fontWeight: '600' },
 *   dark: { common: { surfaceMuted: '#2a2a28' } },
 *   contrast: { common: { borderWidth: '2px' } },
 * })
 * ```
 *
 * - `common` keys are the stylesheet's own token names in camelCase
 *   (`fillSecondary` is `--tnzi-ai-fill-secondary`); a component block's keys
 *   are that component's tokens (`Button.fontWeight` is
 *   `--tnzi-ai-button-font-weight`). Both directions come from the same two
 *   lists (`token-names.ts`, `component-tokens.ts`), so there is no hand-kept
 *   mapping to drift.
 * - `dark` is applied over the rest in dark mode; what it leaves out holds in
 *   both modes. `contrast` is applied under `prefers-contrast: more` (with a
 *   `dark` of its own).
 * - `common.radiusBase` (a number of px) sets every corner role at once;
 *   `common.scale` multiplies every metric (heights, type, spacing, corners,
 *   widths). Both are worked out here and written as literals: a `calc()` on
 *   `:root` would be resolved there, and a scope that changed the base would
 *   not reach the tokens derived from it.
 * - `common.accent` brings its family with it: the washes, the accent as
 *   readable text in each mode and what goes on the accent fill are worked out
 *   here (`ACCENT_FAMILY`), the way the `@tnzi/ui` theme works them out for
 *   the brand colour. A member the theme sets itself wins.
 * - A token the stylesheet composes from other tokens (the focus ring reads
 *   the accent text and wash) is declared again, as the same template,
 *   wherever a theme sets one of its inputs (`DERIVED_TOKENS`): a `var()`
 *   resolves on the element that declares it, so without this a scoped theme
 *   would change the accent and leave the focus ring in the page's colour.
 *
 * The common keys are checked by their types (derived from the token list),
 * and at run time only for their shape: shipping the list of some 270 names in
 * every entry that applies a theme would cost more than the check is worth. An
 * unknown common key compiles to a variable nothing reads. Component blocks
 * and their keys are checked at run time (their lists are short).
 *
 * This module imports nothing but the component list and the colour arithmetic
 * of `controls-theme.ts`, so `@tnzi/ui-ai/controls` can carry it (gate:
 * conventions/controls-entry.test.ts).
 */
import type { AiTokenName } from './token-names';
import { AI_COMPONENT_TOKENS, type AiComponentName } from './component-tokens';
import { controlsAccentVars, isHexColor } from './controls-theme';

type CamelCase<S extends string> = S extends `${infer Head}-${infer Tail}` ? `${Head}${Capitalize<CamelCase<Tail>>}` : S;

/** The common block: every stylesheet token, plus the two derived knobs. */
export type AiCommonTokens = { [K in AiTokenName as CamelCase<K>]?: string } & {
  /** Base corner in px: inner = base/2, control = base, surface = 1.5x, modal = 2.5x, tiny/lg controls -2/+2. */
  radiusBase?: number;
  /** Multiplies every metric token (and every px value given here). 1 is the default size. */
  scale?: number;
};

type ComponentBlock<C extends AiComponentName> = {
  [K in (typeof AI_COMPONENT_TOKENS)[C]['keys'][number] as CamelCase<K>]?: string;
};

/** One layer of a theme: the common tokens and the component blocks. */
export type AiThemeLayer = { common?: AiCommonTokens } & { [C in AiComponentName]?: ComponentBlock<C> };

export interface AiTheme extends AiThemeLayer {
  /** Applied over the rest in dark mode. */
  dark?: AiThemeLayer;
  /** Applied under `prefers-contrast: more`; its own `dark` over that in dark mode. */
  contrast?: AiThemeLayer & { dark?: AiThemeLayer };
}

export type CssVarMap = Record<string, string>;

export interface CompiledAiTheme {
  light: CssVarMap;
  dark: CssVarMap;
  contrastLight: CssVarMap;
  contrastDark: CssVarMap;
}

export interface CompileAiThemeOptions {
  /**
   * What to do with a key that is not a token: `throw` (the default; a typo in
   * code should fail loudly) or `drop` (data saved earlier, such as a published
   * appearance, should not stop the app from starting). Dropped keys are
   * returned in `CompileResult.dropped`.
   */
  unknownKeys?: 'throw' | 'drop';
}

/** Identity with a type: gives a theme literal its checked shape. */
export function defineAiTheme<const T extends AiTheme>(theme: T): T {
  return theme;
}

const PREFIX = '--tnzi-ai-';

function camel(kebab: string): string {
  return kebab.replace(/-([a-z0-9])/g, (_, c: string) => c.toUpperCase());
}

/** `fontSize2xs` -> `font-size-2xs`: a hyphen before each capital and before a digit run after a letter. */
export function commonTokenVar(key: string): string | null {
  if (!/^[a-z][a-zA-Z0-9]*$/.test(key)) return null;
  return PREFIX + key.replace(/([A-Z])/g, '-$1').replace(/([a-z])(\d)/g, '$1-$2').toLowerCase();
}

const COMPONENT_VAR = new Map<string, Map<string, string>>(
  Object.entries(AI_COMPONENT_TOKENS).map(([block, { prefix, keys }]) => [
    block,
    new Map<string, string>((keys as readonly string[]).map((key) => [camel(key), `${PREFIX}${prefix}-${key}`])),
  ]),
);

/**
 * The metric tokens and their stylesheet defaults in px: what `scale`
 * multiplies. `__tests__/theme/design-tokens.test.ts` holds these to
 * `styles/tokens.css`.
 */
export const DEFAULT_METRICS: Readonly<Record<string, number>> = {
  'height-tiny': 22, 'height-sm': 28, 'height-md': 34, 'height-lg': 40,
  'control-padding-x-tiny': 8, 'control-padding-x-sm': 10, 'control-padding-x-md': 14, 'control-padding-x-lg': 16,
  'control-font-size-tiny': 12, 'control-font-size-sm': 13, 'control-font-size-md': 14, 'control-font-size-lg': 16,
  'control-icon-size-tiny': 14, 'control-icon-size-sm': 16, 'control-icon-size-md': 16, 'control-icon-size-lg': 18,
  'control-gap-tiny': 4, 'control-gap-sm': 6, 'control-gap-md': 6, 'control-gap-lg': 8,
  'control-radius-tiny': 6, 'control-radius-sm': 8, 'control-radius-md': 8, 'control-radius-lg': 10,
  'row-height-sm': 32, 'row-height-md': 40, 'row-height-lg': 52,
  'font-size-2xs': 11, 'font-size-xs': 12, 'font-size-sm': 13, 'font-size-md': 14, 'font-size-prose': 15,
  'font-size-lg': 16, 'font-size-xl': 18, 'font-size-2xl': 22, 'font-size-3xl': 28, 'font-size-4xl': 36,
  'chat-font-size-root': 15,
  'type-caption-size': 12, 'type-caption-line-height': 18,
  'type-body-size': 13, 'type-body-line-height': 20,
  'type-body-lg-size': 14, 'type-body-lg-line-height': 22,
  'type-prose-size': 15, 'type-prose-line-height': 21,
  'type-title-size': 14, 'type-title-line-height': 20,
  'type-heading-size': 18, 'type-heading-line-height': 26,
  'type-page-title-size': 22, 'type-page-title-line-height': 30,
  'type-display-size': 28, 'type-display-line-height': 36,
  'type-code-size': 13, 'type-code-line-height': 20,
  'space-3xs': 2, 'space-2xs': 4, 'space-xs': 6, 'space-sm': 8, 'space-md': 12,
  'space-lg': 16, 'space-xl': 20, 'space-2xl': 24, 'space-3xl': 32, 'space-4xl': 48,
  'pad-xs': 6, 'pad-sm': 8, 'pad-md': 12, 'pad-lg': 16, 'pad-xl': 24,
  'gap-xs': 4, 'gap-sm': 8, 'gap-md': 12, 'gap-lg': 16, 'gap-xl': 24,
  'radius-inner': 4, 'radius-control': 8, 'radius-surface': 12, 'radius-modal': 20,
  'width-2xs': 80, 'width-xs': 120, 'width-sm': 160, 'width-md': 240, 'width-lg': 320, 'width-xl': 480,
  'menu-width-sm': 160, 'menu-width-md': 200, 'menu-width-lg': 240,
  'popover-width-sm': 240, 'popover-width-md': 300, 'popover-width-lg': 360,
  'setting-control-width': 240, 'menu-padding': 4,
  'page-width-narrow': 640, 'page-width-default': 1040, 'page-width-wide': 1240,
};

/** Corner roles from one base (px). */
export function radiiFromBase(base: number): Record<string, number> {
  return {
    'radius-inner': base / 2,
    'radius-control': base,
    'radius-surface': base * 1.5,
    'radius-modal': base * 2.5,
    'control-radius-tiny': Math.max(0, base - 2),
    'control-radius-sm': base,
    'control-radius-md': base,
    'control-radius-lg': base + 2,
  };
}

/* A value goes into a stylesheet as text, and appearance data can come from an
   admin form: anything that could close the declaration or the rule is refused. */
const UNSAFE_VALUE = /[;{}<>]|\/\*|\\/;

function checkValue(key: string, value: unknown): string {
  if (typeof value !== 'string' && typeof value !== 'number') {
    throw new TypeError(`Theme token "${key}" must be a string, got ${typeof value}.`);
  }
  const text = String(value).trim();
  if (!text || UNSAFE_VALUE.test(text)) {
    throw new TypeError(`Theme token "${key}" has a value that is not a single CSS value: ${JSON.stringify(text)}.`);
  }
  return text;
}

const ACCENT = `${PREFIX}accent`;

/** The tokens that follow `common.accent`: worked out from it unless the theme sets them. */
export const ACCENT_FAMILY = ['accent-soft', 'accent-glow', 'accent-border', 'accent-text', 'on-accent'] as const;

/* The stylesheet's washes: the soft wash is stronger in dark mode, where a 12%
   tint of most colours disappears into the canvas. */
const ACCENT_WASH = { soft: { light: 0.12, dark: 0.18 }, glow: 0.32, border: 0.32 } as const;

/**
 * An accent's family for one mode. A hex colour gets all of it, computed the
 * way the `@tnzi/ui` theme computes the brand's (`controlsAccentVars`); any
 * other CSS colour gets the washes by `color-mix`, and the theme has to give
 * `accentText` and `onAccent` itself, since no stylesheet can work out a
 * readable colour.
 */
function accentFamily(accent: string, mode: 'light' | 'dark', where: string, own: CssVarMap): CssVarMap {
  const soft = ACCENT_WASH.soft[mode];
  if (!isHexColor(accent)) {
    const missing = ['accent-text', 'on-accent'].filter((name) => !own[`${PREFIX}${name}`]);
    if (mode === 'light' && missing.length) {
      throw new TypeError(
        `Theme "${where}common.accent" is not a hex colour, so its text and on-accent colours cannot be worked out: `
        + 'give a hex colour, or set accentText and onAccent beside it.',
      );
    }
    const mix = (amount: number): string => `color-mix(in srgb, ${accent} ${amount * 100}%, transparent)`;
    return {
      [`${PREFIX}accent-soft`]: mix(soft),
      [`${PREFIX}accent-glow`]: mix(ACCENT_WASH.glow),
      [`${PREFIX}accent-border`]: mix(ACCENT_WASH.border),
    };
  }
  const vars = controlsAccentVars(accent);
  const rgb = vars['--tnzi-primary-rgb'];
  return {
    [ACCENT]: vars['--tnzi-primary'],
    [`${PREFIX}accent-soft`]: `rgb(${rgb} / ${soft})`,
    [`${PREFIX}accent-glow`]: `rgb(${rgb} / ${ACCENT_WASH.glow})`,
    [`${PREFIX}accent-border`]: `rgb(${rgb} / ${ACCENT_WASH.border})`,
    [`${PREFIX}accent-text`]: mode === 'light' ? vars['--tnzi-primary-text-on-light'] : vars['--tnzi-primary-text-on-dark'],
    [`${PREFIX}on-accent`]: vars['--tnzi-on-primary'],
  };
}

/**
 * The tokens `styles/tokens.css` composes from other tokens, with the same
 * template; a pair is [light, dark] where the dark block composes it
 * differently. `__tests__/theme/design-tokens.test.ts` holds this to the
 * stylesheet. (The accent family reads `@tnzi/ui`'s brand variables instead,
 * and is worked out by `accentFamily`.)
 */
export const DERIVED_TOKENS: Readonly<Record<string, string | readonly [string, string]>> = {
  'focus-border': 'var(--tnzi-ai-accent-text)',
  'focus-ring-color': 'var(--tnzi-ai-accent-soft)',
  'focus-ring': '0 0 0 var(--tnzi-ai-focus-ring-width) var(--tnzi-ai-focus-ring-color)',
  'focus-border-error': 'var(--tnzi-ai-danger)',
  'focus-ring-error': '0 0 0 var(--tnzi-ai-focus-ring-width) var(--tnzi-ai-danger-soft)',
  'focus-border-warning': 'var(--tnzi-ai-warning)',
  'focus-ring-warning': '0 0 0 var(--tnzi-ai-focus-ring-width) color-mix(in srgb, var(--tnzi-ai-warning) 18%, transparent)',
  'control-border-hover': 'var(--tnzi-ai-text-tertiary)',
  'focus-outline': 'var(--tnzi-ai-focus-outline-width) solid var(--tnzi-ai-accent-text)',
  'chat-user-text': 'var(--tnzi-ai-text)',
  'chat-assistant-bg': 'var(--tnzi-ai-surface)',
  'chat-assistant-text': 'var(--tnzi-ai-text)',
  'chat-system-bg': 'var(--tnzi-ai-hover)',
  'chat-system-text': 'var(--tnzi-ai-text-secondary)',
  'reasoning-border': 'var(--tnzi-ai-border)',
  'reasoning-bg': [
    'color-mix(in srgb, var(--tnzi-ai-warning) 6%, transparent)',
    'color-mix(in srgb, var(--tnzi-ai-warning) 10%, transparent)',
  ],
  'tool-call-bg': 'var(--tnzi-ai-bg)',
  'chat-font-size-body': 'var(--tnzi-ai-chat-font-size-root)',
  'chat-font-size-label': 'calc(var(--tnzi-ai-chat-font-size-root) * 13 / 15)',
  'chat-font-size-caption': 'calc(var(--tnzi-ai-chat-font-size-root) * 12 / 15)',
  'chat-font-size-badge': 'calc(var(--tnzi-ai-chat-font-size-root) * 11 / 15)',
  'chat-font-size-code': 'calc(var(--tnzi-ai-chat-font-size-root) * 13 / 15)',
  'streaming-cursor': 'var(--tnzi-ai-text)',
  'code-inline-text': 'var(--tnzi-ai-text)',
  'node-active': 'var(--tnzi-ai-info)',
  'node-completed': 'var(--tnzi-ai-success)',
  'node-failed': 'var(--tnzi-ai-danger)',
};

/**
 * The composed tokens a theme reaches: each one that reads (directly or
 * through another composed token) a token some layer sets, and that no layer
 * sets itself.
 */
function derivedTokens(layers: readonly CssVarMap[]): { light: CssVarMap; dark: CssVarMap } {
  const set = new Set(layers.flatMap((layer) => Object.keys(layer)));
  const light: CssVarMap = {};
  const dark: CssVarMap = {};
  let grew = true;
  while (grew) {
    grew = false;
    for (const [name, template] of Object.entries(DERIVED_TOKENS)) {
      const variable = `${PREFIX}${name}`;
      if (set.has(variable)) continue;
      const [lightTemplate, darkTemplate] = typeof template === 'string' ? [template, undefined] : template;
      const reads = [lightTemplate, darkTemplate ?? ''].join(' ').match(/--tnzi-ai-[a-z0-9-]+/g) ?? [];
      if (!reads.some((input) => set.has(input))) continue;
      light[variable] = lightTemplate;
      if (darkTemplate) dark[variable] = darkTemplate;
      set.add(variable);
      grew = true;
    }
  }
  return { light, dark };
}

function round(px: number): string {
  return `${Math.round(px * 2) / 2}px`;
}

function scalePx(value: string, scale: number): string {
  if (scale === 1) return value;
  const match = /^(-?\d+(?:\.\d+)?)px$/.exec(value);
  return match ? round(Number(match[1]) * scale) : value;
}

interface LayerResult {
  vars: CssVarMap;
  dropped: string[];
}

function compileLayer(layer: AiThemeLayer | undefined, scale: number, options: CompileAiThemeOptions, where: string): LayerResult {
  const vars: CssVarMap = {};
  const dropped: string[] = [];
  if (!layer) return { vars, dropped };
  const unknown = (key: string): void => {
    if (options.unknownKeys === 'drop') {
      dropped.push(key);
      return;
    }
    throw new TypeError(`Unknown theme key "${key}".`);
  };
  for (const [block, entries] of Object.entries(layer)) {
    if (entries == null) continue;
    if (block === 'dark' || block === 'contrast') continue;
    if (typeof entries !== 'object') {
      unknown(`${where}${block}`);
      continue;
    }
    const table = block === 'common' ? null : COMPONENT_VAR.get(block);
    if (block !== 'common' && !table) {
      unknown(`${where}${block}`);
      continue;
    }
    for (const [key, value] of Object.entries(entries as Record<string, unknown>)) {
      if (value == null) continue;
      if (block === 'common' && (key === 'radiusBase' || key === 'scale')) continue;
      const name = table ? table.get(key) : commonTokenVar(key);
      if (!name) {
        unknown(`${where}${block}.${key}`);
        continue;
      }
      vars[name] = scalePx(checkValue(`${where}${block}.${key}`, value), scale);
    }
  }
  return { vars, dropped };
}

function positiveNumber(key: string, value: unknown): number | undefined {
  if (value == null) return undefined;
  if (typeof value !== 'number' || !Number.isFinite(value) || value < 0) {
    throw new TypeError(`Theme "${key}" must be a non-negative number.`);
  }
  return value;
}

export interface CompileResult extends CompiledAiTheme {
  /** Keys that were not tokens, when `unknownKeys: 'drop'`. */
  dropped: string[];
}

/** Turns a theme into its variables, per mode and contrast. Throws on a bad value. */
export function compileAiTheme(theme: AiTheme, options: CompileAiThemeOptions = {}): CompileResult {
  const scale = positiveNumber('common.scale', theme.common?.scale) ?? 1;
  if (scale === 0) throw new TypeError('Theme "common.scale" must be greater than 0.');
  const base = positiveNumber('common.radiusBase', theme.common?.radiusBase);

  const light: CssVarMap = {};
  if (scale !== 1) {
    for (const [name, px] of Object.entries(DEFAULT_METRICS)) light[`${PREFIX}${name}`] = round(px * scale);
  }
  if (base !== undefined) {
    for (const [name, px] of Object.entries(radiiFromBase(base))) light[`${PREFIX}${name}`] = round(px * scale);
  }

  const main = compileLayer(theme, scale, options, '');
  const dark = compileLayer(theme.dark, scale, options, 'dark.');
  const contrastLight = compileLayer(theme.contrast, scale, options, 'contrast.');
  const contrastDark = compileLayer(theme.contrast?.dark, scale, options, 'contrast.dark.');

  /* The accent of a layer gives that layer its family; a light layer's accent
     also gives the matching dark layer its dark family, unless that layer has
     an accent of its own. What a layer sets itself is kept. */
  const withAccent = (own: CssVarMap, mode: 'light' | 'dark', accent: string | undefined, where: string): CssVarMap =>
    accent === undefined ? own : { ...accentFamily(accent, mode, where, own), ...own };
  const lightVars = withAccent({ ...light, ...main.vars }, 'light', main.vars[ACCENT], '');
  const darkVars = withAccent(dark.vars, 'dark', dark.vars[ACCENT] ?? main.vars[ACCENT], dark.vars[ACCENT] ? 'dark.' : '');
  const contrastLightVars = withAccent(contrastLight.vars, 'light', contrastLight.vars[ACCENT], 'contrast.');
  const contrastDarkVars = withAccent(
    contrastDark.vars,
    'dark',
    contrastDark.vars[ACCENT] ?? contrastLight.vars[ACCENT],
    contrastDark.vars[ACCENT] ? 'contrast.dark.' : 'contrast.',
  );

  const derived = derivedTokens([lightVars, darkVars, contrastLightVars, contrastDarkVars]);
  return {
    light: { ...lightVars, ...derived.light },
    dark: { ...darkVars, ...derived.dark },
    contrastLight: contrastLightVars,
    contrastDark: contrastDarkVars,
    dropped: [...main.dropped, ...dark.dropped, ...contrastLight.dropped, ...contrastDark.dropped],
  };
}

function block(selector: string, vars: CssVarMap): string {
  const body = Object.entries(vars).map(([name, value]) => `  ${name}: ${value};`).join('\n');
  return body ? `${selector} {\n${body}\n}\n` : '';
}

function darkSelector(scope: string): string {
  if (scope === ':root') return ".dark, [data-theme='dark']";
  return `.dark ${scope}, [data-theme='dark'] ${scope}`;
}

/**
 * The stylesheet text of a compiled theme for one scope: `:root` for the whole
 * page, a class (`.t-cfg-3`) for a `TConfigProvider`, an attribute selector for
 * a named theme.
 */
export function aiThemeCss(compiled: CompiledAiTheme, scope: string): string {
  const dark = darkSelector(scope);
  const contrast = block(scope, compiled.contrastLight) + block(dark, compiled.contrastDark);
  return (
    block(scope, compiled.light)
    + block(dark, compiled.dark)
    + (contrast ? `@media (prefers-contrast: more) {\n${contrast}}\n` : '')
  );
}

/** The inline-style form of a theme's light layer, for a single element. */
export function aiThemeStyle(compiled: CompiledAiTheme): CssVarMap {
  return { ...compiled.light };
}

export { AI_COMPONENT_TOKENS };
export type { AiTokenName, AiComponentName };
