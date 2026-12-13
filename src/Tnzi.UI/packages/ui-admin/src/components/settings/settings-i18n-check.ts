/**
 * Development check of the settings center's translations: a module name the
 * active language has no `moduleNames` entry for (settings-module-label.ts), a
 * `[RuntimeSetting]` group or field without an I18n key, or whose key the active language does
 * not have, shows the backend's own text in every language. Nothing on the
 * screen says so (the text reads fine in the language it was written in), so
 * the settings page reports it in the console once per key while developing.
 * ("While developing": `utils/development-build.ts`.)
 */
import type { SettingsCenterGroupDto } from '@tnzi/core/services/system'
import { humanise, translateChromeKey, translatePageKey } from '../../i18n/translate'
import { isDevelopmentBuild } from '../../utils/development-build'
import { hasSettingsModuleLabel, settingsModuleKey } from './settings-module-label'

const TAG = '[tnzi-admin]'

/** Whether `key` resolves in the active language (the same lookup the labels use). */
function hasTranslation(key: string): boolean {
  const resolved = translatePageKey('', key)
  return !!resolved && resolved !== humanise(key)
}

/** One line per untranslated module name, group or field label. */
export function findUntranslatedSettings(groups: readonly SettingsCenterGroupDto[]): string[] {
  const problems: string[] = []
  const modules = new Set(groups.map((g) => g.moduleName).filter(Boolean))
  for (const moduleName of modules) {
    if (!hasSettingsModuleLabel(moduleName)) {
      problems.push(`module "${moduleName}": key "${settingsModuleKey(moduleName)}" is not in the active language's messages, so the nav shows "${moduleName}"`)
    }
  }
  for (const group of groups) {
    if (!group.i18nKey) {
      problems.push(`group "${group.key}" has no I18n key, so its name shows "${group.displayName}" in every language`)
    } else if (!hasTranslation(group.i18nKey)) {
      problems.push(`group "${group.key}": key "${group.i18nKey}" is not in the active language's messages`)
    }
    for (const field of group.fields ?? []) {
      const name = `${group.key}.${field.key}`
      if (!field.i18nKey) {
        problems.push(`setting "${name}" has no I18n key, so its label shows "${field.label}" in every language`)
      } else if (!hasTranslation(field.i18nKey)) {
        problems.push(`setting "${name}": key "${field.i18nKey}" is not in the active language's messages`)
      }
    }
  }
  return problems
}

const reported = new Set<string>()

/**
 * Warn, once per problem per page load, about untranslated settings. A no-op
 * in a production build.
 */
export function warnUntranslatedSettings(
  groups: readonly SettingsCenterGroupDto[],
  warn: (message: string) => void = (message) => console.warn(message),
): void {
  if (!isDevelopmentBuild()) return
  // The language's messages still loading: every key would read as missing.
  if (translateChromeKey('admin.crud.list', '') === '') return
  const fresh = findUntranslatedSettings(groups).filter((p) => !reported.has(p))
  if (!fresh.length) return
  for (const p of fresh) reported.add(p)
  warn(
    `${TAG} Settings center: ${fresh.length} label(s) are not translated. Give the [RuntimeSetting] ` +
      `group or property an I18n key, or for a module name the key shown, and add it to each language's messages:\n  - ${fresh.join('\n  - ')}`,
  )
}

/** Test seam: forget what was reported. */
export function resetUntranslatedSettingsReport(): void {
  reported.clear()
}
