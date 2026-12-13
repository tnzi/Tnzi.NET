<template>
  <TDetailHost
    :state="detail"
    layout="side"
    :sections="navSections"
    :title="t('admin.modules.system.settings.title')"
    icon="mdi:cog-outline"
    :back="false"
    :translate="t"
  >
    <template #nav-header>
      <NInput
        v-model:value="searchQuery"
        size="small"
        clearable
        :placeholder="t('admin.modules.system.settings.search')"
      >
        <template #prefix><Icon icon="mdi:magnify" :width="16" /></template>
      </NInput>
    </template>
    <template #default="{ section }">
      <NSpin v-if="loading" class="t-settings-page__spin" />
      <template v-else>
        <TSettingsGroupPanel
          v-if="activeSchemaGroup(section)"
          :key="section ?? ''"
          :group="activeSchemaGroup(section)!"
          :save-group="saveGroup"
          :reset-group="resetGroup"
          :load-model-choices="loadModelChoices"
          @updated="onGroupUpdated"
          @refresh="() => load(true)"
        />
        <component
          :is="resolveCustomComponent(activeCustomSection(section)!)"
          v-else-if="activeCustomSection(section)"
          :key="section ?? ''"
        />
        <div v-else-if="section === ADVANCED_KEY && canViewParameters" class="t-settings-page__advanced">
          <Parameters />
        </div>
        <div v-else-if="!sections.length" class="t-settings-page__empty">
          <TEmpty :text="t('admin.modules.system.settings.state.builtInHidden')" icon="mdi:cog-off-outline" />
        </div>
      </template>
    </template>
  </TDetailHost>
</template>

<script setup lang="ts">
import { computed, defineAsyncComponent, onMounted, provide, ref, watch, type Component } from 'vue'
import { NInput, NSpin } from 'naive-ui'
import { Icon } from '@iconify/vue'
import { TEmpty } from '@tnzi/ui'
import { DETAIL_ACTIVE_SECTION_ICON } from '../detail/active-section-icon'
import type { SettingsCenterGroupDto } from '@tnzi/core/services/system'
import { warnUntranslatedSettings } from './settings-i18n-check'
import { filterSettingsGroups, visibleFieldsReset } from './settings-visibility'
import { settingsModuleLabel } from './settings-module-label'
import TDetailHost from '../detail/TDetailHost.vue'
import TSettingsGroupPanel from './TSettingsGroupPanel.vue'
import { createSystemBridge } from '../../services/bridges/system-bridge'
import { useAdminClient } from '../../plugin/client'
import { useAdminSettingsConfig, type AdminSettingsSection } from '../../plugin/settings-config'
import { useAdminAppStore } from '../../stores/useAdminAppStore'
import { useAdminAuthStore } from '../../stores/useAdminAuthStore'
import { useDetail, type DetailSection } from '../../headless/useDetail'
import { usePermissionGuard } from '../../headless/usePermissionGuard'
import { useModuleAvailability } from '../../headless/useModuleAvailability'
import { useSafeMessage } from '../../headless/useSafeMessage'
import { maybeTranslateKey, resolveBackendLabel, translatePageKey } from '../../i18n/translate'

// 懒加载：避免 components barrel 经 eager import 拖入整个 TCrudPage/bridge 链
const Parameters = defineAsyncComponent(() => import('../../pages/system/Parameters.vue'))

const ADVANCED_KEY = 'advanced:parameters'

const bridge = createSystemBridge({ client: useAdminClient() })
const config = useAdminSettingsConfig()
const message = useSafeMessage()
const { can, canAnyRole } = usePermissionGuard()
const { has: hasModule } = useModuleAvailability()
const appStore = useAdminAppStore()
const authStore = useAdminAuthStore()

// The super-admin "Built-in menus" toggle (sidebar footer) also cleans up the
// Settings side-nav: OFF hides ONLY the framework's built-in config (backend
// schema groups from Tnzi.* assemblies + the Advanced parameters table). The
// consuming app's own config stays - both its custom sections (registered via
// `defineAdminApp({ settings: { sections } })`) AND its own backend
// [RuntimeSetting] groups (e.g. Blog / Marketing, flagged !isBuiltIn).
// Gated on isSuperUser - mirrors `useAdminRouteStore`'s `hideBuiltIn` so a
// persisted OFF from a super session never affects the next non-super sign-in.
const hideBuiltInConfig = computed(
  () => !appStore.showBuiltInMenus && authStore.isSuperUser,
)

// The Advanced section embeds the raw Parameters/Dictionaries table, gated by
// system.parameter.view (its own Technical code). Users granted only per-module
// settings never see Advanced (and the backend blocks those endpoints anyway).
// A consumer can drop it entirely via `settings.hideAdvanced` regardless of code;
// the built-in-menus toggle hides it as a framework built-in config surface.
const canViewParameters = computed(
  () => !config?.hideAdvanced && !hideBuiltInConfig.value && can('system.parameter.view'),
)
const t = (key: string) => translatePageKey('', key)
/**
 * A nav label or group as the reader sees it: an i18n key (`admin.*`) through
 * the dictionary, a literal verbatim. The same rule TDetailLayout applies to
 * `sections`, so the search index and the nav cannot disagree; it reads the
 * active locale, so the index follows a language switch.
 */
const navText = (value: string) => maybeTranslateKey(t, value, value)

const groups = ref<SettingsCenterGroupDto[]>([])
const loading = ref(true)

const saveGroup = (groupKey: string, changed: Record<string, string | null>) =>
  bridge.settingsCenter.saveGroup(groupKey, changed)
// A group shown with some fields hidden resets only what is on screen: the
// backend's group reset would also reset the hidden fields, which the app
// edits somewhere else.
const resetGroup = (groupKey: string) => {
  const shown = visibleEntries.value.find((e) => e.group.key === groupKey)
  return shown?.hasHiddenFields
    ? bridge.settingsCenter.saveGroup(groupKey, visibleFieldsReset(shown.group))
    : bridge.settingsCenter.resetGroup(groupKey)
}
const loadModelChoices = (settingKey: string) => bridge.settingsCenter.getModelChoices(settingKey)

// `hideGroups` drops whole groups, `hideSettings` single fields (a group left
// with none drops too); see settings-visibility.ts.
const visibleEntries = computed(() => filterSettingsGroups(groups.value, config ?? undefined))

const visibleGroups = computed(() => {
  let list = visibleEntries.value.map((e) => e.group)
  // Built-in-menus toggle OFF (super admin): drop ONLY the framework's built-in
  // config groups (backend `isBuiltIn`, from Tnzi.* assemblies). A consuming
  // app's own [RuntimeSetting] groups (e.g. Blog / Marketing) stay - they are
  // the app's business config, not framework chrome. Fail-open: a group missing
  // the flag (old backend) is treated as consumer config and never hidden.
  if (hideBuiltInConfig.value) list = list.filter((g) => g.isBuiltIn !== true)
  return list
})

// Development only: name the [RuntimeSetting] groups and fields whose labels
// have no translation in the active language (see settings-i18n-check.ts).
watch([visibleGroups, () => appStore.locale], ([list]) => warnUntranslatedSettings(list))

// Consumer custom sections: gated by permission and roles (usePermissionGuard,
// roles any-of like a route's `meta.roles`) and by module availability (hidden
// when the backend hasn't loaded the named module), mirroring the User Center
// section contract. All fail-open when the signal / store isn't loaded
// (super-admin, probe in flight, old backend).
const customSections = computed<AdminSettingsSection[]>(() =>
  [...(config?.sections ?? [])]
    .filter((s) => !s.permission || can(s.permission))
    .filter((s) => canAnyRole(s.roles ?? []))
    .filter((s) => !s.module || hasModule(s.module))
    .sort((a, b) => (a.order ?? 0) - (b.order ?? 0)),
)

// Nav order: consumer custom sections FIRST (an app's own config leads), then
// the framework's built-in schema groups, then the Advanced parameters table.
const sections = computed<DetailSection[]>(() => [
  ...customSections.value.map((s) => ({
    key: `custom:${s.key}`,
    label: s.label,
    icon: s.icon,
    group: settingsModuleLabel(s.group ?? 'App'),
  })),
  ...visibleGroups.value.map((g) => ({
    key: g.key,
    // Pre-resolve so a dictionary miss falls back to the backend display
    // name instead of TDetailLayout's humanised-key fallback.
    label: resolveBackendLabel(g.i18nKey, g.displayName),
    icon: g.icon ?? undefined,
    group: settingsModuleLabel(g.moduleName),
  })),
  ...(canViewParameters.value
    ? [
        {
          key: ADVANCED_KEY,
          label: 'admin.modules.system.settings.advancedParameters',
          icon: 'mdi:tune',
          group: 'admin.modules.system.settings.advancedGroup',
        },
      ]
    : []),
])

// Global settings search: filters ONLY the left nav (matched groups show, clear
// restores). The `useDetail` engine below keeps the full `sections` list so the
// `?section=` deep link + default resolution stay stable even while filtering.
const searchQuery = ref('')

// key → lowercase searchable text (group label + module + every field label for
// schema groups; label + group for custom sections; the label for Advanced),
// always the text on screen: a custom section's label and group are usually
// i18n keys, and indexing the key made a search for the words the reader sees
// miss every custom section while "admin" matched all of them.
const searchIndex = computed<Record<string, string>>(() => {
  const idx: Record<string, string> = {}
  for (const g of visibleGroups.value) {
    const parts = [resolveBackendLabel(g.i18nKey, g.displayName), settingsModuleLabel(g.moduleName)]
    for (const f of g.fields) parts.push(resolveBackendLabel(f.i18nKey, f.label))
    idx[g.key] = parts.join(' ').toLowerCase()
  }
  for (const s of customSections.value) {
    idx[`custom:${s.key}`] = `${navText(s.label)} ${settingsModuleLabel(s.group ?? 'App')}`.toLowerCase()
  }
  if (canViewParameters.value) {
    idx[ADVANCED_KEY] = t('admin.modules.system.settings.advancedParameters').toLowerCase()
  }
  return idx
})

const navSections = computed<DetailSection[]>(() => {
  const q = searchQuery.value.trim().toLowerCase()
  if (!q) return sections.value
  const idx = searchIndex.value
  return sections.value.filter((s) => (idx[s.key] ?? '').includes(q))
})

// The single detail engine, page mode: the active section is two-way bound to
// the `?section=` query key (deep-linkable + Back/Forward step through panels).
// Definitions load async; the default defers to the first SCHEMA group (not the
// always-present Advanced placeholder) and re-resolves the moment groups arrive.
// No record / no back - a top-level settings page reached from the menu.
const detail = useDetail({
  mode: 'page',
  sectionUrl: true,
  sections,
  // Land on the first consumer custom section when present (custom leads the
  // nav); otherwise defer to the first SCHEMA group (never the always-present
  // Advanced placeholder) and re-resolve the moment the async groups arrive.
  defaultSection: () =>
    customSections.value[0] ? `custom:${customSections.value[0].key}` : visibleGroups.value[0]?.key,
})

// Provide the active section's icon so a consumer custom section that uses the
// shared TDetailSection chrome mirrors the left-menu icon for free (schema-group
// panels pass group.icon explicitly, which still wins).
const activeSectionIcon = computed<string | undefined>(
  () => sections.value.find((s) => s.key === detail.activeSection.value)?.icon,
)
provide(DETAIL_ACTIVE_SECTION_ICON, activeSectionIcon)

function activeSchemaGroup(section: string | null): SettingsCenterGroupDto | undefined {
  return section ? visibleGroups.value.find((g) => g.key === section) : undefined
}

function activeCustomSection(section: string | null): AdminSettingsSection | undefined {
  if (!section?.startsWith('custom:')) return undefined
  const key = section.slice('custom:'.length)
  return customSections.value.find((s) => s.key === key)
}

// Contract: `AdminSettingsSection.component` is either a component object
// (incl. a `defineAsyncComponent(...)` result) used as-is, or a plain loader
// function (`() => import('./Section.vue')`) wrapped in `defineAsyncComponent`.
// Resolutions are cached per section key - calling `defineAsyncComponent` on
// every render would produce a fresh definition and remount the panel.
const customComponentCache = new Map<string, Component>()
function resolveCustomComponent(s: AdminSettingsSection): Component {
  const cached = customComponentCache.get(s.key)
  if (cached) return cached
  const resolved =
    typeof s.component === 'function'
      ? defineAsyncComponent(s.component as () => Promise<{ default: Component }>)
      : s.component
  customComponentCache.set(s.key, resolved)
  return resolved
}

function onGroupUpdated(updated: SettingsCenterGroupDto): void {
  groups.value = groups.value.map((g) => (g.key === updated.key ? updated : g))
}

// `silent` = realtime-triggered re-fetch (another session changed a group):
// keep the current panel mounted (no spinner flash); the fresh group DTO
// flows into the panel via its `props.group` watch and re-hydrates in place.
async function load(silent = false): Promise<void> {
  if (!silent) loading.value = true
  try {
    groups.value = await bridge.settingsCenter.getDefinitions()
  } catch (error) {
    if (silent) return
    groups.value = []
    message.error(error instanceof Error ? error.message : String(error))
  } finally {
    if (!silent) loading.value = false
    // For the common case `useSectionRoute` re-resolves the default the moment the
    // (async) `sections` list changes, picking the first SCHEMA group; the post-load
    // seed below only kicks in when that resolves to nothing (no viewable groups).
  }

  // After definitions load: if the async default deferred because the caller can
  // view NO schema groups (e.g. a role granted only a consumer custom section),
  // land on the first available nav section so the right panel is never blank.
  if (!detail.activeSection.value) {
    const first = sections.value[0]?.key
    if (first) detail.setSection(first)
  }
}

onMounted(() => {
  void load()
})
</script>

<style scoped>
.t-settings-page__spin {
  display: flex;
  justify-content: center;
  padding: 48px 0;
}
/* Parameters is a TCrudPage (mode=page) - it needs an unbroken flex height
   chain to fill the TDetailLayout side panel (overflow:hidden flex column). */
.t-settings-page__advanced {
  display: flex;
  flex-direction: column;
  flex: 1 1 auto;
  min-height: 0;
}
/* Everything hidden (super admin turned built-in menus off, no custom sections):
   center a friendly empty state instead of a blank panel. */
.t-settings-page__empty {
  display: flex;
  flex: 1 1 auto;
  align-items: center;
  justify-content: center;
  min-height: 0;
  padding: 48px 16px;
}
</style>
