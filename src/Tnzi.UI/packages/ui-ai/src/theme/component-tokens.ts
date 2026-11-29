/**
 * Component tokens: the keys a theme may set for one component, without the
 * `--tnzi-ai-<component>-` prefix. None of them is declared on `:root`: the
 * component reads `var(--tnzi-ai-<component>-<key>, <its common default>)`, so
 * a common token overridden in a scope still reaches it and the component
 * token, when set, wins (docs/design/ui-ai-design-system.md, 4.1).
 *
 * The block names are the theme's keys (`Button: { radius }`), the kebab
 * names the variable's (`--tnzi-ai-button-radius`).
 * `__tests__/theme/design-tokens.test.ts` holds this table to the stylesheets:
 * every `--tnzi-ai-<component>-<key>` a component reads is listed here, and
 * every entry here is read somewhere.
 */
export const AI_COMPONENT_TOKENS = {
  Button: { prefix: 'button', keys: ['radius', 'font-weight'] },
  IconButton: { prefix: 'icon-button', keys: ['radius'] },
  Input: { prefix: 'input', keys: ['radius'] },
  Segmented: { prefix: 'segmented', keys: ['radius', 'icon-size'] },
  Tag: { prefix: 'tag', keys: ['height-tiny', 'height-sm', 'height-md', 'height-lg', 'radius'] },
  Notice: { prefix: 'notice', keys: ['font-size', 'radius'] },
  Tooltip: { prefix: 'tooltip', keys: ['font-size', 'radius'] },
  Card: { prefix: 'card', keys: ['radius', 'padding'] },
  Message: { prefix: 'message', keys: ['bubble-radius', 'bubble-padding', 'bubble-max-width', 'action-size', 'action-radius'] },
} as const;

export type AiComponentName = keyof typeof AI_COMPONENT_TOKENS;
