<script setup lang="ts">
/**
 * `TWidgetQuickActions` - grid of action tiles with icon + label.
 *
 * Each action can either navigate (`to`) or fire an arbitrary callback
 * (`onClick`). Use this to surface 4-8 frequent admin actions ("Add
 * user", "Open audit log", "Reindex KB", …) on the dashboard.
 */
import { computed } from 'vue'
import { useRouter, type RouteLocationRaw } from 'vue-router'
import { TSvgIcon } from '@tnzi/ui'
import { maybeTranslate, translateChromeKey } from '../../i18n/translate'
import { useModuleAvailability } from '../../headless/useModuleAvailability'
import { usePermissionGuard, type ReachableLocation } from '../../headless/usePermissionGuard'

export interface QuickAction {
  /** Stable key for the v-for list. */
  key: string
  /** Iconify name (e.g. `mdi:account-plus`). */
  icon: string
  /** Display label - i18n key or raw text. */
  label: string
  /** Vue-router target. Mutually exclusive with `onClick`. */
  to?: RouteLocationRaw
  /** Custom click handler. Mutually exclusive with `to`. */
  onClick?: () => void | Promise<void>
  /**
   * Color tone for the icon chip. Defaults to `'primary'`. Matches the
   * KPI card tone palette so quick actions feel visually consistent with
   * the rest of the dashboard.
   */
  tone?: 'primary' | 'info' | 'success' | 'warning' | 'error'
  /**
   * Extra permission the tile requires. A `to` tile already hides when the
   * destination route's own gate (`meta.permission` / `permissions` /
   * `anySettingsPermission` / `roles`) would bounce the user to 403, so this is
   * for an `onClick` action, or a tile narrower than its route. Super-user
   * bypass + fail-open before permissions load, as everywhere.
   */
  permission?: string
  /**
   * Backend module the action's destination belongs to (e.g. `'ai'`,
   * `'audit'`). When set, the tile is hidden when the backend host didn't
   * load that module (no super-user bypass - the destination route is gated
   * to /403 for everyone). Fail-open while the availability signal is
   * unknown. Omit for module-agnostic actions.
   */
  module?: string
}

interface Props {
  actions: QuickAction[]
  /**
   * Cards per row at md+ breakpoint. Default 4 (matches a 24-col split of
   * 6). Smaller screens always render 2 per row, then 1 on phones.
   */
  cols?: number
}

const props = withDefaults(defineProps<Props>(), {
  cols: 4,
})

const router = useRouter()
const moduleAvailability = useModuleAvailability()
const { can, canReachLocation } = usePermissionGuard()

/** The resolved destination route, or none when there is no router or no match. */
function destination(action: QuickAction): ReachableLocation | undefined {
  if (!action.to || typeof router?.resolve !== 'function') return undefined
  try {
    return router.resolve(action.to)
  } catch {
    return undefined
  }
}

// Hide actions whose destination the user can't reach, on two orthogonal
// dimensions: module availability (`module` - no super-user bypass; an
// unloaded module's route bounces to /403 for everyone) and permissions (the
// destination route's gates, its ancestors' included, plus the tile's own `permission` - super-user
// bypass + fail-open before permissions load).
const visibleActions = computed<QuickAction[]>(() =>
  props.actions.filter(
    (a) =>
      (!a.module || moduleAvailability.has(a.module)) &&
      (!a.permission || can(a.permission)) &&
      canReachLocation(destination(a)),
  ),
)

const gridStyle = computed(() => ({
  '--t-widget-actions-cols': String(props.cols),
}))

function resolveLabel(value: string): string {
  return maybeTranslate(value)
}

async function handleClick(action: QuickAction): Promise<void> {
  if (action.onClick) {
    await action.onClick()
    return
  }
  if (action.to) {
    await router.push(action.to)
  }
}
</script>

<template>
  <div v-if="visibleActions.length === 0" class="t-widget-quick-actions__empty">
    <TSvgIcon icon="mdi:lock-outline" :size="24" />
    <p>{{ translateChromeKey('admin.widgets.quickActions.empty', 'No actions available for your permissions') }}</p>
  </div>
  <div v-else class="t-widget-quick-actions" :style="gridStyle">
    <button
      v-for="action in visibleActions"
      :key="action.key"
      type="button"
      class="t-widget-quick-actions__tile t-surface-card"
      @click="handleClick(action)"
    >
      <span class="t-widget-quick-actions__icon" :data-tone="action.tone ?? 'primary'">
        <TSvgIcon :icon="action.icon" :size="22" />
      </span>
      <span class="t-widget-quick-actions__label">{{ resolveLabel(action.label) }}</span>
    </button>
  </div>
</template>

<style scoped>
.t-widget-quick-actions {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}
@media (min-width: 640px) {
  .t-widget-quick-actions {
    grid-template-columns: repeat(var(--t-widget-actions-cols, 4), minmax(0, 1fr));
  }
}
.t-widget-quick-actions__tile {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 6px;
  padding: 14px 10px;
  background: var(--tnzi-surface-card-bg);
  border: var(--tnzi-surface-card-border);
  box-shadow: var(--tnzi-surface-card-shadow);
  border-radius: var(--tnzi-admin-radius-md, 8px);
  cursor: pointer;
  text-align: center;
  transition: box-shadow 0.15s ease, border-color 0.15s ease;
}
.t-widget-quick-actions__tile:hover {
  border-color: var(--tnzi-primary);
  box-shadow: var(--tnzi-surface-card-shadow-hover);
}
.t-widget-quick-actions__icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 44px;
  height: 44px;
  border-radius: var(--tnzi-admin-radius-md, 8px);
  background: rgb(var(--tnzi-primary-rgb, 100 108 255) / 0.12);
  color: var(--tnzi-primary-text, var(--tnzi-primary));
}
.t-widget-quick-actions__icon[data-tone='info'] {
  background: rgb(var(--tnzi-info-rgb, 32 128 240) / 0.12);
  color: var(--tnzi-info-text, var(--tnzi-info));
}
.t-widget-quick-actions__icon[data-tone='success'] {
  background: rgb(var(--tnzi-success-rgb, 24 160 88) / 0.12);
  color: var(--tnzi-success-text, var(--tnzi-success));
}
.t-widget-quick-actions__icon[data-tone='warning'] {
  background: rgb(var(--tnzi-warning-rgb, 240 160 32) / 0.12);
  color: var(--tnzi-warning-text, var(--tnzi-warning));
}
.t-widget-quick-actions__icon[data-tone='error'] {
  background: rgb(var(--tnzi-error-rgb, 208 48 80) / 0.12);
  color: var(--tnzi-error-text, var(--tnzi-error));
}
.t-widget-quick-actions__label {
  font-size: 12px;
  color: var(--tnzi-base-text);
  line-height: 1.3;
}
.t-widget-quick-actions__empty {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 6px;
  min-height: 72px;
  color: var(--tnzi-base-text-muted, #888);
  font-size: 12.5px;
}
.t-widget-quick-actions__empty p {
  margin: 0;
}
</style>
