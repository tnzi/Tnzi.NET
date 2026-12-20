/**
 * `@tnzi/ui-ai/adapters` - backend DTO to view model.
 *
 * ## Why this layer exists
 *
 * `@tnzi/core` speaks the backend's shapes (`ThreadMessageDto`,
 * `AgentThreadDto`); this package's components take view models
 * (`ChatMessage`, `ThreadItem`). Something has to map between them, and until
 * now that something was **every consumer, separately** - the same
 * `toChatMessage` / `toThreadItem` / role-normalisation written out again in
 * each app, drifting apart as either side changed.
 *
 * This is the same job `@tnzi/ui-admin`'s `services/bridges/*` do for the admin
 * pages. The mapping belongs to whoever owns both contracts - the framework -
 * not to the app that happens to consume them.
 *
 * ## What it is not
 *
 * Not a transport layer. Nothing here fetches: the functions take a DTO and
 * return a view model. Fetching stays with the consumer (or with the opt-in
 * `useChatThreads`), per this package's transport rule.
 */
import type { AgentThreadDto, AttachmentDto, ThreadMessageDto } from '@tnzi/core/services/ai';
import type { ChatMessage, MessageAttachment, ToolCallInfo, TokenUsage } from '../headless/useChat';
import type { ThreadItem } from '../components/chat/TThreadList.vue';

/** Roles the message components know how to render. */
const KNOWN_ROLES: ReadonlyArray<ChatMessage['role']> = ['user', 'assistant', 'system', 'tool'];

/**
 * Normalise the backend's free-form role string into the rendered union.
 *
 * `AgentThreadMessage.Role` is a plain string server-side, so a value this
 * client does not know about is possible. Falling back to `'assistant'` renders
 * it as an ordinary reply; casting blindly would put an invalid member into the
 * union and break rendering somewhere far from here.
 */
export function toMessageRole(role: string | null | undefined): ChatMessage['role'] {
  const normalized = (role ?? '').toLowerCase() as ChatMessage['role'];
  return KNOWN_ROLES.includes(normalized) ? normalized : 'assistant';
}

/**
 * Lower-case the first letter of every key, recursively, except inside the values of
 * `keepKeys`.
 *
 * ★ The persisted `toolCalls` / `usage` columns were written by the backend's
 * history middleware with System.Text.Json's DEFAULT options - PascalCase
 * (`{"InputTokens":…}`, `[{"Name":…,"DurationMs":…}]`) - while the SSE stream
 * and every frontend type are camelCase. Rows in that shape exist in every
 * database that has ever run the AI module, so the adapter reads both
 * spellings instead of asking for a data migration. camelCase input passes
 * through unchanged.
 *
 * ★ A tool call's `input` is the tool's own arguments, keyed however the tool
 * names them (`Path`, `URL`, `X-Header`): it is data, not part of the stored
 * shape, and is copied as is. Recursing into it renamed the tool's keys, so a
 * reopened conversation showed different arguments from the live one.
 */
function camelizeKeys(value: unknown, keepKeys: ReadonlySet<string> = TOOL_DATA_KEYS): unknown {
  if (Array.isArray(value)) return value.map((item) => camelizeKeys(item, keepKeys));
  if (!value || typeof value !== 'object') return value;
  return Object.fromEntries(
    Object.entries(value as Record<string, unknown>).map(([key, v]) => {
      const camel = key.charAt(0).toLowerCase() + key.slice(1);
      return [camel, keepKeys.has(camel) ? v : camelizeKeys(v, keepKeys)];
    }),
  );
}

/** Keys whose values are a tool's own data and keep their keys (see `camelizeKeys`). */
const TOOL_DATA_KEYS: ReadonlySet<string> = new Set(['input']);

/**
 * `ThreadMessageDto.toolCalls` / `.usage` are JSON **strings** on the wire while
 * `ChatMessage` wants objects. Parse defensively: a message that cannot be
 * fully understood should still render its text, not vanish or throw. Returns
 * `null` for anything unusable, which is also what "absent" looks like.
 */
function parseJsonField(raw: string | null | undefined): unknown {
  if (!raw) return null;
  try {
    const parsed: unknown = JSON.parse(raw);
    return parsed && typeof parsed === 'object' ? camelizeKeys(parsed) : null;
  } catch {
    return null;
  }
}

/**
 * Only entries with a name survive: `TToolCallDisplay` derives its label from
 * `name`, and an entry without one would render a card with nothing on it (or
 * throw on `.replace`). Anything that is not an object is dropped the same way.
 */
function toToolCalls(raw: string | null | undefined): ToolCallInfo[] | null {
  const parsed = parseJsonField(raw);
  if (!Array.isArray(parsed)) return null;
  const calls = parsed.filter(
    (c): c is ToolCallInfo =>
      !!c && typeof c === 'object' && typeof (c as { name?: unknown }).name === 'string',
  );
  return calls;
}

function toUsage(raw: string | null | undefined): TokenUsage | null {
  const parsed = parseJsonField(raw);
  return parsed && !Array.isArray(parsed) ? (parsed as TokenUsage) : null;
}

/**
 * A stored thread message to a renderable one.
 *
 * Accepts the fields it needs rather than the whole DTO, so a caller holding a
 * projection (a list endpoint that omits `usage`, say) can still use it.
 *
 * ★ `toolCalls` and `usage` are carried through. They used to be dropped, which
 * meant a conversation looked complete while it was streaming and then lost its
 * tool-call blocks and token counts the moment the thread was reopened - the
 * kind of gap nobody reports as a bug because it reads as "the history is just
 * shorter". And carrying them through was not enough on its own: the stored
 * JSON is PascalCase (see `camelizeKeys`), so the first version of this
 * mapping parsed keys nothing downstream read.
 */
export function toChatMessage(
  message: Pick<ThreadMessageDto, 'id' | 'role' | 'content' | 'creationTime'> &
    Partial<Pick<
      ThreadMessageDto,
      | 'feedbackRating' | 'toolCalls' | 'usage' | 'order' | 'status' | 'usageLimitResetsAt' | 'metadata' | 'attachments'
      | 'turnStartTime' | 'turnEndTime' | 'runId' | 'interruptionCause' | 'interruptionDetail' | 'continuedAt'
      | 'handoff' | 'notices'
    >>,
): ChatMessage {
  const role = toMessageRole(message.role);
  const status = toMessageStatus(message.status);
  const attachments = toAttachments(role, message.attachments);
  return {
    id: message.id,
    role,
    content: message.content,
    createdAt: message.creationTime,
    feedbackRating: message.feedbackRating ?? null,
    toolCalls: toToolCalls(message.toolCalls),
    usage: toUsage(message.usage),
    ...(message.order != null ? { order: message.order } : {}),
    ...(status ? { status } : {}),
    ...(role === 'assistant' && message.runId ? { runId: message.runId } : {}),
    ...(status === 'usage_limit' ? { usageLimitResetsAt: message.usageLimitResetsAt ?? null } : {}),
    ...(status === 'interrupted'
      ? {
          interruption: {
            cause: message.interruptionCause ?? null,
            detail: message.interruptionDetail ?? null,
            runId: message.runId ?? null,
            continuedAt: message.continuedAt ?? null,
          },
        }
      : {}),
    ...(message.metadata ? { metadata: message.metadata } : {}),
    ...(attachments.length ? { attachments } : {}),
    ...(message.handoff
      ? {
          handoff: {
            text: message.handoff.text ?? null,
            fromProviderName: message.handoff.fromProviderName ?? null,
            toProviderName: message.handoff.toProviderName ?? null,
            turns: message.handoff.turns ?? null,
            resumed: message.handoff.resumed ?? null,
          },
        }
      : {}),
    ...(message.notices?.some((n) => n.text?.trim())
      ? { notices: message.notices.filter((n) => n.text?.trim()).map((n) => ({ text: n.text, kind: n.kind ?? null, at: n.at ?? null })) }
      : {}),
    // Both ends or neither: a duration needs the two, and a reply without them does not fold
    ...(message.turnStartTime && message.turnEndTime
      ? { turnStartedAt: message.turnStartTime, turnEndedAt: message.turnEndTime }
      : {}),
  };
}

/**
 * How a stored reply ended, in the renderers' terms. `failed` is the renderers' `error`
 * (the reply keeps what it had written, and says it failed under it); a completed reply
 * has no stored status.
 */
function toMessageStatus(status: string | null | undefined): ChatMessage['status'] | undefined {
  switch (status) {
    case 'stopped':
      return 'stopped';
    case 'failed':
      return 'error';
    case 'usage_limit':
      return 'usage_limit';
    case 'compacted':
      return 'compacted';
    case 'interrupted':
      return 'interrupted';
    case 'continuation':
      return 'continuation';
    default:
      return undefined;
  }
}

/**
 * Stored attachments to renderable ones. On a reply only the uploads are listed: the
 * images its tool calls returned are shown on the tool call that returned them.
 */
function toAttachments(role: ChatMessage['role'], attachments: AttachmentDto[] | null | undefined): MessageAttachment[] {
  return (attachments ?? [])
    .filter((a) => role === 'user' || a.origin !== 'ToolResult')
    .map((a) => ({
      type: a.mediaType.startsWith('image/') ? 'image' : 'file',
      attachmentId: a.id,
      fileName: a.fileName ?? null,
      mediaType: a.mediaType,
      size: a.size,
    }));
}

/**
 * A thread to a sidebar entry.
 *
 * An untitled thread gets a placeholder rather than an empty row: a blank line
 * in the history list is unclickable-looking and tells the user nothing. The
 * default is overridable because "New chat" is the framework's guess at what a
 * product calls a fresh conversation.
 */
export function toThreadItem(
  thread: Pick<AgentThreadDto, 'id' | 'lastActivityTime'>
    & Partial<Pick<
      AgentThreadDto,
      'title' | 'titlePending' | 'creationTime' | 'lastUserMessageTime' | 'archivedTime' | 'origin' | 'running' | 'awaitingOwner' | 'unread'
      | 'forkedFrom'
    >>,
  untitledLabel = 'New chat',
): ThreadItem {
  return {
    id: thread.id,
    title: thread.title || untitledLabel,
    updatedAt: thread.lastActivityTime,
    ...(thread.lastUserMessageTime ? { userMessageAt: thread.lastUserMessageTime } : {}),
    ...(thread.creationTime ? { createdAt: thread.creationTime } : {}),
    ...(thread.archivedTime ? { archived: true } : {}),
    ...(thread.titlePending ? { titlePending: true } : {}),
    ...(thread.origin ? { origin: thread.origin } : {}),
    ...(thread.awaitingOwner ? { awaitingOwner: true } : {}),
    ...(thread.running ? { running: true } : {}),
    ...(thread.unread ? { unread: true } : {}),
    ...(thread.forkedFrom ? { forkedFrom: thread.forkedFrom.threadId } : {}),
  };
}

/** Map a page of threads in one call. */
export function toThreadItems(
  threads: ReadonlyArray<Parameters<typeof toThreadItem>[0]>,
  untitledLabel?: string,
): ThreadItem[] {
  return threads.map((t) => toThreadItem(t, untitledLabel));
}

/** Map a list of stored messages in one call. */
export function toChatMessages(
  messages: ReadonlyArray<Parameters<typeof toChatMessage>[0]>,
): ChatMessage[] {
  return messages.map(toChatMessage);
}
