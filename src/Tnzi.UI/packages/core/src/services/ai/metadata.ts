/**
 * AI Module Metadata - Enum re-exports
 *
 * Re-exports enums from types.ts for backward compatibility.
 * New code should import enums directly from './types'.
 *
 * The per-enum `getXxxLabel` helpers were removed: they hard-coded English
 * labels, had zero consumers (admin AI pages localize via i18n keys +
 * `TStatusBadge` labelKey instead), and shipped ~100 dead lines in dist.
 */

export {
  AgentExecutionMode,
  AgentRunStatus,
  AgentRunNodeStatus,
  WorkflowExecutionMode,
  WorkflowExecutionStatus,
  EvaluationRunStatus,
  UsageGranularity,
  UsageMeteringSource,
  UsageLimitWindow,
  UsageLimitMode,
  SkillScope,
  SkillSource,
  ReasoningEffort,
} from './types';

/**
 * Server capabilities the AI modules declare (backend `AICapabilities`), read with `fetchServerCapabilities`.
 */
export const AiServerCapabilities = {
  /**
   * The built-in agent engine is loaded, so its user-facing surfaces exist: the user profile it injects into prompts
   * (`/user-profile`) and the artifacts its tools write. Absent in an application whose agents all run on external CLI
   * runtimes.
   */
  Engine: 'ai-engine-v1',
} as const;

/**
 * Error codes of the chat endpoints a client is likely to branch on (backend `ErrorCodes`).
 */
export const AiChatErrorCodes = {
  /** The external CLI's account reached its usage limit; see `usageLimitResetsAt`. */
  CliUsageLimit: 'AI_CLI_USAGE_LIMIT',
  /**
   * The user reached a usage limit (5-hour or weekly window). The error details are a `UsageLimitDenialDto`
   * (on a stream: `usageLimitWindow` / `usageLimitResetsAt`); nothing was written for the refused turn.
   */
  UsageLimitReached: 'AI_USAGE_LIMIT_REACHED',
  /** The requested model is not one this user may use with this agent. */
  ModelNotAllowed: 'AI_MODEL_NOT_ALLOWED',
  /** The turn's reasoning effort is not one its model offers to this user. */
  EffortNotAllowed: 'AI_EFFORT_NOT_ALLOWED',
  /** The thread has a reply in progress: stop it before editing, regenerating or continuing. */
  ThreadRunInProgress: 'AI_THREAD_RUN_IN_PROGRESS',
  /**
   * The turn was interrupted (the service restarted, or the CLI process exited mid-turn). On a stream's terminal event,
   * with `interruptionCause` and `runId`: the reply keeps what was written and can be continued once (`continueRun`).
   */
  TurnInterrupted: 'AI_TURN_INTERRUPTED',
  /** The turn cannot be continued: it was not interrupted, was already continued, or the conversation moved on since. */
  TurnNotContinuable: 'AI_TURN_NOT_CONTINUABLE',
  /** The thread's queue holds messages: send or remove them before continuing an interrupted turn. */
  ThreadQueueNotEmpty: 'AI_THREAD_QUEUE_NOT_EMPTY',
  /** The message to edit or regenerate from is not a user message of the thread. */
  MessageNotEditable: 'AI_MESSAGE_NOT_EDITABLE',
  /** The agent is not available for chat to this user. */
  ChatAgentNotAllowed: 'AI_CHAT_AGENT_NOT_ALLOWED',
  /** A per-turn handler refused the turn. */
  CliTurnRefused: 'AI_CLI_TURN_REFUSED',
  /** The per-turn metadata is not valid. */
  InvalidTurnMetadata: 'AI_INVALID_TURN_METADATA',
  /** The thread origin is not well formed. */
  InvalidThreadOrigin: 'AI_INVALID_THREAD_ORIGIN',
  /** The application does not let clients declare this thread origin. */
  ThreadOriginNotAllowed: 'AI_THREAD_ORIGIN_NOT_ALLOWED',
  /** An attachment is larger than allowed. */
  AttachmentTooLarge: 'AI_ATTACHMENT_TOO_LARGE',
  /** More attachments than allowed. */
  TooManyAttachments: 'AI_TOO_MANY_ATTACHMENTS',
  /** An attachment type the agent cannot receive. */
  UnsupportedMediaType: 'AI_UNSUPPORTED_MEDIA_TYPE',
  /** The thread has no queued message with this id (it went out, was removed, or is not the caller's). */
  QueuedMessageNotFound: 'AI_QUEUED_MESSAGE_NOT_FOUND',
  /** The queued message is going out as the next turn right now: it can no longer be changed or removed. */
  QueuedMessageDelivering: 'AI_QUEUED_MESSAGE_DELIVERING',
  /** The thread already holds as many queued messages as allowed. */
  QueueFull: 'AI_QUEUE_FULL',
  /** The application does not let this session queue, edit or send now a queued message (403). */
  QueueNotAllowed: 'AI_QUEUE_NOT_ALLOWED',
  /** A queued message was going out when the service stopped; whether it reached the thread is unknown, so it is held. */
  QueuedMessageInterrupted: 'AI_QUEUED_MESSAGE_INTERRUPTED',
  /** A queued message handed to the running agent was not taken in (the CLI declined it): held for the user to send again. */
  QueuedMessageNotTaken: 'AI_QUEUED_MESSAGE_NOT_TAKEN',
  /** The turn a queued message waited for (or was handed to) was stopped, so it was not sent: held for the user to send or remove. */
  QueuedTurnStopped: 'AI_QUEUED_TURN_STOPPED',
  /**
   * The turn a queued message waited for (or was handed to) failed or was interrupted (the model's API, a usage limit, a
   * timeout, its host lost), so it was not sent: held for the user to send, resume or remove.
   */
  QueuedTurnFailed: 'AI_QUEUED_TURN_FAILED',
  /**
   * The thread already has a user message with this `clientMessageId` (an earlier request got through): no second turn
   * was started. `errorDetails` is a `ClientMessageDto`.
   */
  DuplicateClientMessage: 'AI_DUPLICATE_CLIENT_MESSAGE',
  /** No conversation of the caller's has a message (sent or queued) with this client id: the request did not get through. */
  ClientMessageNotFound: 'AI_CLIENT_MESSAGE_NOT_FOUND',
  /** The thread cannot be rewound now: a turn runs, a request waits for an answer, or messages are queued. */
  ThreadBusy: 'AI_THREAD_BUSY',
  /** The message to rewind to is not one of the caller's own user messages in the thread. */
  MessageNotRewindable: 'AI_MESSAGE_NOT_REWINDABLE',
  /** The message to fork from is not an answer that ended a completed turn. */
  MessageNotForkable: 'AI_MESSAGE_NOT_FORKABLE',
} as const;
