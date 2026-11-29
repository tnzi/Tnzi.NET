import type { Component, MaybeRefOrGetter } from 'vue'
import type { NavBadgeValue } from '../../utils/nav-badge'
import {
  passesUserCenterSectionGates,
  userCenterSectionGroupKey,
  type AdminUserCenterConfig,
  type UserCenterBuiltInSectionKey,
} from '../../plugin/user-center-config'

/** A built-in section registry entry (declared in UserCenter.vue). */
export interface UserCenterBuiltInDef {
  key: UserCenterBuiltInSectionKey
  component: Component
  group: string
  order: number
  icon: string
  /** Relative i18n key for the nav label (e.g. `nav.profile`). */
  labelKey: string
  /**
   * Module short-name the section's endpoints belong to. A built-in that talks
   * to an optional module is hidden when the backend did not load it, the same
   * gate consumer sections get (fail-open while the signal is unknown).
   */
  module?: string
}

/** A fully-resolved nav section (built-in merged with consumer config, or a
 *  consumer custom section). */
export interface ResolvedUserCenterSection {
  key: string
  label: string
  icon?: string
  /** Stable group key used for `hideGroups` matching (built-in group id or a
   *  custom label). */
  groupKey: string
  /** Display group label. */
  group: string
  order: number
  component: Component | (() => Promise<unknown>)
  /** The consumer section's badge source, untouched (read it with `toValue`
   *  where it renders, so resolution stays independent of the live count).
   *  Built-ins never carry one. */
  badge?: MaybeRefOrGetter<NavBadgeValue>
}

export interface ResolveSectionsDeps {
  /** Page translator (resolves a built-in label key). */
  t: (key: string) => string
  /** Permission gate for consumer custom sections. */
  can: (permission: string) => boolean
  /** Role gate for consumer custom sections (any-of, case-insensitive; an empty list passes). */
  canAnyRole: (roles: readonly string[]) => boolean
  /** Module-availability gate for module-bound built-ins and consumer custom sections. */
  hasModule: (module: string) => boolean
  /** Resolve a group key to its display label. */
  groupLabel: (groupKey: string) => string
}

/**
 * Pure resolution of the User Center nav: merge the built-in registry with the
 * consumer config, then hide / regroup / reorder / override built-ins, append
 * permission+role+module-gated custom sections, drop hidden groups, and sort by order.
 *
 * Extracted from UserCenter.vue so the extensibility matrix
 * (hide / regroup / override / custom / hideGroups / order) is unit-testable
 * without mounting the page.
 */
export function resolveUserCenterSections(
  builtins: UserCenterBuiltInDef[],
  config: AdminUserCenterConfig,
  deps: ResolveSectionsDeps,
): ResolvedUserCenterSection[] {
  const hideSections = new Set(config.hideSections ?? [])
  const hideGroups = new Set(config.hideGroups ?? [])
  const groupOverride = config.sectionGroups ?? {}
  const orderOverride = config.sectionOrder ?? {}
  const overrides = config.overrides ?? {}

  const out: ResolvedUserCenterSection[] = []

  for (const b of builtins) {
    if (hideSections.has(b.key)) continue
    if (b.module && !deps.hasModule(b.module)) continue
    const groupKey = groupOverride[b.key] ?? b.group
    out.push({
      key: b.key,
      label: deps.t(b.labelKey),
      icon: b.icon,
      groupKey,
      group: deps.groupLabel(groupKey),
      order: orderOverride[b.key] ?? b.order,
      component: overrides[b.key] ?? b.component,
    })
  }

  for (const s of config.sections ?? []) {
    if (!passesUserCenterSectionGates(s, deps)) continue
    const groupKey = userCenterSectionGroupKey(s, config)
    out.push({
      key: `custom:${s.key}`,
      label: s.label,
      icon: s.icon,
      groupKey,
      group: deps.groupLabel(groupKey),
      order: orderOverride[s.key] ?? s.order ?? 100,
      component: s.component,
      badge: s.badge,
    })
  }

  return out.filter((s) => !hideGroups.has(s.groupKey)).sort((a, b) => a.order - b.order)
}
