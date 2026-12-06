/**
 * `@tnzi/ui-ai/theme`
 *
 * The defaults ship as CSS in `@tnzi/ui-ai/style.css` (light on `:root`, dark
 * under `.dark` / `[data-theme="dark"]`). A theme object changes them:
 *
 *   defineAiTheme   a typed theme (common tokens, component blocks, dark, contrast)
 *   applyAiTheme    for the whole page (returns its remover)
 *   registerAiTheme as `data-tnzi-ai-theme="<name>"`, for any subtree
 *   TConfigProvider (controls) for one subtree, with its size
 *
 * docs/design/ui-ai-design-system.md describes the tokens.
 */
export {
  defineAiTheme,
  compileAiTheme,
  aiThemeCss,
  radiiFromBase,
  DEFAULT_METRICS,
  AI_COMPONENT_TOKENS,
  commonTokenVar,
  type AiTheme,
  type AiThemeLayer,
  type AiCommonTokens,
  type AiTokenName,
  type AiComponentName,
  type CompiledAiTheme,
  type CompileAiThemeOptions,
  type CompileResult,
  type CssVarMap,
} from './compile';

export { AI_TOKEN_NAMES } from './token-names';

export {
  applyAiTheme,
  resetAiTheme,
  registerAiTheme,
  createScopedAiTheme,
  type ApplyAiThemeOptions,
  type ScopedAiTheme,
} from './apply';

/* The flat key format of `AiThemeSnapshotV1.ai`, which the snapshot types name. */
export type { AiThemeTokens } from './tokens';

export {
  AI_THEME_SNAPSHOT_VERSION,
  applyAiThemeSnapshot,
  buildAiThemeSnapshot,
  isValidAiThemeSnapshot,
  type AiThemeSnapshot,
  type AiThemeSnapshotV1,
  type BuildAiThemeSnapshotInput,
} from './snapshot';
