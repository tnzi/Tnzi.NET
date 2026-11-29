/**
 * `@tnzi/ui-ai/uno` - UnoCSS rules over the design-system tokens, for the
 * pieces an app draws itself, so they follow the theme and the scope's size:
 *
 *   h-tz-sm / h-tz-control      height of a tier / of the scope's controls
 *   text-tz-sm / text-tz-prose  font size of a step
 *   type-tz-body                font size and pixel line height of a text style
 *   font-tz-heading             weight by use
 *   rounded-tz-surface          corner by role
 *   p-tz-md, px-tz-lg, gap-tz-sm, m-tz-...   spacing (raw scale, pad-*, gap-*)
 *   bg-tz-fill-card, bg-tz-surface-muted     a fill or surface token
 *   w-tz-md                     a named width
 *
 *   import { presetTnziAi } from '@tnzi/ui-ai/uno'
 *   export default defineConfig({ presets: [presetWind4(), presetTnziAi()] })
 *
 * Typed structurally (no `unocss` import), so the package has no dependency on it.
 */
type CssObject = Record<string, string>;
type DynamicRule = [RegExp, (match: RegExpMatchArray) => CssObject | undefined];

export interface TnziAiUnoPreset {
  name: string;
  rules: DynamicRule[];
}

const v = (name: string): string => `var(--tnzi-ai-${name})`;

const TIERS = 'tiny|sm|md|lg';
const FONT_STEPS = '2xs|xs|sm|md|prose|lg|xl|2xl|3xl|4xl';
const TYPE_STYLES = 'caption|body-lg|body|prose|title|heading|page-title|display|code';
const WEIGHTS = 'regular|control|badge|heading|strong';
const RADII = 'inner|control|surface|modal|pill';
const SPACE = '3xs|2xs|xs|sm|md|lg|xl|2xl|3xl|4xl';
const WIDTHS = '2xs|xs|sm|md|lg|xl';
const FILLS =
  'fill-secondary|fill-secondary-hover|fill-secondary-press|fill-ghost-hover|fill-ghost-selected|fill-card|fill-card-hover|fill-disabled|fill-bubble|fill-code|fill-primary|surface|surface-muted|surface-popover|surface-panel|bg';

const SPACING_PROPS: Record<string, string[]> = {
  p: ['padding'], px: ['padding-left', 'padding-right'], py: ['padding-top', 'padding-bottom'],
  pt: ['padding-top'], pr: ['padding-right'], pb: ['padding-bottom'], pl: ['padding-left'],
  m: ['margin'], mx: ['margin-left', 'margin-right'], my: ['margin-top', 'margin-bottom'],
  mt: ['margin-top'], mr: ['margin-right'], mb: ['margin-bottom'], ml: ['margin-left'],
  gap: ['gap'], 'gap-x': ['column-gap'], 'gap-y': ['row-gap'],
};

/** `md` is the raw scale; `pad-md` and `gap-md` the spacing by use. */
function spacingValue(token: string): string {
  return token.startsWith('pad-') || token.startsWith('gap-') ? v(token) : v(`space-${token}`);
}

export function presetTnziAi(): TnziAiUnoPreset {
  const spacingRule: DynamicRule = [
    new RegExp(`^(p|px|py|pt|pr|pb|pl|m|mx|my|mt|mr|mb|ml|gap|gap-x|gap-y)-tz-((?:pad-|gap-)?(?:${SPACE}))$`),
    ([, prop, token]) => {
      const props = SPACING_PROPS[prop!];
      const value = spacingValue(token!);
      return props ? Object.fromEntries(props.map((p) => [p, value])) : undefined;
    },
  ];
  return {
    name: '@tnzi/ui-ai/uno',
    rules: [
      [new RegExp(`^h-tz-(${TIERS})$`), ([, t]) => ({ height: v(`height-${t}`) })],
      [/^h-tz-control$/, () => ({ height: `var(--tnzi-ai-control-height, ${v('height-sm')})` })],
      [new RegExp(`^min-h-tz-(${TIERS})$`), ([, t]) => ({ 'min-height': v(`height-${t}`) })],
      [new RegExp(`^size-tz-(${TIERS})$`), ([, t]) => ({ width: v(`height-${t}`), height: v(`height-${t}`) })],
      [new RegExp(`^text-tz-(${FONT_STEPS})$`), ([, s]) => ({ 'font-size': v(`font-size-${s}`) })],
      [
        new RegExp(`^type-tz-(${TYPE_STYLES})$`),
        ([, s]) => ({ 'font-size': v(`type-${s}-size`), 'line-height': v(`type-${s}-line-height`) }),
      ],
      [new RegExp(`^font-tz-(${WEIGHTS})$`), ([, w]) => ({ 'font-weight': v(`font-weight-${w}`) })],
      [new RegExp(`^rounded-tz-(${RADII})$`), ([, r]) => ({ 'border-radius': v(`radius-${r}`) })],
      [new RegExp(`^bg-tz-(${FILLS})$`), ([, f]) => ({ background: v(f!) })],
      [new RegExp(`^w-tz-(${WIDTHS})$`), ([, w]) => ({ width: v(`width-${w}`) })],
      [/^shadow-tz-(sm|md|lg)$/, ([, s]) => ({ 'box-shadow': v(`shadow-${s}`) })],
      spacingRule,
    ],
  };
}
