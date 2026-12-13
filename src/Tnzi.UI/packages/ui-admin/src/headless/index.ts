export * from './useColumnSettings'
export * from './row-actions'
export * from './useBatchActions'
export * from './useFormModal'
export * from './useCrudPage'
// Pickers that need the WHOLE set: the backend clamps pageSize to 100 silently, so a
// single large page is never the answer (2026-09-12).
export * from './fetchAllPages'
export * from './permission-gates'
export * from './useChildCollection'
export * from './defineEnumMeta'
export * from './createAuditHumanizer'
export * from './useEmptyCreateCta'
export * from './useAdminMenu'
export * from './usePermissionGuard'
export * from './useModuleAvailability'
export * from './useUserCenterBadge'
export * from './useRealtimeHub'
export * from './useTabContext'
export * from './useTabTitle'
export * from './use-breadcrumb'
// The login stack's rules live in `@tnzi/ui` as library-neutral `IFormRule`s;
// this package binds them to Naive UI's NForm.
export type { Translate, FormRules } from '@tnzi/ui'
export * from './useNaiveFormRules'
export * from './useNaiveForm'
export * from './useEcharts'
export * from './chart-colors'
export * from './useRouteProgress'
export * from './useBreakpoint'
export * from './useAdminLocale'
export * from './useFileUrl'
export * from './useChatSound'
export * from './chat-sounds'
export * from './settings-model-choice'
export * from './useChatRealtime'
// 0.2.72+ (B5): exposed for advanced consumers who want the layout-mode
// derivations without mounting TAdminShell (e.g. building a custom
// shell, headless E2E checks).
export * from './useAdminShellLayout'
export { useDetail } from './useDetail'
export type { DetailMode, DetailAction, DetailLayout, DetailSection, UseDetailOptions, UseDetailReturn } from './useDetail'
export { useGlobalTheme } from './useGlobalTheme'
export type { GlobalThemeController, UseGlobalThemeOptions } from './useGlobalTheme'
export { waitForClientToken } from './waitForClientToken'
// Finance headless layer: shared reporting period, owner/accountant view
// mode, and general-ledger drill-down.
export * from './useFinancePeriod'
export * from './useFinanceViewMode'
export * from './useGlDrilldown'

// --- URL-state primitives --------------------------------------------------
// `useDetail` + `TDetailHost` remain the only sanctioned way to build a detail
// surface; these are the layer underneath it, surfaced because the
// content-page standard documents them as available (a doc promising an import
// that does not resolve is worse than no doc).
export * from './query-scope'
export * from './useSectionRoute'

// Re-measures naive-ui's active-tab underline when a tab label changes size
// after mount (a lazily-loaded count / status badge). `TTabsPage` rides it;
// exposed because any page that hand-rolls `NTabs` has the same gap.
export * from './useTabBarSync'

// Feedback through naive's message API that never throws when no provider is
// mounted (falls back to the console).
export * from './useSafeMessage'

// Form hosts: a parent that validates the forms rendered inside it
// (`TSchemaForm` registers with the nearest one), and the address-field model
// for hosts that draw their own address inputs.
export {
  FORM_HOST_KEY,
  createFormHost,
  provideFormHost,
  useFormHost,
  useFormHostRegistration,
} from './form-host'
export type { FormHost, FormHostParticipant } from './form-host'
export { useAddressFields } from './useAddressFields'
export type { AddressField, AddressFieldKey, UseAddressFieldsOptions } from './useAddressFields'

// Drag-and-keyboard reordering (attachments, workbench cards, card grids).
export * from './useReorderable'

// Overlay theming - the hook behind `TOverlayTheme`. Needed by anyone who has
// to hand-roll an NModal/NDrawer instead of using TModalShell/TDrawerShell,
// which is exactly when the content-area dark-card theme leaks into it.
export * from './useOverlayTheme'

// --- Login-page building blocks --------------------------------------------
// An app replacing the login route component (`defineAdminApp({ loginComponent })`)
// has to re-derive all of this otherwise: which auth modules the backend
// actually enabled, how to label the account field for the enabled channels,
// the send-code countdown, the captcha challenge, and the OAuth buttons.
// The shell ⇄ module contract for the login page. Lives here (not under
// pages/login/) because the three hooks below build on it, and a headless layer
// must not depend on the page layer.
//
// MOVED to `@tnzi/ui` on 2026-08-02. None of it was admin-specific - it is the
// identity domain's login logic, and `@tnzi/ui-ai` needs the same feature
// gating / captcha / two-factor handling for its own sign-in page. Re-exported
// here (by name, not `export *`, which would pull the whole UI package through
// this barrel) so the ~60 existing import sites keep resolving.
export {
  provideLoginContext,
  useLoginContext,
  LOGIN_CONTEXT_KEY,
  DEFAULT_LOGIN_FEATURES,
  type LoginModule,
  type TwoFactorMethodName,
  type TwoFactorChallenge,
  type ResendTwoFactorResult,
  type LoginCaptchaData,
  type PwdLoginPayload,
  type CodeLoginPayload,
  type RegisterPayload,
  type ResetPwdPayload,
  type SendCodePayload,
  type VerifyTwoFactorPayload,
  type LoginCallbackHelpers,
  type LoginCallbacks,
  type LoginUiStyle,
  type LoginSceneState,
  type LoginFeatures,
  type PartialLoginFeatures,
  type LoginThirdPartyProvider,
  type LoginDemoAccount,
  type LoginContext,
  mapAuthConfig,
  mergeFeatures,
  isModuleAvailable,
  firstReachableModule,
  type CodeChannels,
  useCaptcha,
  type UseCaptchaOptions,
  type UseCaptchaReturn,
  buildOAuthProviders,
} from '@tnzi/ui'
export * from './account-type'

// --- Shell / chrome --------------------------------------------------------
// The two chrome commands the shell owns (global search, theme drawer), handed
// down by provide/inject so a layout mode with its own chrome - the desktop
// taskbar, or a consumer's hand-rolled header - can trigger them.
export * from './admin-shell-actions'
// The Settings entry + built-in-menus toggle, and the gate deciding whether to
// show them. Shared by the sidebar footer and the desktop start menu, which has
// no sidebar to put them in.
export * from './useSettingsEntry'
// The host's own chrome actions (`defineAdminApp({ shell: { actions } })`),
// resolved for rendering. Renders in the same two places as the Settings entry
// above - a host action is at parity with a built-in one, not a lesser citizen.
export * from './useChromeActions'
// Menu context (which first-level module a route belongs to) pairs with
// `useAdminShellLayout` for consumers assembling a custom shell.
export * from './useAdminMenuContext'
// Label hygiene shared by the permission matrix and the menu admin surfaces.
export * from './code-label'
// Tab-title flash for background activity (the web-IM "you have a message" cue).
export * from './useTitleFlash'
// Declarative widget grid behind `TWorkbenchLayout`, and the card context a
// widget reads through `useWidget`.
export * from './useWorkbenchLayout'
export { useWidget } from './useWidget'
// Data hook every business widget rides: fires the loader on mount, surfaces
// busy/error through the surrounding card's context, re-runs on refresh.
export * from './useWidgetData'

// --- Realtime --------------------------------------------------------------
// Settings hot-reload (`/hubs/settings`) and the presence auto-away reporter.
export * from './useSettingsRealtime'
export * from './usePresenceActivity'

// --- Desktop layout --------------------------------------------------------
// Per-window route context (what lets N pages mount side by side, each seeing
// its own URL state), the move/resize gesture engine behind the chrome, and the
// marker that tells route-keyed global facilities they are inside a window.
export * from './useWindowRoute'
export * from './useWindowGeometry'
// Window sizing / placement policy: the presets a route names through
// `meta.window`, and the "enough of it is on screen" rule the drag gesture and
// the off-screen rescue both apply.
export * from './window-sizing'
export * from './desktop-panels'
export * from './desktop-window-context'

// --- Viewport height -------------------------------------------------------
// The unit for an inline height bound: `dvh` where the browser has it, `vh`
// where it does not (an inline value it cannot parse is dropped whole).
export { vh, viewportHeightUnit, type ViewportHeightUnit } from './viewport-height'
