import type { App } from 'vue'
import type { Pinia } from 'pinia'
import piniaPluginPersistedstate from 'pinia-plugin-persistedstate'
import type { HttpClient } from '@tnzi/core/http'
import type { ThemeMode } from '@tnzi/core/types'
import {
  THEME_CONTEXT_KEY,
  createThemeContext,
  mergeThemeSettings,
  type ThemeColors,
} from '@tnzi/ui'
import '../styles/index.css'
import { TNZI_ADMIN_CLIENT_KEY } from './client'
import { ADMIN_NAIVE_OVERRIDES_KEY, type NaiveOverridesSource } from '../theme/naive-bridge'
import {
  setActiveUiAdapter,
  setLoadingBarAdapter,
  setNotificationAdapter,
} from '@tnzi/core/adapters'
import { createUiAdapter } from '../adapters/create-ui-adapter'
import { createNotificationAdapter } from '../adapters/notification'
import { createLoadingBarAdapter } from '../adapters/loading-bar'
import { installDirectives } from '../directives'
import {
  provideAdminLoginConfig,
  type AdminLoginConfig,
} from './login-config'
import {
  provideAdminDashboardConfig,
  type AdminDashboardConfig,
} from './dashboard-config'
import {
  provideAdminSettingsConfig,
  type AdminSettingsConfig,
} from './settings-config'
import {
  provideAdminChatConfig,
  type AdminChatConfig,
} from './chat-config'
import {
  provideAdminThemeConfig,
  type AdminThemeConfig,
} from './theme-config'
import {
  provideAdminUserCenterConfig,
  type AdminUserCenterConfig,
} from './user-center-config'
import {
  provideAdminShellConfig,
  type AdminShellConfig,
} from './shell-config'
import {
  provideAdminBillingConfig,
  type AdminBillingConfig,
} from './billing-config'

/**
 * Default palette for ui-admin when the consumer hasn't installed
 * `createTnziUi()` upstream. Cyan-500 primary gives admin a distinct
 * identity vs the @tnzi/ui default (Naive green). Consumers wanting a
 * different palette pass `themeOverride: { primary: '...' }`, or install
 * `createTnziUi({ theme: ... })` first to fully take over.
 */
export const DEFAULT_ADMIN_PRIMARY_COLOR = '#06B6D4'
export const DEFAULT_ADMIN_COLORS = {
  primary: '#06B6D4',
  info: '#2080f0',
  success: '#18a058',
  warning: '#f0a020',
  error: '#d03050',
} as const

export interface TnziUiAdminOptions {
  pinia?: Pinia
  installPersistedstate?: boolean
  /**
   * HttpClient that admin bridges use to talk to the backend.
   * If omitted, pages that call `useAdminClient()` will throw, and
   * bridge factories stay on their stub / mock paths.
   */
  client?: HttpClient
  /**
   * Partial theme override applied when this plugin installs its own theme
   * context (i.e. consumer didn't already call `createTnziUi()`). Use to
   * change the admin default primary color away from `#646cff`.
   *
   * When the consumer has already installed `@tnzi/ui`, this option is
   * **ignored** - the consumer's theme wins. Pass to `createTnziUi` instead.
   */
  themeOverride?: Partial<ThemeColors>
  /**
   * Colour mode of the theme context this plugin installs (ignored, like
   * `themeOverride`, when the app installed `createTnziUi()` itself).
   * Default `'auto'`: until someone picks a mode (the header button, the login
   * page's switch, the theme drawer) or the global theme sets one, the admin
   * follows the operating system. A choice is kept in the browser and wins
   * from then on.
   */
  defaultMode?: ThemeMode
  /**
   * Raw Naive UI theme overrides, merged section by section over the ones the
   * shell generates from the theme context's palette (a consumer key wins, the
   * generated keys it does not name stay). An object, a `Ref`, or a function
   * of `{ isDark, settings }` that the shell calls again when the mode or the
   * settings change: `({ isDark }) => (isDark ? DARK : LIGHT)` gives naive one
   * set for each mode. `COMPACT_NAIVE_OVERRIDES` is the compact density.
   */
  naiveOverrides?: NaiveOverridesSource
  /**
   * Register the Naive UI message / dialog / notification / loading-bar
   * adapters with `@tnzi/core` (default: true). They call the
   * `window.$message` / `$dialog` / `$notification` / `$loadingBar` handles
   * that `TAdminAppRoot` publishes from inside its provider stack. Set false
   * only to register adapters of your own.
   */
  registerAdapters?: boolean
  /**
   * Phase I.7+ - configuration for the built-in `/login/:module(…)?` route.
   * Pass `brand` + `callbacks.pwdLogin` to get a working login page out of
   * the box; pass `demoAccounts` to render quick-fill buttons.
   *
   * The route still renders without this option, but the 5 form modules
   * behave as placeholders.
   */
  login?: AdminLoginConfig
  /**
   * Phase J / 0.2.71+ - configuration for the built-in Dashboard page.
   * When omitted, the page falls back to `defaultWorkbenchWidgets()`
   * (HeaderBanner + KPIs + business stats + activity timeline + tips).
   * Pass `widgets` to fully control the dashboard, `layout: 'draggable'`
   * to let users re-order cards, and an `addModules` of your own
   * widget components for app-specific cards.
   */
  dashboard?: AdminDashboardConfig
  /**
   * Configuration for the built-in Settings Center page (`/admin/settings`).
   * Pass `sections` to append app-specific sections, `hideGroups` to hide
   * built-in schema groups. When omitted the page renders framework groups only.
   */
  settings?: AdminSettingsConfig
  /**
   * Configuration for the built-in chat feature (TChatHost shell-level widget).
   * When omitted the chat launcher is enabled by default.
   */
  chat?: AdminChatConfig
  /**
   * Global admin theme configuration. `globalSync` (default true) makes the
   * shell load + apply the backend global theme snapshot for every user;
   * `presets` replaces the built-in color-scheme palette.
   */
  theme?: AdminThemeConfig
  /**
   * Configuration for the built-in User Center page (`/admin/user-center`).
   * Hide / regroup / reorder / override built-in sections and append custom
   * ones (`hideSections` / `sectionGroups` / `overrides` / `sections`), plus
   * field-level Profile control (`profile.hideFields`). When omitted the page
   * renders the six built-in sections.
   */
  userCenter?: AdminUserCenterConfig
  /**
   * Chrome-level configuration - currently the host's own chrome `actions`,
   * icon buttons rendered beside the built-in Settings entry in whichever
   * utility strip the active layout mode provides. When omitted the chrome
   * renders exactly its built-ins.
   */
  shell?: AdminShellConfig
  /**
   * Billing standing in the shell (warning banner, suspended screen). Off unless
   * `enabled`; see `AdminBillingConfig`.
   */
  billing?: AdminBillingConfig
}

export interface TnziUiAdminInstance {
  uninstall(): void
}

export function createTnziUiAdmin(app: App, options: TnziUiAdminOptions = {}): TnziUiAdminInstance {
  if (options.installPersistedstate !== false && options.pinia) {
    options.pinia.use(piniaPluginPersistedstate)
  }

  if (options.client) {
    app.provide(TNZI_ADMIN_CLIENT_KEY, options.client)
  }

  // Phase I.7.2+ - install the login config so the built-in `/login/:module(…)?`
  // route can pull consumer-supplied auth callbacks + brand + demo accounts
  // without each consumer needing to override the route component itself.
  // Always provide (even when undefined) so `useAdminLoginConfig()` always
  // resolves to a stable object.
  provideAdminLoginConfig(app, options.login ?? {})

  // Phase J - install the dashboard config so the bundled dashboard page
  // can pull consumer-supplied widget descriptors. Provide null when no
  // config supplied so the page falls back to the bundled default deck.
  if (options.dashboard) {
    provideAdminDashboardConfig(app, options.dashboard)
  }

  // Settings Center - install the consumer-supplied section registry so the
  // built-in Settings page can surface app-specific sections alongside the
  // framework schema groups. Only provided when the consumer opts in.
  if (options.settings) {
    provideAdminSettingsConfig(app, options.settings)
  }

  // Chat config - provide so AdminShellRoot can read enabled/disabled state.
  // Always provide (even when undefined) with a stable empty object so
  // useAdminChatConfig() returns a consistent value.
  provideAdminChatConfig(app, options.chat ?? {})

  // Theme config - provide so AdminShellRoot can wire the global admin
  // theme sync + the preset color schemes. Stable empty object = defaults
  // (global sync on, built-in palette).
  provideAdminThemeConfig(app, options.theme ?? {})

  // User Center - install the consumer-supplied section registry so the built-in
  // personal-center page can hide / regroup / override / append sections. Only
  // provided when the consumer opts in (useAdminUserCenterConfig() falls back to
  // a frozen empty object otherwise).
  if (options.userCenter) {
    provideAdminUserCenterConfig(app, options.userCenter)
  }

  // Chrome config - always provided (stable empty object) so `useChromeActions()`
  // resolves without a null check from every strip that renders host actions.
  provideAdminShellConfig(app, options.shell ?? {})

  // Billing - provided only when enabled, so the shell mounts nothing otherwise.
  provideAdminBillingConfig(app, options.billing)

  if (options.naiveOverrides) {
    app.provide(ADMIN_NAIVE_OVERRIDES_KEY, options.naiveOverrides)
  }

  if (options.registerAdapters !== false) {
    setActiveUiAdapter(createUiAdapter())
    setNotificationAdapter(createNotificationAdapter())
    setLoadingBarAdapter(createLoadingBarAdapter())
  }

  // Install global directives (v-permission, etc).
  installDirectives(app)

  // Provide a fallback `@tnzi/ui` theme context when the consumer has not
  // already installed `createTnziUi()`. Without this, `TThemeDrawer` (mounted
  // by `AdminShellRoot` in 0.2.3+) calls `useTheme()` during setup, the
  // injection fails, and the entire route subtree silently fails to render
  // any of the Phase A features.
  //
  // When we install the fallback, we override the default primary to
  // `#646cff` (soybean-admin signature) so admin apps have a distinct
  // identity vs the site theme. Consumers can opt out by either
  // (a) installing `createTnziUi()` first with their own colors, or
  // (b) passing `themeOverride: { primary: '...' }`.
  //
  // Detection uses `app._context.provides` - an internal-but-stable accessor.
  // The cast to `Record<symbol, unknown>` matches Vue 3.5's own internal type.
  const provides = (app as unknown as {
    _context: { provides: Record<symbol, unknown> }
  })._context.provides
  if (provides[THEME_CONTEXT_KEY] === undefined) {
    const colors: Partial<ThemeColors> = {
      ...DEFAULT_ADMIN_COLORS,
      ...(options.themeOverride ?? {}),
    }
    const defaultThemeCtx = createThemeContext(mergeThemeSettings({ colors, mode: options.defaultMode ?? 'auto' }))
    app.provide(THEME_CONTEXT_KEY, defaultThemeCtx)
  }

  // No global key listener here: the Ctrl/Cmd-K global search belongs to the
  // shell (`TAdminShell`), which opens it and honours `builtinSearch: false`.
  return {
    uninstall() {
      // Nothing to release: everything above is app-scoped (provides,
      // directives, the pinia plugin) and goes with the app.
    },
  }
}

export { registerBrandIcon, type BrandIconData } from './brand-icon'
export { TNZI_ADMIN_CLIENT_KEY, useAdminClient } from './client'
export { TNZI_ADMIN_RUNTIME_KEY, useAdminRuntime } from './runtime'
export { defineAdminApp, normalizeBasePath } from './defineAdminApp'
export { createAdminApp } from './createAdminApp'
export type { CreateAdminAppOptions, AdminAppHandle } from './createAdminApp'
// Moved to `@tnzi/ui` on 2026-08-02 with the rest of the login stack.
export { buildDefaultLoginCallbacks, codeChannelFields, type AdminAuthRuntime } from '@tnzi/ui'
export { installDirectives, vPermission, vModule } from '../directives'
export type { DefineAdminAppOptions, DefineAdminAppResult } from './defineAdminApp'
export { PUBLIC_PAGE_ROUTE_NAMES } from './route-transforms'
export type { AdminPublicPage } from './route-transforms'
export { confirmAdminAppUpdate } from './app-update-config'
export type { AdminAppUpdateConfig } from './app-update-config'
export {
  ADMIN_LOGIN_CONFIG_KEY,
  provideAdminLoginConfig,
  useAdminLoginConfig,
  type AdminLoginConfig,
} from './login-config'
export {
  ADMIN_DASHBOARD_CONFIG_KEY,
  provideAdminDashboardConfig,
  useAdminDashboardConfig,
  type AdminDashboardConfig,
} from './dashboard-config'
export {
  ADMIN_SETTINGS_CONFIG_KEY,
  provideAdminSettingsConfig,
  useAdminSettingsConfig,
  type AdminSettingsConfig,
  type AdminSettingsSection,
} from './settings-config'
export type { HiddenSettings } from '../components/settings/settings-visibility'
export {
  ADMIN_DEEP_LINK_KEY,
  resolveDeepLinkConfig,
  tryInjectDeepLinkConfig,
  type AdminDeepLinkConfig,
  type ResolvedDeepLinkConfig,
} from './deep-link-config'
export {
  ADMIN_CHAT_CONFIG_KEY,
  provideAdminChatConfig,
  useAdminChatConfig,
  type AdminChatConfig,
} from './chat-config'
export {
  ADMIN_THEME_CONFIG_KEY,
  provideAdminThemeConfig,
  useAdminThemeConfig,
  type AdminThemeConfig,
  type ThemeColorPreset,
} from './theme-config'
export {
  BUILTIN_APPEARANCE_PRESETS,
  applyAppearancePreset,
  type AdminThemePreset,
} from '../theme/appearance-presets'
export {
  surfaceTone,
  isDarkSurface,
  relativeLuminance,
  perceivedBrightness,
  type SurfaceTone,
} from '../theme/surfaceTone'
export {
  ADMIN_USER_CENTER_CONFIG_KEY,
  provideAdminUserCenterConfig,
  useAdminUserCenterConfig,
  type AdminUserCenterConfig,
  type AdminUserCenterSection,
  type AdminUserCenterProfileConfig,
  type UserCenterBuiltInSectionKey,
  type UserCenterProfileField,
  type UserCenterIdentityField,
  type UserCenterReadonlyField,
} from './user-center-config'
export {
  ADMIN_BILLING_CONFIG_KEY,
  provideAdminBillingConfig,
  useAdminBillingConfig,
  type AdminBillingConfig,
  type AdminBillingShellState,
  type ResolvedAdminBillingConfig,
} from './billing-config'
export {
  ADMIN_SHELL_CONFIG_KEY,
  provideAdminShellConfig,
  useAdminShellConfig,
  type AdminShellConfig,
  type AdminChromeAction,
} from './shell-config'
export {
  fetchAdminManifest,
  type AdminManifest,
  type AdminManifestModule,
  type AdminManifestEntity,
} from '../services/admin-manifest'
export {
  fetchAdminShellModules,
  fetchAdminShellSignal,
  normalizeModuleName,
  type AdminShellModule,
  type AdminShellModules,
} from '../services/admin-shell-modules'
