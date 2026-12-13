/**
 * The settings center's left nav groups the `[RuntimeSetting]` groups by their
 * backend module name (`System`, `AI`, `Operations`), which is a code name, not
 * text in the reader's language. Each one is looked up under
 * `admin.modules.system.settings.moduleNames.<name>`: the framework's modules
 * ship there in every bundled language, and a consumer adds its own modules
 * (or renames the framework's) with `extendLocaleMessages`. A module name that
 * is itself an `admin.*` key is translated as it is.
 */
import { translateChromeKey, translatePageKey } from '../../i18n/translate'

export const SETTINGS_MODULE_NAMES_PREFIX = 'admin.modules.system.settings.moduleNames'

/**
 * The key a module name's translation lives under. Characters other than
 * letters, digits and `_` become `_` (a `.` would split the key path), so
 * `Tnzi.Finance` reads `…moduleNames.Tnzi_Finance`.
 */
export function settingsModuleKey(moduleName: string): string {
  if (moduleName.startsWith('admin.') || moduleName.startsWith('tnzi.admin.')) return moduleName
  return `${SETTINGS_MODULE_NAMES_PREFIX}.${moduleName.replace(/[^A-Za-z0-9_]/g, '_')}`
}

/** The module name as the reader sees it: its translation, else the name itself. */
export function settingsModuleLabel(moduleName: string): string {
  if (!moduleName) return moduleName
  if (moduleName.startsWith('admin.') || moduleName.startsWith('tnzi.admin.')) return translatePageKey('', moduleName)
  return translateChromeKey(settingsModuleKey(moduleName), moduleName)
}

/** Whether the active language has a translation for the module name. */
export function hasSettingsModuleLabel(moduleName: string): boolean {
  return translateChromeKey(settingsModuleKey(moduleName), '') !== ''
}
