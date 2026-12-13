/**
 * Which of the backend's `[RuntimeSetting]` groups and fields the settings
 * center shows, after the consumer's `hideGroups` / `hideSettings`.
 *
 * A field is hidden on its own when the same setting is edited somewhere else
 * (a dedicated panel of the app's): it must appear once, and hiding its whole
 * group would take the group's unrelated fields with it. A group whose every
 * field is hidden drops out of the nav.
 */
import type { SettingsCenterFieldDto, SettingsCenterGroupDto } from '@tnzi/core/services/system'

/**
 * Settings to hide: field keys as the backend sends them (`Ai:TitleModel`), the
 * same qualified by their group (`ai.Ai:TitleModel`), or a predicate that
 * returns `true` for a field to hide.
 */
export type HiddenSettings =
  | readonly string[]
  | ((field: SettingsCenterFieldDto, group: SettingsCenterGroupDto) => boolean)

export interface SettingsVisibility {
  hideGroups?: readonly string[]
  hideSettings?: HiddenSettings
}

/** A visible group, and whether some of its fields were taken out. */
export interface VisibleSettingsGroup {
  group: SettingsCenterGroupDto
  hasHiddenFields: boolean
}

function fieldHider(
  hide: HiddenSettings | undefined,
): (field: SettingsCenterFieldDto, group: SettingsCenterGroupDto) => boolean {
  if (!hide) return () => false
  if (typeof hide === 'function') return hide
  const keys = new Set(hide.map((k) => k.toLowerCase()))
  return (field, group) =>
    keys.has(field.key.toLowerCase()) || keys.has(`${group.key}.${field.key}`.toLowerCase())
}

export function filterSettingsGroups(
  groups: readonly SettingsCenterGroupDto[],
  visibility: SettingsVisibility | undefined,
): VisibleSettingsGroup[] {
  const hiddenGroups = new Set(visibility?.hideGroups ?? [])
  const isHidden = fieldHider(visibility?.hideSettings)
  const visible: VisibleSettingsGroup[] = []
  for (const group of groups) {
    if (hiddenGroups.has(group.key)) continue
    const fields = group.fields.filter((f) => !isHidden(f, group))
    if (fields.length === group.fields.length) {
      visible.push({ group, hasHiddenFields: false })
    } else if (fields.length > 0) {
      visible.push({ group: { ...group, fields }, hasHiddenFields: true })
    }
  }
  return visible
}

/**
 * "Restore defaults" for a group shown with some fields hidden: the backend's
 * group reset would also reset the hidden ones (edited elsewhere), so only the
 * visible fields that carry an override go back to their defaults (a `null`
 * value removes an override).
 */
export function visibleFieldsReset(group: SettingsCenterGroupDto): Record<string, null> {
  return Object.fromEntries(group.fields.filter((f) => f.isOverridden).map((f) => [f.key, null]))
}
