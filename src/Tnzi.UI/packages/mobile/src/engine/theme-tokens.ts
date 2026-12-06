/**
 * The engine variable each `--tnzi-mobile-*` theme token drives, as
 * `theme-tokens.css` declares it. The public token list
 * (`MOBILE_THEME_TOKENS`) names no engine variable; a unit test keeps the
 * three in step.
 */
export const ENGINE_TOKEN_VARIABLES: Readonly<Record<string, string>> = {
  'primary': '--f7-theme-color',
  'primary-rgb': '--f7-theme-color-rgb',
  'text': '--f7-text-color',
  'font-family': '--f7-font-family',
  'font-size': '--f7-font-size',
  'page-bg': '--f7-page-bg-color',
  'bars-bg': '--f7-bars-bg-color',
  'bars-text': '--f7-bars-text-color',
  'bars-border': '--f7-bars-border-color',
  'list-bg': '--f7-list-strong-bg-color',
  'list-border': '--f7-list-item-border-color',
  'list-radius': '--f7-list-inset-border-radius',
  'list-title': '--f7-list-item-title-text-color',
  'list-after': '--f7-list-item-after-text-color',
  'block-title': '--f7-block-title-text-color',
  'button-radius': '--f7-button-border-radius',
  'sheet-bg': '--f7-sheet-bg-color',
  'sheet-radius': '--f7-sheet-border-radius',
  'panel-bg': '--f7-panel-bg-color',
  'dialog-bg': '--f7-dialog-bg-color',
  'messagebar-bg': '--f7-messagebar-bg-color',
  'glass-bg': '--f7-glass-bg-color',
  'glass-shadow': '--f7-glass-shadow',
};
