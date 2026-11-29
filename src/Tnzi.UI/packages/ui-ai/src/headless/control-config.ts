/**
 * Size tiers and the configuration scope of the controls.
 *
 * A control's size is decided, highest first, by its own `size` prop, the
 * nearest `TConfigProvider`, the app-wide configuration (`createAiConfig`), and
 * finally `sm`. On a coarse pointer (a touch screen) the scope's `coarseSize`
 * (default `md`) takes the place of its `size`, so touch targets grow without
 * every page saying so.
 *
 * The decision travels by provide/inject, so it reaches what a menu or a dialog
 * teleports to `<body>`; the CSS of a scope (its control variables, its theme
 * class) is restated on such an overlay's root by `useConfigScopeAttrs`.
 *
 * Imports only `vue`: `@tnzi/ui-ai/controls` carries it.
 */
import {
  computed,
  inject,
  ref,
  toValue,
  type App,
  type ComputedRef,
  type InjectionKey,
  type MaybeRefOrGetter,
  type Ref,
} from 'vue';

export const CONTROL_SIZES = ['tiny', 'sm', 'md', 'lg'] as const;
export type ControlSize = (typeof CONTROL_SIZES)[number];

export const DEFAULT_CONTROL_SIZE: ControlSize = 'sm';
export const DEFAULT_COARSE_CONTROL_SIZE: ControlSize = 'md';

export function isControlSize(value: unknown): value is ControlSize {
  return typeof value === 'string' && (CONTROL_SIZES as readonly string[]).includes(value);
}

/** What a scope says (each field inherited from the enclosing scope when absent). */
export interface ControlScope {
  /** The size of the scope's controls. */
  size: ControlSize;
  /** The size on a coarse pointer; `null` keeps `size` there too. */
  coarseSize: ControlSize | null;
  /** The class of a scoped theme (`TConfigProvider :theme="{...}"`). */
  themeClass?: string;
  /** A registered theme by name (`TConfigProvider theme="compact"`). */
  themeName?: string;
  /** The subtree shows the defaults (`TConfigProvider :theme="null"`). */
  unthemed?: boolean;
}

export const CONTROL_SCOPE_KEY: InjectionKey<ComputedRef<ControlScope>> = Symbol('tnzi-ai-control-scope');

const ROOT_SCOPE: ControlScope = { size: DEFAULT_CONTROL_SIZE, coarseSize: DEFAULT_COARSE_CONTROL_SIZE };

/* One shared reading of the pointer, created on first use. */
let coarse: Ref<boolean> | null = null;
const COARSE_QUERY = '(pointer: coarse)';

/** Whether the primary pointer is coarse (a finger), following changes. */
export function usePointerCoarse(): Ref<boolean> {
  if (coarse) return coarse;
  const state = ref(false);
  coarse = state;
  if (typeof window !== 'undefined' && typeof window.matchMedia === 'function') {
    const query = window.matchMedia(COARSE_QUERY);
    state.value = query.matches;
    query.addEventListener?.('change', (event) => {
      state.value = event.matches;
    });
  }
  return state;
}

/** Test hook: forget the shared pointer reading. */
export function resetPointerCoarseForTests(): void {
  coarse = null;
}

/** The enclosing scope (the app's, or the defaults). */
export function useControlScope(): ComputedRef<ControlScope> {
  const outer = inject(CONTROL_SCOPE_KEY, null);
  return outer ?? computed(() => ROOT_SCOPE);
}

/** The size a scope's controls take now, the pointer considered. */
export function effectiveScopeSize(scope: ControlScope, isCoarse: boolean): ControlSize {
  return isCoarse && scope.coarseSize ? scope.coarseSize : scope.size;
}

/**
 * A control's size: its own prop, else its scope's (on a coarse pointer, the
 * scope's `coarseSize`). Put the result on the root as `data-size`.
 */
export function useControlSize(own: MaybeRefOrGetter<ControlSize | undefined | null>): ComputedRef<ControlSize> {
  const scope = useControlScope();
  const isCoarse = usePointerCoarse();
  return computed(() => {
    const value = toValue(own);
    return isControlSize(value) ? value : effectiveScopeSize(scope.value, isCoarse.value);
  });
}

/** The control variables of a tier, for native fields and hand-made pieces inside a scope. */
export function controlVars(size: ControlSize): Record<string, string> {
  return {
    '--tnzi-ai-control-height': `var(--tnzi-ai-height-${size})`,
    '--tnzi-ai-control-padding-x': `var(--tnzi-ai-control-padding-x-${size})`,
    '--tnzi-ai-control-font-size': `var(--tnzi-ai-control-font-size-${size})`,
    '--tnzi-ai-control-icon-size': `var(--tnzi-ai-control-icon-size-${size})`,
    '--tnzi-ai-control-gap': `var(--tnzi-ai-control-gap-${size})`,
    '--tnzi-ai-control-radius': `var(--tnzi-ai-control-radius-${size})`,
  };
}

export interface ConfigScopeAttrs {
  class: string[];
  style: Record<string, string>;
  'data-tnzi-ai-theme'?: string;
  'data-tnzi-ai-unthemed'?: '';
}

/**
 * What an overlay that teleports out of its scope puts on its own root, so it
 * looks as if it had stayed inside: the scope's theme and control variables.
 * Empty outside any `TConfigProvider`.
 */
export function useConfigScopeAttrs(): ComputedRef<ConfigScopeAttrs> {
  const outer = inject(CONTROL_SCOPE_KEY, null);
  const isCoarse = usePointerCoarse();
  return computed(() => {
    if (!outer) return { class: [], style: {} };
    const scope = outer.value;
    const attrs: ConfigScopeAttrs = {
      class: scope.themeClass ? [scope.themeClass] : [],
      style: controlVars(effectiveScopeSize(scope, isCoarse.value)),
    };
    if (scope.themeName) attrs['data-tnzi-ai-theme'] = scope.themeName;
    if (scope.unthemed) attrs['data-tnzi-ai-unthemed'] = '';
    return attrs;
  });
}

export interface AiConfigOptions {
  /** The app's control size. Default `sm`. */
  size?: ControlSize;
  /** The size on a coarse pointer; `null` keeps `size`. Default `md`. */
  coarseSize?: ControlSize | null;
}

/**
 * The app-wide control scope, as a plugin: `app.use(createAiConfig({ size: 'md' }))`.
 * A page theme is applied separately (`applyAiTheme` from `@tnzi/ui-ai/theme`).
 */
export function createAiConfig(options: AiConfigOptions = {}): { install(app: App): void } {
  if (options.size !== undefined && !isControlSize(options.size)) {
    throw new TypeError(`createAiConfig: size must be one of ${CONTROL_SIZES.join(', ')}.`);
  }
  if (options.coarseSize != null && !isControlSize(options.coarseSize)) {
    throw new TypeError(`createAiConfig: coarseSize must be one of ${CONTROL_SIZES.join(', ')} or null.`);
  }
  const scope: ControlScope = {
    size: options.size ?? DEFAULT_CONTROL_SIZE,
    coarseSize: options.coarseSize === undefined ? DEFAULT_COARSE_CONTROL_SIZE : options.coarseSize,
  };
  return {
    install(app: App) {
      app.provide(CONTROL_SCOPE_KEY, computed(() => scope));
    },
  };
}
