/**
 * Chat admin bridge - wraps `useChatBroadcastApi` + `useChatAdminApi` (core)
 * for the admin maintenance pages (Overview / Conversations / Presence /
 * Broadcast). The IM chat window uses the separate `chat-im-bridge`.
 *
 * Unwraps `ApiResult<T>` envelopes via `unwrapResult`. Paged listing maps the
 * `CrudPageQuery` to the backend `AdminConversationQueryDto` via the shared
 * `mapQueryToListRequest` helper.
 */
import {
  useChatBroadcastApi,
  useChatAdminApi,
  useChatAccessAdminApi,
  type BroadcastDto,
  type ChatStatisticsDto,
  type AdminConversationQueryDto,
  type AdminConversationListItemDto,
  type AdminConversationDetailDto,
  type MessageThreadDto,
  type PresenceOverviewDto,
  type PresenceOverviewQueryDto,
  type BroadcastLogDto,
  type ChatAccessOverviewDto,
} from '@tnzi/core/services/chat'
import { ensureOk, unwrapResult as unwrap, mapQueryToListRequest, unwrapOk } from '../_mappers'
import type { CrudPageQuery, CrudPageResult } from '../types'

type HttpClient = Parameters<typeof useChatBroadcastApi>[0]

export interface ChatBridge {
  /** Send a broadcast (system notification) to all users or a targeted subset. */
  broadcast(dto: BroadcastDto): Promise<number>
  /** Global statistics overview. */
  statistics(): Promise<ChatStatisticsDto>
  conversations: {
    /** Paged listing of all conversations (filter by type / keyword / participant). */
    fetch(query: CrudPageQuery): Promise<CrudPageResult<AdminConversationListItemDto>>
    /** Conversation detail (members + metadata). */
    detail(id: string): Promise<AdminConversationDetailDto>
    /** Conversation messages (admin view, cursor paging). */
    messages(id: string, params: { before?: string; limit?: number }): Promise<MessageThreadDto>
    /** Delete (dissolve) one or more conversations. */
    delete(ids: string[]): Promise<void>
  }
  /** Force-recall any single message. */
  deleteMessage(messageId: string): Promise<void>
  /** Presence overview (effective online distribution + per-user detail). */
  presence(query?: PresenceOverviewQueryDto): Promise<PresenceOverviewDto>
  /** Broadcast history (paged, most recent first). */
  broadcasts(params?: { pageIndex?: number; pageSize?: number }): Promise<CrudPageResult<BroadcastLogDto>>
  /** Which roles may use chat (`chat.use`). */
  access: {
    /** Every role and whether it holds chat.use. */
    overview(): Promise<ChatAccessOverviewDto>
    /** Grant or revoke chat.use for one role. Rejects with the server message (403 guard, 400 super admin role, 501). */
    setRole(roleId: string, canUse: boolean): Promise<void>
  }
}

export interface ChatBridgeDeps {
  /** Production path: provide HttpClient; bridge builds the APIs internally. */
  client?: HttpClient
  /** Test path: inject mock APIs directly. */
  broadcastApi?: ReturnType<typeof useChatBroadcastApi>
  adminApi?: ReturnType<typeof useChatAdminApi>
  accessApi?: ReturnType<typeof useChatAccessAdminApi>
}

export function createChatBridge(deps: ChatBridgeDeps = {}): ChatBridge {
  const broadcastApi = deps.broadcastApi ?? (deps.client ? useChatBroadcastApi(deps.client) : null)
  const adminApi = deps.adminApi ?? (deps.client ? useChatAdminApi(deps.client) : null)
  const accessApi = deps.accessApi ?? (deps.client ? useChatAccessAdminApi(deps.client) : null)

  const noClient = (m: string) => () =>
    Promise.reject(new Error(`chat-bridge: ${m} - no HttpClient (deps.client) provided`))

  return {
    broadcast: broadcastApi
      ? async (dto) => unwrapOk<number>(await broadcastApi.broadcast(dto))
      : noClient('broadcast'),

    // The Overview page's only failure channel is the catch around these two
    // calls. A refused envelope (403 for a role that lacks chat.session.view)
    // must reject here: resolved to `null` it renders as blank KPIs and an empty
    // presence table, indistinguishable from "no conversations yet".
    statistics: adminApi
      ? async () => unwrapOk(await adminApi.getStatistics())
      : noClient('statistics'),

    conversations: {
      fetch: adminApi
        ? async (query) =>
            unwrapOk(await adminApi.queryConversations(mapQueryToListRequest(query) as unknown as AdminConversationQueryDto))
        : noClient('conversations.fetch'),
      detail: adminApi
        ? async (id) => unwrap(await adminApi.getConversation(id))
        : noClient('conversations.detail'),
      messages: adminApi
        ? async (id, params) => unwrapOk(await adminApi.getConversationMessages(id, params))
        : noClient('conversations.messages'),
      delete: adminApi
        ? async (ids) => {
            const results = await Promise.all(ids.map((id) => adminApi.deleteConversation(id)))
            results.forEach((res) => ensureOk(res))
          }
        : noClient('conversations.delete'),
    },

    deleteMessage: adminApi
      ? async (messageId) => { ensureOk(await adminApi.deleteMessage(messageId)) }
      : noClient('deleteMessage'),

    presence: adminApi
      ? async (query) => unwrapOk(await adminApi.getPresenceOverview(query))
      : noClient('presence'),

    broadcasts: adminApi
      ? async (params) => unwrapOk(await adminApi.getBroadcasts(params))
      : noClient('broadcasts'),

    access: {
      overview: accessApi
        ? async () => unwrapOk<ChatAccessOverviewDto>(await accessApi.getOverview())
        : noClient('access.overview'),
      setRole: accessApi
        ? async (roleId, canUse) => { ensureOk(await accessApi.setRoleAccess(roleId, { canUse })) }
        : noClient('access.setRole'),
    },
  }
}
