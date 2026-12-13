import { h } from 'vue'
import { NSwitch, NTag, NTooltip } from 'naive-ui'
import type { DataTableColumns } from 'naive-ui'
import type { ChatRoleAccessDto } from '@tnzi/core/services/chat'

/** Settings Center group and keys this page edits (ChatOptions). */
export const CHAT_SETTINGS_GROUP = 'chat-general'
export const SHOW_USER_ROLES_KEY = 'Chat:ShowUserRoles'
export const DISPLAY_ROLES_KEY = 'Chat:DisplayRoles'

/**
 * Role names in `Chat:DisplayRoles` (comma / semicolon / newline separated,
 * case-insensitive), lower-cased. Same parsing as the server's
 * ChatRoleLabelResolver.ParseRoleNames.
 */
export function parseRoleNames(value: string | null | undefined): Set<string> {
  if (!value?.trim()) return new Set()
  return new Set(
    value
      .split(/[,;\r\n]/)
      .map((n) => n.trim().toLowerCase())
      .filter(Boolean),
  )
}

/** Whether a role's name is shown in chat: never a super admin role; an empty list means every role. */
export function isShownInChat(role: ChatRoleAccessDto, displayRoles: Set<string>): boolean {
  if (role.isSuperAdmin) return false
  return displayRoles.size === 0 || displayRoles.has(role.name.toLowerCase())
}

/**
 * The `Chat:DisplayRoles` value after switching one role on or off.
 *
 * Returns `null` (remove the override: every role is shown) when the result
 * covers every role that can be shown, and `''` when it would leave none -
 * an empty list means "all", so "none" cannot be written as a list; the page
 * turns the whole feature off instead.
 */
export function nextDisplayRoles(
  roles: readonly ChatRoleAccessDto[],
  current: Set<string>,
  role: ChatRoleAccessDto,
  show: boolean,
): string | null {
  const candidates = roles.filter((r) => !r.isSuperAdmin)
  const shown = new Set(candidates.filter((r) => isShownInChat(r, current)).map((r) => r.name))
  if (show) shown.add(role.name)
  else shown.delete(role.name)

  if (shown.size === 0) return ''
  if (candidates.every((r) => shown.has(r.name))) return null
  return candidates.filter((r) => shown.has(r.name)).map((r) => r.name).join(', ')
}

export interface AccessColumnOptions {
  t: (k: string) => string
  /** Role ids whose chat.use write is in flight. */
  pending: Set<string>
  canGrant: boolean
  /** Show the "shown in chat" column (ShowUserRoles is on). */
  showDisplayColumn: boolean
  canEditDisplay: boolean
  displayRoles: Set<string>
  onToggleUse: (role: ChatRoleAccessDto, value: boolean) => void
  onToggleDisplay: (role: ChatRoleAccessDto, value: boolean) => void
}

function withTooltip(node: ReturnType<typeof h>, text: string | null) {
  if (!text) return node
  return h(NTooltip, null, { trigger: () => h('span', null, [node]), default: () => text })
}

export function buildAccessColumns(o: AccessColumnOptions): DataTableColumns<ChatRoleAccessDto> {
  const columns: DataTableColumns<ChatRoleAccessDto> = [
    {
      title: o.t('columns.role'),
      key: 'name',
      render: (r) =>
        h('div', { class: 't-chat-access__role' }, [
          h('span', { class: 't-chat-access__role-name' }, r.name),
          r.isSuperAdmin
            ? h(NTag, { size: 'small', bordered: false, type: 'warning' }, { default: () => o.t('superAdmin') })
            : null,
          r.description ? h('span', { class: 't-chat-access__role-desc' }, r.description) : null,
        ]),
    },
    { title: o.t('columns.members'), key: 'memberCount', width: 100, align: 'right' },
    {
      title: o.t('columns.canUse'),
      key: 'canUse',
      width: 130,
      align: 'center',
      render: (r) =>
        withTooltip(
          h(NSwitch, {
            size: 'small',
            value: r.isSuperAdmin || r.canUse,
            disabled: r.isSuperAdmin || !o.canGrant,
            loading: o.pending.has(r.roleId),
            'aria-label': `${o.t('columns.canUse')}: ${r.name}`,
            'onUpdate:value': (v: boolean) => o.onToggleUse(r, v),
          }),
          r.isSuperAdmin ? o.t('superAdminAlways') : null,
        ),
    },
  ]

  if (o.showDisplayColumn) {
    columns.push({
      title: o.t('columns.shownInChat'),
      key: 'shownInChat',
      width: 130,
      align: 'center',
      render: (r) =>
        withTooltip(
          h(NSwitch, {
            size: 'small',
            value: isShownInChat(r, o.displayRoles),
            disabled: r.isSuperAdmin || !o.canEditDisplay,
            'aria-label': `${o.t('columns.shownInChat')}: ${r.name}`,
            'onUpdate:value': (v: boolean) => o.onToggleDisplay(r, v),
          }),
          r.isSuperAdmin ? o.t('superAdminHidden') : null,
        ),
    })
  }

  return columns
}
