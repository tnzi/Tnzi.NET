<template>
  <!--
    Chat Access - which roles may use chat (`chat.use`) and whether users'
    roles are shown in chat (ChatOptions.ShowUserRoles / DisplayRoles).
    Grants go through bridge.access (the Authorization module's delegation
    guard applies); the display switches save the Settings Center group
    `chat-general`, behind its own settings permission.
  -->
  <TContentPage :title="t('title')" :help="t('help')" :translate="t" scroll="fill">
    <template #actions>
      <NButton size="small" :loading="loading" @click="refresh">
        <template #icon><TSvgIcon icon="mdi:refresh" :size="16" /></template>
        {{ t('refresh') }}
      </NButton>
    </template>

    <NAlert v-if="overview && !overview.gateActive" type="info" :bordered="false">
      {{ t('noGate') }}
    </NAlert>

    <NCard v-if="settingsGroup" size="small" :bordered="false">
      <div class="t-chat-access__setting">
        <div class="t-chat-access__setting-text">
          <span class="t-chat-access__setting-label">{{ t('showUserRoles') }}</span>
          <THint :content="t('showUserRolesHelp')" />
        </div>
        <NSwitch
          :value="showUserRoles"
          :disabled="!canEditSettings"
          :loading="savingSettings"
          :aria-label="t('showUserRoles')"
          @update:value="onToggleShowRoles"
        />
      </div>
    </NCard>

    <NCard size="small" :bordered="false" class="t-table-card">
      <TResponsiveTable
        :columns="columns"
        :data="overview?.roles ?? []"
        :loading="loading"
        :row-key="(r: ChatRoleAccessDto) => r.roleId"
        :pagination="false"
        size="small"
        :empty-text="overview ? t('empty') : t('loading')"
      />
    </NCard>
  </TContentPage>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { NAlert, NButton, NCard, NSwitch } from 'naive-ui'
import { TSvgIcon } from '@tnzi/ui'
import type { ChatAccessOverviewDto, ChatRoleAccessDto } from '@tnzi/core/services/chat'
import type { SettingsCenterGroupDto } from '@tnzi/core/services/system'
import TContentPage from '../../components/layout/TContentPage.vue'
import TResponsiveTable from '../../components/data/TResponsiveTable.vue'
import THint from '../../components/display/THint.vue'
import { createChatBridge } from '../../services/bridges/chat-bridge'
import { createSystemBridge } from '../../services/bridges/system-bridge'
import { useAdminClient } from '../../plugin/client'
import { makePageTranslator } from '../_shared/translate'
import { useSafeMessage } from '../../headless/useSafeMessage'
import { usePermissionGuard } from '../../headless/usePermissionGuard'
import {
  CHAT_SETTINGS_GROUP,
  DISPLAY_ROLES_KEY,
  SHOW_USER_ROLES_KEY,
  buildAccessColumns,
  nextDisplayRoles,
  parseRoleNames,
} from './access-config'

const t = makePageTranslator('chat.access')
const message = useSafeMessage()
const client = useAdminClient()
const chatBridge = createChatBridge({ client })
const systemBridge = createSystemBridge({ client })
const { can } = usePermissionGuard()

const loading = ref(false)
const overview = ref<ChatAccessOverviewDto | null>(null)
/** Null when the user cannot read the chat settings group (or the System module is absent). */
const settingsGroup = ref<SettingsCenterGroupDto | null>(null)
const savingSettings = ref(false)
const pending = ref(new Set<string>())

function fieldValue(key: string): string | null | undefined {
  return settingsGroup.value?.fields.find((f) => f.key === key)?.value
}

const showUserRoles = computed(() => fieldValue(SHOW_USER_ROLES_KEY)?.toLowerCase() === 'true')
const displayRoles = computed(() => parseRoleNames(fieldValue(DISPLAY_ROLES_KEY)))
const canEditSettings = computed(() => settingsGroup.value?.canEdit !== false)
const canGrant = computed(() => !!overview.value?.canManage && can('chat.access.update'))

const columns = computed(() =>
  buildAccessColumns({
    t,
    pending: pending.value,
    canGrant: canGrant.value,
    showDisplayColumn: showUserRoles.value,
    canEditDisplay: canEditSettings.value && !savingSettings.value,
    displayRoles: displayRoles.value,
    onToggleUse,
    onToggleDisplay,
  }),
)

function errorText(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

async function onToggleUse(role: ChatRoleAccessDto, value: boolean): Promise<void> {
  pending.value = new Set(pending.value).add(role.roleId)
  try {
    await chatBridge.access.setRole(role.roleId, value)
    if (overview.value) {
      overview.value = {
        ...overview.value,
        roles: overview.value.roles.map((r) => (r.roleId === role.roleId ? { ...r, canUse: value } : r)),
      }
    }
  } catch (e) {
    message.error(errorText(e))
  } finally {
    const next = new Set(pending.value)
    next.delete(role.roleId)
    pending.value = next
  }
}

async function saveSettings(changed: Record<string, string | null>): Promise<void> {
  savingSettings.value = true
  try {
    settingsGroup.value = await systemBridge.settingsCenter.saveGroup(CHAT_SETTINGS_GROUP, changed)
  } catch (e) {
    message.error(errorText(e))
  } finally {
    savingSettings.value = false
  }
}

function onToggleShowRoles(value: boolean): Promise<void> {
  return saveSettings({ [SHOW_USER_ROLES_KEY]: value ? 'true' : 'false' })
}

function onToggleDisplay(role: ChatRoleAccessDto, value: boolean): Promise<void> {
  const roles = overview.value?.roles ?? []
  const next = nextDisplayRoles(roles, displayRoles.value, role, value)
  // An empty list means "every role", so "no role" is said by turning the feature off.
  if (next === '') return saveSettings({ [SHOW_USER_ROLES_KEY]: 'false' })
  return saveSettings({ [DISPLAY_ROLES_KEY]: next })
}

/** The chat settings group, or null when it is not readable here (no permission, no System module). */
async function loadSettings(): Promise<SettingsCenterGroupDto | null> {
  try {
    const groups = await systemBridge.settingsCenter.getDefinitions()
    return groups?.find((g) => g.key === CHAT_SETTINGS_GROUP) ?? null
  } catch {
    return null
  }
}

async function refresh(): Promise<void> {
  loading.value = true
  try {
    const [access, settings] = await Promise.all([chatBridge.access.overview(), loadSettings()])
    overview.value = access
    settingsGroup.value = settings
  } catch (e) {
    message.error(errorText(e))
  } finally {
    loading.value = false
  }
}

onMounted(refresh)
</script>

<style scoped>
.t-chat-access__setting {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.t-chat-access__setting-text {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
}

.t-chat-access__setting-label {
  font-size: 14px;
  font-weight: 500;
  color: var(--tnzi-base-text);
}

:deep(.t-chat-access__role) {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 2px 8px;
}

:deep(.t-chat-access__role-name) {
  font-weight: 500;
}

:deep(.t-chat-access__role-desc) {
  flex-basis: 100%;
  font-size: 12px;
  /* The phone card puts this column in its bold title; the description stays regular. */
  font-weight: 400;
  color: var(--tnzi-base-text-muted);
}
</style>
