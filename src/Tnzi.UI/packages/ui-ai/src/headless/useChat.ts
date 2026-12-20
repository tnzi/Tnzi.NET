/**
 * useChat - core chat state store.
 *
 * Owns the message list, streaming flag, thread lifecycle and abort control.
 * All message updates are immutable: arrays are replaced, never mutated.
 *
 * ## Transport is the consumer's
 *
 * This composable deliberately performs no network I/O. Applications differ in
 * how they reach the backend (admin gateway, embedded widget with its own
 * origin, a proxy that injects auth), so the transport stays outside and feeds
 * results back in through `addMessage` / `appendDelta` / `updateMessage` /
 * `setStreaming` / `setError`.
 *
 * `send()` still owns the AbortController for the turn, and exposes it as
 * `signal` - pass that to `streamChat()` from `@tnzi/core/services/ai` (or any
 * `fetch`) so `abort()`, `clearThread()`, `loadThread()` and unmounting all
 * actually cancel the in-flight request instead of letting it run to
 * completion in the background.
 *
 * @example
 * ```ts
 * const chat = useChat()
 * chat.send(text)
 * const assistantId = chat.messages.value.at(-1)!.id
 * await streamChat({
 *   url, body, signal: chat.signal.value ?? undefined,
 *   onDelta: (t) => chat.appendDelta(assistantId, 'content', t),
 *   onError: (e) => chat.setError(e instanceof Error ? e : new Error(String(e))),
 *   onDone: () => { chat.updateMessage(assistantId, { isStreaming: false, status: 'done' }); chat.setStreaming(false) },
 * })
 * ```
 */

import {
  ref,
  shallowRef,
  readonly,
  computed,
  onScopeDispose,
  type Ref,
  type DeepReadonly,
  type ComputedRef,
} from 'vue';
import type { ToolFileChangeDto, ToolInteractionDetailDto, ToolResultBlockDto, ToolTaskDetailDto, UsageLimitWindow } from '@tnzi/core/services/ai';
import { scheduleFrame } from '../utils/scheduleFrame';

// ---------------------------------------------------------------------------
// Types
// ---------------------------------------------------------------------------

export type MessageRole = 'user' | 'assistant' | 'system' | 'tool';

export interface TokenUsage {
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  cachedInputTokens: number;
  cacheCreationTokens: number;
}

export interface ToolCallInfo {
  name: string;
  /**
   * The call's id, when the backend reports one (external CLI agents). The
   * start and the result of one call arrive as two events with the same id.
   */
  id?: string | null;
  /**
   * `running` / `completed` / `failed` when the backend reports it (external
   * CLI agents). It beats `isSuccess`, which defaults to true on a call that
   * has not finished yet.
   */
  status?: string | null;
  durationMs?: number | null;
  /** Outcome as the backend reports it (`ToolCallDetail`). Absent while pending. */
  isSuccess?: boolean | null;
  /** Error message when `isSuccess` is false. */
  error?: string | null;
  /** The arguments as the agent sent them: a JSON value (usually an object), or text. */
  input?: unknown;
  output?: string | null;
  /**
   * What the tool returned, block by block (external CLI agents): `text`, `image` (an
   * `attachmentId`, read through the thread's attachment endpoint) and `file` (a file the
   * tool handed over, by `name` and `uri`).
   */
  result?: ToolResultBlockDto[] | null;
  /** How long the reply text was when the call happened (external CLI agents). */
  textOffset?: number | null;
  /**
   * The `id` of the sub-agent dispatch this call was made in: a call the sub-agent made, shown in the sub-agent's
   * own view (`TTaskPanel`) rather than in the reply. Absent for the main agent's calls.
   */
  parentId?: string | null;
  /**
   * Set when this call started a CLI task (external CLI agents): a sub-agent or a command in the background, with its
   * kind, description, state and usage, and for a sub-agent its steps and report.
   */
  task?: ToolTaskDetailDto | null;
  /**
   * Set when the call waited on the user (external CLI agents): the permission, questions or plan, and how it was
   * resolved. A resolved one is shown as a receipt (`TResolutionReceipt`) instead of the call's own card.
   */
  interaction?: ToolInteractionDetailDto | null;
  /**
   * The files the call changed as the CLI reported them (external CLI agents). Absent when it reported none:
   * `turn-changes` then works the change out from `input`.
   */
  fileChanges?: ToolFileChangeDto[] | null;
}

export interface MessageAttachment {
  type: 'image' | 'file';
  url?: string | null;
  fileId?: string | null;
  fileName?: string | null;
  base64Data?: string | null;
  mediaType?: string | null;
  /** A stored chat attachment, read through the thread's attachment endpoint. */
  attachmentId?: string | null;
  /** Size in bytes, when known. */
  size?: number | null;
}

/** A context compaction an external CLI agent reported (`compacted` stream event). */
export interface ChatCompaction {
  /** `manual` (`/compact`) or `auto` (the context was nearly full). */
  trigger?: string;
  preTokens?: number;
  postTokens?: number;
}

/**
 * The conversation moved to another external CLI at this turn (`handoff` stream event): shown as a quiet line at the
 * start of the turn's answer.
 */
export interface ChatHandoff {
  /** The line to show, as the server worded it ("Switched from Claude Code to Codex, handed over the last 4 turn(s)."). */
  text?: string | null;
  /** The CLI that answered until now, and the one that answers from this turn on (display names). */
  fromProviderName?: string | null;
  toProviderName?: string | null;
  /** Turns handed over; with `resumed`, the turns the CLI missed. */
  turns?: number | null;
  /** The CLI continued its own earlier session of this conversation. */
  resumed?: boolean | null;
}

/**
 * A quiet line shown before a message, left by the application rather than said by anyone ("Switched from account A to
 * account B and continued"): the `notice` stream event, or `notices` of a stored message.
 */
export interface ChatNotice {
  /** The line, shown as is. */
  text: string;
  /** The application's own kind; the framework does not interpret it. */
  kind?: string | null;
  /** When it happened (ISO). */
  at?: string | null;
}

/** The line a {@link ChatHandoff} shows: its own `text`, else "Switched from {from} to {to}" in `fallback`; '' when neither. */
export function handoffLine(handoff: ChatHandoff | null | undefined, fallback: string): string {
  if (!handoff) return '';
  const text = handoff.text?.trim();
  if (text) return text;
  const from = handoff.fromProviderName?.trim();
  const to = handoff.toProviderName?.trim();
  return from && to ? fallback.replace('{from}', from).replace('{to}', to) : '';
}

/**
 * How an interrupted turn was cut off (a reply with status 'interrupted').
 * `cause`: `service_restart` (the service stopped mid-turn, e.g. a deploy) or
 * `process_exited` (the external CLI process exited before it finished); absent
 * when the server did not say.
 */
export interface ChatInterruption {
  cause?: string | null;
  /** What the server knew beyond the cause (an exit code, say), for an info tip. */
  detail?: string | null;
  /** The run that was cut off: what `continueRun` takes. */
  runId?: string | null;
  /** When the turn was continued (ISO); a turn continues once. */
  continuedAt?: string | null;
}

/** A background task an external CLI agent is waiting on before it answers again (`turn_completed` stream event). */
export interface ChatBackgroundTask {
  /** The CLI's own task id. */
  id: string;
  /** What the task does, when the CLI said. */
  description?: string | null;
  /** The CLI's kind of task (`local_bash`, `local_agent`, ...), passed on as it came. */
  kind?: string | null;
}

export interface ChatMessage {
  id: string;
  role: MessageRole;
  content: string;
  /** Reasoning / thinking process text (e.g., DeepSeek-R1). */
  reasoning?: string | null;
  toolCalls?: ToolCallInfo[] | null;
  attachments?: MessageAttachment[] | null;
  usage?: TokenUsage | null;
  /** Agent name (for multi-agent / Handoff scenarios). */
  agentName?: string | null;
  /** ISO date string. */
  createdAt: string;
  /** Whether this message is still being streamed. */
  isStreaming?: boolean;
  /** Model used to generate this message. */
  model?: string | null;
  /** Parent message ID for branching. */
  parentId?: string | null;
  /** Feedback rating (true = positive, false = negative, null = none). */
  feedbackRating?: boolean | null;
  /** Lifecycle status. 'error' / 'stopped' render dedicated UI in both message
   *  renderers (TThreadMessage and TChatMessage); both built-in transports write it.
   *  'usage_limit': a usage limit stopped the reply. `errorCode` says whose:
   *  `AI_USAGE_LIMIT_REACHED` is a limit this deployment set for the user,
   *  `AI_CLI_USAGE_LIMIT` the external CLI's own account (TThreadMessage words
   *  the two differently, with `usageLimitResetsAt` when known).
   *  'compacted': the turn only compacted the conversation's context (`/compact`
   *  on an external CLI agent) and has no answer of its own; `compaction` has the
   *  token counts when the stream carried them.
   *  'waiting': an external CLI agent finished an answer and its background
   *  tasks (`backgroundTasks`, e.g. a dev server) are still running; the CLI
   *  answers again by itself when they finish. Not a turn in progress: the row
   *  is not `isStreaming`, has no content and the conversation is free. It
   *  turns 'streaming' when that next answer begins, and goes when a new turn
   *  is sent (the server hands the tasks to that turn).
   *  'interrupted': the turn was cut off from outside (the service restarted, or the
   *  external CLI process exited) before it finished; `interruption` says how, and
   *  whether it was already continued.
   *  'continuation': on a user message, the platform's prompt that continued an
   *  interrupted turn (`POST /chat/runs/{runId}/continue`); the user wrote nothing,
   *  so renderers show a short notice instead of a bubble. */
  status?: 'streaming' | 'waiting' | 'done' | 'stopped' | 'error' | 'usage_limit' | 'compacted' | 'interrupted' | 'continuation';
  /** With status 'interrupted': what cut the turn off, and whether it was continued. */
  interruption?: ChatInterruption | null;
  /** With status 'waiting': the background tasks the run waits on, as the server reported them (may be empty). */
  backgroundTasks?: ChatBackgroundTask[] | null;
  /** The context compaction this turn did (`compacted` stream event), when there was one. */
  compaction?: ChatCompaction | null;
  /**
   * On a reply: the conversation moved to another external CLI at this turn (`handoff` stream event), shown as a quiet
   * line above the answer. `useChatThreads` fills it from the live stream; a product mapping stored messages may set it.
   */
  handoff?: ChatHandoff | null;
  /**
   * Quiet lines shown before the message, in order (`ChatNotice`). `useChatThreads` fills them from the live `notice`
   * stream event and from stored messages; a product may set its own.
   */
  notices?: readonly ChatNotice[] | null;
  /** Error message shown when status === 'error', or why a user message with delivery 'rejected' was not sent. */
  error?: string | null;
  /**
   * With status 'error' or 'usage_limit': the server's error code, when it gave one
   * (`useChatThreads` fills it). Lets a renderer or `describeError` word the failure
   * in the product's own copy.
   */
  errorCode?: string | null;
  /** With status 'error': the error envelope's `errorDetails`, when the server gave them. */
  errorDetails?: Record<string, unknown> | null;
  /** With status 'usage_limit': when the limit resets (ISO), if the server knew. */
  usageLimitResetsAt?: string | null;
  /**
   * When the turn this answer belongs to started working, and when it ended (ISO). Set together, by whoever saw both
   * ends: the server on a stored reply (`turnStartTime` / `turnEndTime`), `useChatThreads` on a turn it sent and saw
   * end. Absent when nobody did (a turn joined midway, built-in engine replies): the turn then shows no duration and
   * does not fold its steps.
   */
  turnStartedAt?: string | null;
  turnEndedAt?: string | null;
  /** With status 'usage_limit' and `AI_USAGE_LIMIT_REACHED`: the window at its limit, if the server said. */
  usageLimitWindow?: UsageLimitWindow | null;
  /**
   * On a reply of an external run: the run that wrote it (`ThreadMessageDto.runId`; `useChatThreads` stamps it on a
   * live reply once the stream names the run). Replies on both sides of a message the run took in mid-turn share it;
   * a new turn is a new run. Absent on built-in engine replies and user messages.
   */
  runId?: string | null;
  /** Position in the stored thread; absent on a message not stored yet. */
  order?: number | null;
  /** On a user message: the per-turn metadata it was sent with. */
  metadata?: Record<string, unknown> | null;
  /**
   * On a user message this client sent (`useChatThreads` writes it): whether it reached the server.
   * Absent on messages read from the server, which got there. See {@link MessageDelivery}.
   */
  delivery?: MessageDelivery | null;
  /** On a user message this client sent: the client's own id for it (`ChatRequestDto.clientMessageId`). */
  clientMessageId?: string | null;
}

/**
 * Where a user message the client sent stands:
 *  - `'uploading'`: its attachments are still being read or uploaded; nothing was sent yet.
 *  - `'sending'`: sent, and the server has not answered yet.
 *  - `'sent'`: the server took it.
 *  - `'unconfirmed'`: the connection broke and the server could not be asked whether it arrived;
 *    asking again (`useChatThreads().checkDelivery`) settles it. Nothing is sent again by itself.
 *  - `'rejected'`: the server refused it before its turn started (a usage limit, a rule), or it proved
 *    not to have arrived (`AI_CLIENT_MESSAGE_NOT_FOUND`). `error` / `errorCode` say why;
 *    `useChatThreads().resendMessage` sends it again under the same client id, and an edit sends the new text.
 */
export type MessageDelivery = 'uploading' | 'sending' | 'sent' | 'unconfirmed' | 'rejected';

export interface UseChatOptions {
  /** Initial thread ID to load. */
  threadId?: string | null;
  /** Called whenever `setError` records a non-null error. */
  onError?: (error: Error) => void;
  /** Called by `send()` right after the placeholder messages are appended. */
  onStreamStart?: () => void;
  /** Called by `abort()` once the in-flight turn has been cancelled. */
  onStreamEnd?: () => void;
}

export interface UseChatReturn {
  /** Reactive message list. */
  messages: DeepReadonly<Ref<readonly ChatMessage[]>>;
  /** Whether an assistant response is currently streaming. */
  isStreaming: DeepReadonly<Ref<boolean>>;
  /** Current error (null if none). */
  error: DeepReadonly<Ref<Error | null>>;
  /** Current thread ID (may be set after first message). */
  currentThreadId: DeepReadonly<Ref<string | null>>;
  /** Current agent name (for Handoff tracking). */
  currentAgentName: DeepReadonly<Ref<string | null>>;
  /**
   * AbortSignal for the turn started by the most recent `send()`, or null when
   * nothing is in flight. Hand this to the transport so cancellation works.
   */
  signal: ComputedRef<AbortSignal | null>;
  /** Number of messages. */
  messageCount: ComputedRef<number>;
  /** Send a user message. */
  send: (content: string, files?: MessageAttachment[]) => void;
  /** Re-ask the question behind an assistant message: truncates the thread to
   *  before that question, then sends it again (one user turn, no duplicate). */
  regenerate: (messageId: string) => void;
  /** Abort the current streaming request. */
  abort: () => void;
  /** Clear all messages and reset thread. */
  clearThread: () => void;
  /** Load an existing thread's messages. */
  loadThread: (threadId: string, messages: ChatMessage[]) => void;
  /** Cleanup resources (abort controller, etc.). */
  dispose: () => void;

  // -- Streaming integration API ------------------------------------
  // The composable does not own SSE transport (see `send` docstring
  // for rationale). The following hooks let a consumer's transport
  // adapter feed deltas back into the reactive message list without
  // re-implementing the message store.

  /** Append a user-authored or assistant-authored message verbatim. */
  addMessage: (message: ChatMessage) => void;
  /** Patch an existing message by ID. rAF-batched. */
  updateMessage: (id: string, patch: Partial<ChatMessage>) => void;
  /** Append a delta chunk to a message's `content` or `reasoning`
   *  field, preserving prior content. Synchronous so deltas never
   *  race or coalesce. */
  appendDelta: (id: string, field: 'content' | 'reasoning', delta: string) => void;
  /** Set the global `isStreaming` flag explicitly. Useful when the
   *  consumer owns the streaming lifecycle (e.g. external SSE
   *  client) and needs to mirror its state into the composable. */
  setStreaming: (value: boolean) => void;
  /** Record (or clear) the current transport error. A non-null value also
   *  invokes `options.onError`. */
  setError: (error: Error | null) => void;
  /** Record the agent currently answering, so subsequent assistant
   *  placeholders are stamped with it (Handoff scenarios). */
  setAgentName: (name: string | null) => void;
}

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

let idCounter = 0;

function generateId(): string {
  idCounter += 1;
  return `msg_${Date.now()}_${idCounter}`;
}

// ---------------------------------------------------------------------------
// Composable
// ---------------------------------------------------------------------------

export function useChat(options: UseChatOptions = {}): UseChatReturn {
  const messages = ref<readonly ChatMessage[]>([]) as Ref<readonly ChatMessage[]>;
  const isStreaming = ref(false);
  const error = ref<Error | null>(null);
  const currentThreadId = ref<string | null>(options.threadId ?? null);
  const currentAgentName = ref<string | null>(null);

  const abortController = shallowRef<AbortController | null>(null);
  const signal = computed<AbortSignal | null>(() => abortController.value?.signal ?? null);

  const messageCount = computed(() => messages.value.length);

  // -- Immutable message helpers --

  function addMessage(message: ChatMessage): void {
    messages.value = [...messages.value, message];
  }

  /* Pending patches are keyed by message id and merged, not overwritten.
     A single-slot buffer silently dropped everything but the last call in a
     frame, and during streaming several patches routinely land in the same
     frame: two different messages updating together, or one message getting
     `status` and then `usage`. */
  const pendingUpdates = new Map<string, Partial<ChatMessage>>();
  let updatePending = false;

  function flushMessageUpdate(): void {
    updatePending = false;
    if (pendingUpdates.size === 0) return;
    const batch = new Map(pendingUpdates);
    pendingUpdates.clear();
    messages.value = messages.value.map((msg) => {
      const patch = batch.get(msg.id);
      return patch ? { ...msg, ...patch } : msg;
    });
  }

  function updateMessage(id: string, updates: Partial<ChatMessage>): void {
    const existing = pendingUpdates.get(id);
    pendingUpdates.set(id, existing ? { ...existing, ...updates } : { ...updates });
    if (!updatePending) {
      updatePending = true;
      scheduleFrame(flushMessageUpdate);
    }
  }

  function appendDelta(id: string, field: 'content' | 'reasoning', delta: string): void {
    if (delta === '') return;
    messages.value = messages.value.map((msg) => {
      if (msg.id !== id) return msg;
      if (field === 'content') {
        return { ...msg, content: msg.content + delta };
      }
      return { ...msg, reasoning: (msg.reasoning ?? '') + delta };
    });
  }

  function setStreaming(value: boolean): void {
    isStreaming.value = value;
  }

  function setError(nextError: Error | null): void {
    error.value = nextError;
    if (nextError) options.onError?.(nextError);
  }

  function setAgentName(name: string | null): void {
    currentAgentName.value = name;
  }

  // -- Public API --

  function send(content: string, files?: MessageAttachment[]): void {
    if (isStreaming.value) return;
    error.value = null;

    // Add user message
    const userMessage: ChatMessage = {
      id: generateId(),
      role: 'user',
      content,
      attachments: files ?? null,
      createdAt: new Date().toISOString(),
    };
    addMessage(userMessage);

    // Create assistant placeholder
    const assistantMessage: ChatMessage = {
      id: generateId(),
      role: 'assistant',
      content: '',
      createdAt: new Date().toISOString(),
      isStreaming: true,
      agentName: currentAgentName.value,
    };
    addMessage(assistantMessage);

    isStreaming.value = true;
    // The consumer's transport must forward `signal` (see the file header) or
    // abort() cannot actually stop the request.
    abortController.value = new AbortController();
    options.onStreamStart?.();
  }

  /**
   * Re-ask the question that produced `messageId`.
   *
   * The thread is truncated to just BEFORE the preceding user turn and that
   * turn is sent again, so the list reads [..., user, assistant placeholder]
   * with exactly one copy of the question. Removing only the assistant row
   * and then calling `send()` used to append a second identical user bubble,
   * and a consumer persisting through `onStreamStart` stored the duplicate
   * turn server-side as well. Everything after the target is dropped too: a
   * regenerated answer invalidates the turns that were built on the old one.
   *
   * Ignored while a turn is streaming: an earlier answer's action stays
   * clickable then, and truncating would drop the streaming placeholder
   * under a transport that is still writing to it (`send()` would then
   * no-op on `isStreaming`, leaving the composer locked).
   */
  function regenerate(messageId: string): void {
    if (isStreaming.value) return;
    const idx = messages.value.findIndex((m) => m.id === messageId);
    if (idx === -1) return;
    const target = messages.value[idx];
    if (target?.role !== 'assistant') return;

    // Find the preceding user message
    let userIdx = -1;
    for (let i = idx - 1; i >= 0; i--) {
      if (messages.value[i]?.role === 'user') {
        userIdx = i;
        break;
      }
    }
    const userMessage = userIdx === -1 ? null : messages.value[userIdx];
    if (!userMessage) return;

    messages.value = messages.value.slice(0, userIdx);
    send(userMessage.content, userMessage.attachments ?? undefined);
  }

  function abort(): void {
    if (abortController.value) {
      abortController.value.abort();
      abortController.value = null;
    }

    // Settle any streaming message as stopped: clearing the flag alone left a
    // cut-off answer that read as complete, since the renderers key the
    // "Generation stopped" mark off `status`.
    messages.value = messages.value.map((msg) =>
      msg.isStreaming ? { ...msg, isStreaming: false, status: 'stopped' } : msg,
    );
    isStreaming.value = false;
    options.onStreamEnd?.();
  }

  function clearThread(): void {
    abort();
    messages.value = [];
    currentThreadId.value = null;
    currentAgentName.value = null;
    error.value = null;
  }

  function loadThread(threadId: string, threadMessages: ChatMessage[]): void {
    abort();
    currentThreadId.value = threadId;
    messages.value = [...threadMessages];
    error.value = null;
  }

  function dispose(): void {
    abort();
    pendingUpdates.clear();
  }

  /* Tearing down the owning component (route change, thread switch that
     re-creates the store) must cancel the in-flight turn; otherwise the
     transport keeps streaming to completion against a store nobody reads. */
  onScopeDispose(dispose, true);

  return {
    messages: readonly(messages) as DeepReadonly<Ref<readonly ChatMessage[]>>,
    isStreaming: readonly(isStreaming),
    error: readonly(error),
    currentThreadId: readonly(currentThreadId),
    currentAgentName: readonly(currentAgentName),
    signal,
    messageCount,
    send,
    regenerate,
    abort,
    clearThread,
    loadThread,
    dispose,
    addMessage,
    updateMessage,
    appendDelta,
    setStreaming,
    setError,
    setAgentName,
  };
}
