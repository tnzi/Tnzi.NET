/**
 * `useUserCenterBadge()` - the header's view of the User Center's section
 * badges: "something inside the User Center is waiting on you".
 *
 * A section badge painted only in the User Center's own nav is seen by someone
 * who already opened the page. The header avatar menu is the door to it, so the
 * shell lights that door whenever a section the person can actually SEE has a
 * badge. Visibility is the page's own rule, shared with `resolveUserCenterSections`
 * through `passesUserCenterSectionGates` + `userCenterSectionGroupKey` (the
 * section's `permission` / `roles` / `module` gates, then `hideGroups` on the
 * group it lands in), run over the consumer sections only: built-ins never
 * carry a badge.
 *
 * The framework only aggregates what it is handed; it never fetches, polls or
 * interprets a count.
 */
import { computed, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue'
import {
  passesUserCenterSectionGates,
  useAdminUserCenterConfig,
  userCenterSectionGroupKey,
} from '../plugin/user-center-config'
import { usePermissionGuard } from './usePermissionGuard'
import { useModuleAvailability } from './useModuleAvailability'
import { normalizeNavBadge, type NavBadgeValue } from '../utils/nav-badge'

/**
 * Fold the visible sections' badge values into the one value the `User Center`
 * menu item shows, or `null` for "nothing waiting".
 *
 * - positive numbers are summed (several sections waiting reads as their total);
 * - with no positive number, the first non-blank string (`'NEW'`) stands in;
 * - everything the nav would not paint (nullish / `0` / negative / blank)
 *   contributes nothing, so the header and the nav agree on "nothing to show".
 *
 * The cap at 99 is applied where it renders (`normalizeNavBadge`), not here.
 */
export function aggregateUserCenterBadges(values: readonly NavBadgeValue[]): NavBadgeValue {
  let total = 0
  let firstLabel: string | null = null
  for (const v of values) {
    if (typeof v === 'number') {
      if (Number.isFinite(v) && v > 0) total += v
      continue
    }
    if (firstLabel === null) firstLabel = normalizeNavBadge(v)
  }
  if (total > 0) return total
  return firstLabel
}

/**
 * Reactive aggregate of the badges on the User Center sections visible to the
 * signed-in person. `null` when none has one. Re-evaluates when a section's
 * badge source, the person's permissions/roles or the module signal changes.
 */
export function useUserCenterBadge(): ComputedRef<NavBadgeValue> {
  const config = useAdminUserCenterConfig()
  const { can, canAnyRole } = usePermissionGuard()
  const moduleAvail = useModuleAvailability()
  const gates = { can, canAnyRole, hasModule: (m: string) => moduleAvail.has(m) }
  const visible = computed(() => {
    const hideGroups = new Set(config.hideGroups ?? [])
    return (config.sections ?? []).filter(
      (s) =>
        s.badge !== undefined &&
        passesUserCenterSectionGates(s, gates) &&
        !hideGroups.has(userCenterSectionGroupKey(s, config)),
    )
  })
  return computed(() =>
    aggregateUserCenterBadges(
      visible.value
        .map((s) => s.badge)
        .filter((b): b is MaybeRefOrGetter<NavBadgeValue> => b !== undefined)
        .map((b) => toValue(b)),
    ),
  )
}
