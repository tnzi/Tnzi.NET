<template>
  <TCrudPage
    :state="crud"
    :all-columns="columns"
    :search-fields="userSearchFields"
    :title="title"
    :translate="t"
    :row-key="rowKey"
    :row-actions="rowActions"
    :row-props="rowProps"
    :show-export="true"
    :show-import="true"
  >
    <template #form="{ formData, mode }">
      <TFormSchemaRenderer
        :schema="userFormSchema"
        :model="(formData ?? {}) as Record<string, unknown>"
        :readonly="mode === 'view'"
        :translate="t"
      />
    </template>
  </TCrudPage>
</template>

<script setup lang="ts">
/**
 * The user list: find an account, create one, act on one.
 *
 * Everything ABOUT a single user (profile, roles, direct grants, sessions,
 * sign-in history) lives on that user's own page, `UserDetail.vue`. This page
 * used to carry all four of those as deep-linked overlays hanging off a table
 * row, which meant investigating one account was a sequence of modals that
 * could never be seen together. A row now opens the user.
 */
import { computed, h, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import TCrudPage from '../../components/crud/TCrudPage.vue'
import { useCrudPage } from '../../headless/useCrudPage'
import { usePermissionGuard } from '../../headless/usePermissionGuard'
import { editAction, deleteAction, type RowAction } from '../../headless/row-actions'
import { createIdentityBridge } from '../../services/bridges/identity-bridge'
import { useAdminClient } from '../../plugin/client'
import { hasFlag, type Flags } from '@tnzi/core/utils'
import { PendingUserActions, type UserImportResult } from '@tnzi/core/services/identity'
import { makePageTranslator } from '../_shared/translate'
import { useSafeMessage } from '../../headless/useSafeMessage'
import TFormSchemaRenderer from '../_shared/form-schema'
import { userColumns, userSearchFields, createUserFormSchema } from './user-config'
import { buildUserUpdatePayload, isUserEditableKey, pickEdits } from './user-update-payload'
import { summarizeUserImport } from './user-import-summary'
import { useModuleAvailability } from '../../headless/useModuleAvailability'

interface UserListItem {
  id: string
  userName: string
  email?: string | null
  phoneNumber?: string | null
  nickname?: string | null
  password?: string
  creationTime?: string
  isLockedOut?: boolean
  /**
   * 待办标志集合。★ 线上是成员名字符串（`"InvitationPending"`），不是数字。
   * 判定走 `@tnzi/core/utils` 的 `hasFlag`；`&` 对字符串会静默恒为 0。
   */
  pendingActions?: Flags<number>
  /** Role NAMES (denormalised from UserRole.RoleName by the backend). */
  roles?: string[]
}

const title = 'title'

const bridge = createIdentityBridge({ client: useAdminClient() })
const router = useRouter()

/**
 * 组织名这一列来自可选包 `Tnzi.Identity.Organization`。宿主没加载它时后端恒返回
 * `organizationName: null`，留着就是一列永远空白的表头 —— 会被读成「这些人都没部门」。
 * `has` 在信号未知时放行（老后端 / 探测未回），与侧边栏菜单同口径。
 */
const { has: hasModule } = useModuleAvailability()

// ★ 一次求值，两处共用。列设置引擎（useColumnSettings）在 setup 时**快照**列定义、
// 之后不再跟随，所以只把过滤后的列绑到模板的 `:all-columns` 是无效的 ——
// 那个 prop 只喂「列显示设置」弹窗，真正渲染的是引擎按 key 记的账。
// 冷加载直达本页时探测可能还没回，此时 `has` 放行（与侧边栏同口径），
// 表现与拆分前一致：列在、值为空；探测回来后的任何一次进入都是对的。
const columns = userColumns.filter(
  (c) => c.key !== 'organizationName' || hasModule('identity-organization'),
)

const crud = useCrudPage<UserListItem>({
  pageId: 'identity.users',
  permission: 'user',
  columns,
  rowKey: (u) => u.id,
  // 0.2.72+ (C4): fetch now returns the full `PagedList<T>` shape so
  // we no longer need to cast back to the 4-field tuple.
  fetchData: (query) => bridge.users.fetch(query) as never,
  // A restored `?detail=edit:<id>` for a user not on the loaded page.
  loadDetailById: (id) => bridge.users.getById(String(id)) as Promise<UserListItem>,
  // Edit opens on the full record, not the list row: the row has no nickname, so
  // the form would show an empty one and saving would clear it.
  loadEditRecord: async (row) => ({ ...row, ...(await bridge.users.getById(row.id)) }) as UserListItem,
  createData: (data) => bridge.users.create(data as never) as Promise<UserListItem>,
  updateData: (id, data) => saveUserEdits(String(id), data as Record<string, unknown>),
  deleteData: (ids) => bridge.users.delete(ids.map(String)),
  exportData: (query) => bridge.users.export!(query),
  importData: async (file) => reportImport(await bridge.users.import(file)),
  // The endpoint reads the upload as CSV text.
  importAccept: '.csv',
})

const rowKey = (row: unknown) => (row as UserListItem).id

/**
 * 用户名是否就是邮箱（`Identity:SignIn:UseEmailAsUserName`）。探测未回或失败时按「否」处理：
 * 表单多出一个用户名输入框，填错了服务端会明确拒绝；反过来按「是」藏掉它，
 * 在关掉该开关的部署上就再也建不出账号。
 */
const useEmailAsUserName = ref(false)
onMounted(async () => {
  const authConfig = await bridge.getAuthConfig()
  useEmailAsUserName.value = authConfig?.useEmailAsUserName ?? false
})
const userFormSchema = computed(() => createUserFormSchema({ useEmailAsUserName: useEmailAsUserName.value }))

/**
 * Save the edit modal.
 *
 * ★★★ The modal edits a few fields (contact details, nickname), but the
 * profile half of `PUT admin/users/{id}` is replaced as a whole once the
 * request carries any profile field. Sending the form as-is (a list row plus
 * a nickname) wiped the person's names, avatar, birthday and bio. The body is
 * built from the user as the server holds it NOW, with only the fields this
 * form shows taken from the form; reading at save time also keeps an edit
 * made elsewhere since the modal opened.
 */
async function saveUserEdits(id: string, data: Record<string, unknown>): Promise<UserListItem> {
  const current = await bridge.users.getById(id)
  const shownKeys = userFormSchema.value.map((field) => field.key).filter(isUserEditableKey)
  const payload = buildUserUpdatePayload(current, pickEdits(data, shownKeys))
  return (await bridge.users.update(id, payload as never)) as UserListItem
}

const t = makePageTranslator('identity.users')
const message = useSafeMessage()
const { can } = usePermissionGuard()
const canViewGrants = computed(() => can('authorization.userFunction.view'))
const canViewRoles = computed(() => can('role.view'))

/** Open a user's page, optionally landing on one of its sections. */
function openUser(id: string, section?: string): void {
  void router.push({
    name: 'identity.users.detail',
    params: { id },
    ...(section ? { query: { section } } : {}),
  })
}

/** Whole-row click opens the account, the same as clicking its name would. */
const rowProps = (row: UserListItem) => ({
  style: 'cursor: pointer;',
  onClick: () => openUser(row.id),
})

/**
 * Say what a CSV import did. The endpoint answers 200 even when rows were
 * refused (password policy, missing columns) or skipped (the email already has
 * an account), so without this a partial import looks exactly like a complete
 * one. A partial import stays on screen until dismissed: it names the rows to fix.
 */
function reportImport(result: UserImportResult): void {
  const summary = summarizeUserImport(result, t)
  if (summary.tone === 'success') {
    message.success(summary.text)
    return
  }
  // One line per refused row: a plain message collapses the newlines.
  message.warning(() => h('div', { style: { whiteSpace: 'pre-line' } }, summary.text), { duration: 0, closable: true })
}

async function withRefresh(action: () => Promise<void>, successKey: string): Promise<void> {
  try {
    await action()
    message.success(t(successKey))
    await crud.refresh()
  } catch (err) {
    message.error(err instanceof Error ? err.message : String(err))
  }
}

const handleEnable = (id: string) => withRefresh(() => bridge.users.enable(id), 'actions.enableSuccess')
const handleDisable = (id: string) => withRefresh(() => bridge.users.disable(id), 'actions.disableSuccess')
const handleLock = (id: string) => withRefresh(() => bridge.users.lock(id), 'actions.lockSuccess')
const handleUnlock = (id: string) => withRefresh(() => bridge.users.unlock(id), 'actions.unlockSuccess')

const handleResendInvitation = (id: string) =>
  withRefresh(async () => {
    await bridge.invitations.resend(id)
  }, 'actions.resendInvitationSuccess')

const handleRevokeInvitation = (id: string) =>
  withRefresh(async () => {
    await bridge.invitations.revoke(id)
  }, 'actions.revokeInvitationSuccess')

/**
 * An account still waiting for its invitee to accept the invitation.
 *
 * ★★ Read through `hasFlag`, never with `&`. `pendingActions` arrives as the member
 * name (`"InvitationPending"`), so the bitwise form coerces to `NaN` and answers
 * `false` for every row - silently. That took both invitation actions off every row
 * (they are gated on `isPending`) and, worse, put Enable / Disable / Lock / Unlock
 * back onto un-accepted invitations, which are gated on `!isPending`. The backend
 * spells out why that last one matters: enabling such an account clears
 * `LockoutEnabled`, and the lockout guard then passes an account that has no
 * password and no second factor but already carries its roles.
 */
const isPending = (row: UserListItem) =>
  hasFlag(row.pendingActions, PendingUserActions.InvitationPending, PendingUserActions)

/**
 * Row operations.
 *
 * Three rules this list follows, because a row that is itself a link makes them
 * easy to get wrong:
 *
 *  1. **No action duplicates the row click.** The whole row opens the account, so
 *     there is no "Open" button - it would be a second control doing the same
 *     thing, competing for the same pixel.
 *  2. **Every label does what it says.** "Reset Password" is NOT here: on a list
 *     row it could only navigate to the page that holds the real dialog, and a
 *     button labelled "Reset Password" that merely navigates is a lie. It lives
 *     on the account's page, next to the field it changes.
 *  3. **What stays is what can be decided while scanning**: the state toggles
 *     (enable/disable, lock/unlock) act in place; roles and permissions open the
 *     matching section of the account, and say so.
 *
 * Backend uses LockoutEnd as the single source of truth for both "disabled" and
 * "locked" states, so `isLockedOut` is the canonical state flag.
 */
const rowActions: RowAction<UserListItem>[] = [
  editAction(crud),
  // Lands on the roles section, which the user page shows only with `role.view`.
  { key: 'manageRoles', label: 'actions.manageRoles', show: () => crud.canUpdate && canViewRoles.value, onClick: (row) => openUser(row.id, 'roles') },
  { key: 'directGrants', label: 'actions.managePermissions', show: () => canViewGrants.value, onClick: (row) => openUser(row.id, 'grants') },
  // ★ 邀请中的账号只给「重发 / 撤销」，不给启用·停用·锁定·解锁。
  //   后端对未接受邀请的账号拒绝 enable（启用就是清掉 LockoutEnd，那一步会把一个
  //   没有密码、没有二次验证、角色却已预设好的账号放进系统）；这里不显示
  //   那几个按钮，是为了不让管理员点一个注定被拒的操作。
  { key: 'resendInvitation', label: 'actions.resendInvitation', show: (row) => crud.canUpdate && isPending(row), confirm: 'actions.confirmResendInvitation', onClick: (row) => void handleResendInvitation(row.id) },
  { key: 'revokeInvitation', label: 'actions.revokeInvitation', show: (row) => crud.canDelete && isPending(row), confirm: 'actions.confirmRevokeInvitation', onClick: (row) => void handleRevokeInvitation(row.id) },
  { key: 'enable', label: 'actions.enable', show: (row) => crud.canUpdate && !isPending(row) && row.isLockedOut === true, confirm: 'actions.confirmEnable', onClick: (row) => void handleEnable(row.id) },
  { key: 'disable', label: 'actions.disable', show: (row) => crud.canUpdate && !isPending(row) && row.isLockedOut !== true, confirm: 'actions.confirmDisable', onClick: (row) => void handleDisable(row.id) },
  { key: 'unlock', label: 'actions.unlock', show: (row) => crud.canUpdate && !isPending(row) && row.isLockedOut === true, onClick: (row) => void handleUnlock(row.id) },
  { key: 'lock', label: 'actions.lock', show: (row) => crud.canUpdate && !isPending(row) && row.isLockedOut !== true, onClick: (row) => void handleLock(row.id) },
  deleteAction(crud),
]
</script>
