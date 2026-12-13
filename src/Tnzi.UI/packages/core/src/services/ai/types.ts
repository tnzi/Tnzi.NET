/**
 * AI Module Types - Aligned with Tnzi.NET backend AI module
 *
 * Covers: Agents, Chat, Threads, Agent Runs, Skills, Workflows,
 * Evaluations, Usage limits, Usage Analytics, MCP, MCP Tool Analytics,
 * Providers, Personas, Skill Categories, Artifacts, User Profile
 */

import type { PagedQueryDto } from '../../types/pagination';
import type { CliHandoff, CliPermissionOption, CliQuestion } from './cli';

// ============================================
// Enums
//
// The backend registers a global JsonStringEnumConverter, so every enum-typed
// field is serialized on the wire as its PascalCase member NAME (e.g. "Single",
// "Completed", "AwaitingInput") rather than a number. These are declared as
// string enums (member name === value) so `dto.field === EnumType.Member` and
// direct string comparisons both match the payload. Inputs accept either the
// name or the legacy number, so sending the string value back is always safe.
// ============================================

/** Agent execution mode */
export enum AgentExecutionMode {
  Single = 'Single',
  Handoff = 'Handoff',
  AgentAsTools = 'AgentAsTools',
  Router = 'Router',
}

/** Agent run status */
export enum AgentRunStatus {
  Pending = 'Pending',
  Running = 'Running',
  AwaitingApproval = 'AwaitingApproval',
  Completed = 'Completed',
  Failed = 'Failed',
  Cancelled = 'Cancelled',
  RequiresClarification = 'RequiresClarification',
}

/** Agent run node status */
export enum AgentRunNodeStatus {
  Pending = 'Pending',
  Running = 'Running',
  Completed = 'Completed',
  Failed = 'Failed',
  Skipped = 'Skipped',
  AwaitingApproval = 'AwaitingApproval',
  Approved = 'Approved',
  Rejected = 'Rejected',
}

/** Workflow execution mode */
export enum WorkflowExecutionMode {
  Sequential = 'Sequential',
  Parallel = 'Parallel',
  Dag = 'Dag',
}

/**
 * Workflow execution status.
 * Member order mirrors the backend enum
 * (`Tnzi.AI.Workflow.WorkflowExecutionStatus`) exactly - the previous numeric
 * declaration mis-mapped Paused/AwaitingApproval and omitted Cancelled /
 * AwaitingInput.
 */
export enum WorkflowExecutionStatus {
  Running = 'Running',
  Completed = 'Completed',
  Failed = 'Failed',
  Cancelled = 'Cancelled',
  Paused = 'Paused',
  AwaitingApproval = 'AwaitingApproval',
  AwaitingInput = 'AwaitingInput',
}

/** Evaluation run status */
export enum EvaluationRunStatus {
  Running = 'Running',
  Completed = 'Completed',
  Failed = 'Failed',
}

/** Usage analytics time granularity */
export enum UsageGranularity {
  Daily = 'Daily',
  Weekly = 'Weekly',
  Monthly = 'Monthly',
}

/**
 * Who metered and paid for a usage row. Only `Platform` rows carry a cost and count toward the
 * platform's usage windows and budgets; `Subscription` and `OwnKey` rows record tokens only.
 */
export enum UsageMeteringSource {
  Platform = 'Platform',
  Subscription = 'Subscription',
  OwnKey = 'OwnKey',
}

/**
 * The two usage-limit windows. `Session` is the 5-hour window, opened by the first use when none is running;
 * `Weekly` is a run of back-to-back 7-day periods, so it always resets on the same weekday and time.
 */
export enum UsageLimitWindow {
  Session = 'Session',
  Weekly = 'Weekly',
}

/** Thread list archive filter. `All` (the server's default) does not filter. */
export enum ThreadListStatus {
  All = 'All',
  Active = 'Active',
  Archived = 'Archived',
}

/**
 * Whether a thread shows in its owner's conversation lists. Server code decides it; no request
 * carries it. `UntilUserMessage`: kept out until the owner writes in it (an unattended run's
 * thread), then `Listed`. `Never`: kept out for good. The user-facing list and attention counts
 * only ever hold `Listed` threads; every thread stays usable by id.
 */
export enum ThreadListing {
  Listed = 'Listed',
  UntilUserMessage = 'UntilUserMessage',
  Never = 'Never',
}

/**
 * Thread list order inside each tier. Whatever the sort, the list comes in three tiers: threads awaiting their
 * owner (`awaitingOwner`), then running ones (`running`), then the rest. Inside a tier: the owner's last message first
 * (`lastUserMessageTime`, creation when none; default), newest created first, or by title (A-Z, ignoring case); ties go
 * to the newer creation, then the id.
 */
export enum ThreadListSort {
  LastUserMessage = 'LastUserMessage',
  CreationTime = 'CreationTime',
  Title = 'Title',
}

/** How one overridable limit is set: follow the level below, no limit, or an amount. */
export enum UsageLimitMode {
  Inherit = 'Inherit',
  Unlimited = 'Unlimited',
  Limited = 'Limited',
}

/** Skill scope */
export enum SkillScope {
  System = 'System',
  Tenant = 'Tenant',
  User = 'User',
}

/**
 * Shared-resource visibility scope (Provider).
 * System rows are shared across tenants; Tenant rows are tenant-private.
 * Mirrors the backend ResourceScope enum (serialized as PascalCase names).
 */
export enum ResourceScope {
  System = 'System',
  Tenant = 'Tenant',
  User = 'User',
}

/** Skill source */
export enum SkillSource {
  FileSystem = 'FileSystem',
  Database = 'Database',
  Plugin = 'Plugin',
  Managed = 'Managed',
  Project = 'Project',
}

/** Reasoning effort */
export enum ReasoningEffort {
  None = 'None',
  Low = 'Low',
  Medium = 'Medium',
  High = 'High',
  /** Highest effort the provider offers (e.g. Anthropic Opus, OpenAI xhigh) */
  Max = 'Max',
}

// ============================================
// Agent Types
// ============================================

/** Agent DTO */
export interface AgentDto {
  id: string;
  name: string;
  description?: string | null;
  instructions?: string | null;
  provider: string;
  model?: string | null;
  toolGroups?: string[] | null;
  temperature?: number | null;
  maxTokens?: number | null;
  timeoutSeconds?: number | null;
  isEnabled: boolean;
  executionMode: AgentExecutionMode;
  executionConfig?: AgentExecutionConfigDto | null;
  domains?: string[] | null;
  roles?: string[] | null;
  qualityTier: number;
  latencyTier: number;
  costTier: number;
  /** Persona (soul) content injected as a &lt;soul&gt; block. Inline on the agent. */
  persona?: string | null;
  /** Assigned knowledge base IDs (RAG). Retrieval is scoped to these at runtime. */
  knowledgeBaseIds?: string[] | null;
  /** Assigned skill slugs. Only these skills are visible to the agent at runtime. */
  skillSlugs?: string[] | null;
  creationTime: string;
  lastModificationTime?: string | null;
}

/** Agent execution configuration */
export interface AgentExecutionConfigDto {
  handoff?: HandoffExecutionConfigDto | null;
  router?: RouterExecutionConfigDto | null;
  agentAsTools?: AgentAsToolsExecutionConfigDto | null;
}

export interface HandoffExecutionConfigDto {
  targets: Record<string, string>;
  maxHandoffs?: number | null;
  allowReturnToSource?: boolean | null;
}

export interface RouterExecutionConfigDto {
  targets: Record<string, string>;
  allowDirectResponse?: boolean | null;
}

export interface AgentAsToolsExecutionConfigDto {
  agents: Record<string, string>;
}

/** Create agent request */
export interface CreateAgentDto {
  name: string;
  description?: string | null;
  instructions?: string | null;
  provider: string;
  model?: string | null;
  toolGroups?: string[] | null;
  temperature?: number | null;
  maxTokens?: number | null;
  timeoutSeconds?: number | null;
  isEnabled?: boolean;
  executionMode?: AgentExecutionMode;
  executionConfig?: AgentExecutionConfigDto | null;
  domains?: string[] | null;
  roles?: string[] | null;
  qualityTier?: number;
  latencyTier?: number;
  costTier?: number;
  /** Persona (soul) content injected as a &lt;soul&gt; block (optional). */
  persona?: string | null;
  /** Assigned knowledge base IDs (RAG). */
  knowledgeBaseIds?: string[] | null;
  /** Assigned skill slugs. */
  skillSlugs?: string[] | null;
}

/**
 * Update agent request. PATCH semantics: an omitted or `null` field is left as
 * it is.
 */
export interface UpdateAgentDto {
  name?: string | null;
  /** Pass an empty string to clear. */
  description?: string | null;
  /** System prompt. Pass an empty string to clear. */
  instructions?: string | null;
  provider?: string | null;
  /** Pass an empty string to clear; the provider's default model then applies. */
  model?: string | null;
  toolGroups?: string[] | null;
  /** A set value cannot be cleared through an update (`null` = no change). */
  temperature?: number | null;
  /** A set value cannot be cleared through an update (`null` = no change). */
  maxTokens?: number | null;
  timeoutSeconds?: number | null;
  isEnabled?: boolean | null;
  executionMode?: AgentExecutionMode | null;
  executionConfig?: AgentExecutionConfigDto | null;
  domains?: string[] | null;
  roles?: string[] | null;
  qualityTier?: number | null;
  latencyTier?: number | null;
  costTier?: number | null;
  /**
   * Persona (soul) content. Omit to leave unchanged, pass an empty string
   * to clear, pass content to set.
   */
  persona?: string | null;
  /** Assigned knowledge base IDs (RAG). Pass an empty array to clear all. */
  knowledgeBaseIds?: string[] | null;
  /** Assigned skill slugs. Pass an empty array to clear all. */
  skillSlugs?: string[] | null;
  changeNote?: string | null;
}

/** Tool group catalog entry (assignable tool groups for an agent). */
export interface ToolGroupDto {
  name: string;
  toolCount: number;
  toolNames: string[];
}

/** Agent memory entry (admin-curated long-term memory). */
export interface AgentMemoryDto {
  id: string;
  content: string;
  category?: string | null;
  importance: number;
  source?: string | null;
  accessCount: number;
  lastAccessedTime?: string | null;
  creationTime: string;
}

/** Agent memory list query. */
export interface AgentMemoryListQueryDto extends PagedQueryDto {
  category?: string | null;
  keyword?: string | null;
}

/** Create agent memory request. */
export interface CreateAgentMemoryDto {
  content: string;
  category?: string | null;
  importance?: number;
}

/** Update agent memory request. */
export interface UpdateAgentMemoryDto {
  content?: string | null;
  category?: string | null;
  importance?: number | null;
}

/** Agent list query parameters */
export interface AgentListQueryDto extends PagedQueryDto {
  keyword?: string | null;
  provider?: string | null;
  isEnabled?: boolean | null;
  executionMode?: AgentExecutionMode | null;
  domain?: string | null;
  role?: string | null;
  minQualityTier?: number | null;
  maxLatencyTier?: number | null;
  maxCostTier?: number | null;
}

/** Run agent request */
export interface RunAgentRequestDto {
  message?: string | null;
  content?: ContentPartDto[] | null;
  threadId?: string | null;
  userId?: string | null;
}

/** Agent response */
export interface AgentResponseDto {
  content: string;
  finishReason?: string | null;
  model?: string | null;
  usage?: TokenUsageDto | null;
  citations?: CitationDto[] | null;
  handoffPath?: string[] | null;
  finalAgentName?: string | null;
  reasoning?: string | null;
}

/** Token usage */
export interface TokenUsageDto {
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  cachedInputTokens: number;
  cacheCreationTokens: number;
}

/** RAG citation */
export interface CitationDto {
  sourceName?: string | null;
  sourceLink?: string | null;
  text: string;
  score?: number | null;
}

/** Agent version snapshot */
export interface AgentVersionDto {
  id: string;
  agentId: string;
  version: number;
  changeNote?: string | null;
  configSnapshot: string;
  creationTime: string;
}

/** Agent version query */
export interface AgentVersionQueryDto extends PagedQueryDto {}

/** Agent validation result */
export interface AgentValidationResultDto {
  agentId: string;
  agentName: string;
  isValid: boolean;
  checks: ValidationCheckDto[];
}

export interface ValidationCheckDto {
  name: string;
  passed: boolean;
  details?: string | null;
}

/** Agent health summary */
export interface AgentHealthSummaryDto {
  totalAgents: number;
  healthyAgents: number;
  unhealthyAgents: number;
  disabledAgents: number;
  unhealthyDetails: AgentValidationResultDto[];
}

/**
 * Configure A/B test request.
 * Backend stores this in `Agent.Configuration` JSON; routes a `trafficPercentB`
 * slice of traffic to version B (experiment) vs version A (control).
 */
export interface ConfigureAbTestDto {
  /** Version number for variant A (control group). */
  versionA: number;
  /** Version number for variant B (experiment group). */
  versionB: number;
  /** Traffic percentage routed to variant B (0-100). */
  trafficPercentB: number;
}

// ============================================
// Chat Types
// ============================================

/** Chat request */
export interface ChatRequestDto {
  message?: string | null;
  content?: ContentPartDto[] | null;
  agentId?: string | null;
  threadId?: string | null;
  provider?: string | null;
  model?: string | null;
  toolGroups?: string[] | null;
  userId?: string | null;
  /**
   * This turn's reasoning effort, the request's only one: a runtime-native value from the turn's model
   * (`ChatModelDto.efforts`). One the model does not offer is refused with 403 `AI_EFFORT_NOT_ALLOWED`, and so is one a
   * built-in agent cannot use (it takes none / low / medium / high / max); null keeps the agent's own setting.
   */
  effort?: string | null;
  /**
   * Replace this user message of the thread (and everything after it) with the request's
   * `message` / `content`. Needs `threadId`.
   */
  editMessageId?: string | null;
  /**
   * Send the thread's last user message again (with its attachments) for a new reply.
   * Needs `threadId`; leave `message` and `content` empty.
   */
  regenerate?: boolean;
  /**
   * Per-turn metadata: a small set of values the consumer defines (string keys, any JSON
   * values), such as the ids of the devices the message points at. The server bounds it
   * (default 16 keys, 4 KB; keys start with a letter and use letters, digits, `_ . : -`),
   * hands it to its per-turn handlers and stores it with the user message.
   */
  metadata?: Record<string, unknown> | null;
  /**
   * Where the conversation came from, when this message starts a new thread (`threadId` is null):
   * stored as the thread's `origin`. The server accepts only values the application lets clients
   * declare (`AI:Chat:AllowedThreadOrigins` or its own `IThreadOriginPolicy`) and answers anything
   * else with 400 `AI_THREAD_ORIGIN_NOT_ALLOWED`. Ignored when the message continues a thread.
   */
  origin?: string | null;
  /**
   * The client's own id for this message (a fresh `crypto.randomUUID()` for every message the user writes). The thread
   * keeps one user message per id: a request with an id it already has starts no second turn and is refused with
   * 409 `AI_DUPLICATE_CLIENT_MESSAGE`, whose `errorDetails` is a `ClientMessageDto`. When a request breaks off before
   * the client learns whether it got through, ask `getClientMessage(id)` instead of sending again.
   */
  clientMessageId?: string | null;
}

/** Chat response */
export interface ChatResponseDto {
  content: string;
  finishReason?: string | null;
  model?: string | null;
  usage?: TokenUsageDto | null;
  threadId?: string | null;
  handoffPath?: string[] | null;
  citations?: CitationDto[] | null;
  reasoning?: string | null;
  /** Persisted user message ID for this turn (null when persistence was skipped). */
  userMessageId?: string | null;
  /** Persisted assistant message ID for this turn (null when persistence was skipped). */
  assistantMessageId?: string | null;
}

/**
 * Tool call detail. Mirrors backend `ToolCallDetail` (name, duration, outcome);
 * emitted on the stream once the tool has run, and persisted on the thread
 * message.
 *
 * For an agent bound to an external CLI runtime a call arrives twice with the
 * same `id`: when it starts (`status: 'running'`, with `input`) and when its
 * result is in (`completed` / `failed`, with `result`). `isSuccess` defaults to
 * true on the backend, so read `status` first when it is present.
 */
export interface ToolCallDetailDto {
  name: string;
  /** The call's id (external CLI agents). */
  id?: string | null;
  /** `running` / `completed` / `failed` (external CLI agents). */
  status?: string | null;
  durationMs?: number | null;
  /** Whether the call succeeded. */
  isSuccess?: boolean | null;
  /** Error message when `isSuccess` is false. */
  error?: string | null;
  /** The arguments as the agent sent them (external CLI agents: a JSON value, usually an object). */
  input?: unknown;
  output?: string | null;
  /** What the tool returned, block by block (external CLI agents). Images carry an attachment id, not bytes. */
  result?: ToolResultBlockDto[] | null;
  /** How long the reply text was when the call happened, to place the call within it (external CLI agents). */
  textOffset?: number | null;
  /**
   * The `id` of the sub-agent dispatch this call was made in (a call the sub-agent made, not the main agent).
   * Absent for the main agent's calls. Show such calls in the sub-agent's own view, not in the reply.
   */
  parentId?: string | null;
  /**
   * Set when this call started a CLI task (external CLI agents): a sub-agent, or a command running in the
   * background. Its kind, description, state and usage, and for a sub-agent its steps and report.
   */
  task?: ToolTaskDetailDto | null;
  /**
   * The files the call changed, as the CLI reported them (external CLI agents): claude's `structuredPatch` as hunks
   * with real line numbers, an ACP `diff` block as old and new text. Absent when the CLI reported none; work the
   * change out from `input` then (an `apply_patch` text, `Edit` / `MultiEdit` / `Write` arguments).
   */
  fileChanges?: ToolFileChangeDto[] | null;
  /**
   * Set when the call waited on the user (external CLI agents): the permission it asked for, the questions it asked or
   * the plan it handed in, and how that was resolved. Stays on the stored reply, so a client shows it as a receipt.
   */
  interaction?: ToolInteractionDetailDto | null;
}

/**
 * What a tool call waited on the user for and how it was resolved (backend `ToolInteractionDetail`). The outcome fields
 * are absent while it waits (`status: 'Pending'`).
 */
export interface ToolInteractionDetailDto {
  requestId?: string | null;
  /** `permission`, `question` or `plan`. */
  kind: string;
  /** `Pending`, `Allowed`, `Denied`, `TimedOut` or `Cancelled`. */
  status: string;
  title?: string | null;
  /** A question request's questions, in the order asked. */
  questions?: { question: string; header?: string | null; multiSelect?: boolean }[] | null;
  /** A plan request's plan (markdown). */
  plan?: string | null;
  optionId?: string | null;
  /** The chosen option as the request named it. */
  optionLabel?: string | null;
  /** Question text to the answers given. */
  answers?: Record<string, string[]> | null;
  /** What the user told the agent with a refusal. */
  feedback?: string | null;
  /** The device or client the answer came from, as the answer named it (`CliPermissionAnswerDto.resolvedOn`). */
  resolvedOn?: string | null;
  /** When it was resolved (UTC ISO). */
  resolvedAt?: string | null;
}

/**
 * One file a tool call changed (backend `ToolFileChange`): either `hunks` (unified-diff ranges whose lines start with
 * `' '`, `'+'` or `'-'`) or `oldText` / `newText` (before and after, to diff on the client). The server keeps at most
 * 2000 lines and 96000 characters per call; `truncated` says something was left out.
 */
export interface ToolFileChangeDto {
  path: string;
  /** The path it had before, when the call moved it. */
  oldPath?: string | null;
  /** `create`, `update` or `delete`, when the CLI said. */
  kind?: 'create' | 'update' | 'delete' | string | null;
  hunks?: ToolFileHunkDto[] | null;
  oldText?: string | null;
  newText?: string | null;
  truncated?: boolean;
}

/** A changed range of a file, unified-diff style (backend `ToolFileHunk`). */
export interface ToolFileHunkDto {
  oldStart: number;
  oldLines: number;
  newStart: number;
  newLines: number;
  lines: string[];
}

/**
 * A task an external CLI agent started (backend `ToolTaskDetail`): a sub-agent or a command in the background. A
 * sub-agent's calls are entries of the same tool-call list with `parentId` set to the dispatch's `id`; `steps` gives the
 * order of those calls and of the text it wrote. The call that started the task completes when it returns (at once for
 * a background task): `status` here is the task's own state.
 */
export interface ToolTaskDetailDto {
  /** The CLI's task id: what stopping the task takes (`useChatApi().stopTask`). */
  taskId?: string | null;
  /** `agent`, `command`, or the CLI's own word for another kind. */
  kind?: string | null;
  /** A sub-agent's type (`general-purpose`, `Explore`, ...). */
  agentType?: string | null;
  /** The model a sub-agent answers with, when its replies were seen. */
  model?: string | null;
  /** The short description it was started with. */
  description?: string | null;
  /** The task a sub-agent was given. */
  prompt?: string | null;
  /**
   * Runs in the background (the call that started it returned at once). Absent when not known: a stand-in from a
   * later run sees only the task's progress and outcome, which do not say.
   */
  background?: boolean | null;
  /** `running`, `completed`, `failed` or `stopped` (`CliTaskStatus`). */
  status?: string | null;
  /**
   * When it started (ISO), to show how long a running one has taken: when the call that started it began, or when the
   * CLI reported it starting. Absent when neither was seen (a stand-in from a later run).
   */
  startedAt?: string | null;
  /** How long it ran (ms), as last reported. */
  durationMs?: number | null;
  /** How many tool calls it made, as last reported (counts those of sub-agents it dispatched too). */
  toolUseCount?: number | null;
  totalTokens?: number | null;
  /** What it is doing now. */
  activity?: string | null;
  /** Its report: a sub-agent's final report, a command's exit note. */
  result?: string | null;
  steps?: ToolTaskStepDto[] | null;
}

/** One step of a sub-agent: text it wrote, or one of its tool calls (by id). */
export interface ToolTaskStepDto {
  type: 'text' | 'tool' | string;
  text?: string | null;
  toolCallId?: string | null;
}

/**
 * One block of a tool result (backend `ToolResultBlockDto`). An image is read
 * through `GET /api/threads/{threadId}/attachments/{attachmentId}`.
 */
export interface ToolResultBlockDto {
  /** `text`, `image` or `file` (a file the tool handed over, by name and URI). */
  type: string;
  text?: string | null;
  mediaType?: string | null;
  attachmentId?: string | null;
  /** Name of a `file` block, e.g. `report.pdf`. */
  name?: string | null;
  /** URI of a `file` block as the tool gave it; what it links to is the consumer's call. */
  uri?: string | null;
}

/**
 * Component reference for rich frontend rendering (maps to backend `ComponentRefDto`).
 * The framework never emits one itself: an application that renders interactive components
 * sets it on the stream events of its own streaming endpoint.
 */
export interface ComponentRefDto {
  /** Persistent component ID (for data fetching and session restore) */
  id: string;
  /** Component type, e.g. "DataTable", "Calendar" */
  type: string;
  /** "display" (read-only) or "action" (submittable) */
  category: string;
  /** Title shown above the component */
  title: string;
  /** Total record count (for pagination info) */
  totalCount: number;
  /** Column definitions JSON (ColumnDef[]) */
  columnsJson?: string | null;
  /** "active", "superseded", "submitted" or "expired" */
  status?: string | null;
}

/** Structured stream event types the framework emits in `ChatStreamEvent.eventType`. */
export type ChatStreamEventType =
  | 'clarification'
  | 'todos_updated'
  | 'sub_agent_started'
  | 'sub_agent_completed'
  | 'sub_agent_failed'
  | 'sub_agent_timed_out'
  /**
   * The first event of a turn run by an external CLI agent: carries `runId` (and
   * `userMessageId`), so the client can find the run again after a refresh and cancel it.
   */
  | 'run_started'
  /**
   * An external agent waits for the person attending the turn. `eventData`: `requestId`, `kind`
   * (`permission` / `question` / `plan`), `tool`, `toolCallId`, `input`, `description`, `title`, `reason`,
   * `blockedPath`, `questions` (question requests), `plan` (plan requests), `options` (`id` / `name` / `kind`),
   * `expiresAt`, `status` (`Pending`). Answer with `answerRunPermission` (with `answers` for a question).
   */
  | 'permission_request'
  /**
   * A request got its outcome. `eventData`: `requestId`, `kind`, `status`, `optionId`, `answeredBy`, and `answers`
   * for an answered question.
   */
  | 'permission_resolved'
  /**
   * The external agent finished one answer but the run goes on: the CLI still has background tasks and starts
   * another turn by itself when they finish. `eventData`: `assistantMessageId` (the answer, already stored in the
   * thread) and `backgroundTasks` (`id` / `description` / `kind`). Close the current answer here; text after this
   * event is a new answer. The run (and its terminal chunk) ends after the last turn.
   */
  | 'turn_completed'
  /**
   * The CLI compacted the conversation's context (`/compact`, or automatically when it was nearly full).
   * `eventData`: `trigger` (`manual` / `auto`), `preTokens`, `postTokens`. A turn that only compacted has no
   * answer text; its stored reply has status `compacted`.
   */
  | 'compacted'
  /**
   * A message the user queued while the turn ran reached the agent. `eventData`: `messageId`, `taken`, `text`; when
   * taken `threadMessageId` (the user message it became) and `assistantMessageId` (the answer up to it, stored as its own
   * message); when declined `reason` (it is held in the queue). Close the current answer at a taken one, show the user's
   * message, and let the text after it start a new answer: the conversation then reads as it will after a reload.
   */
  | 'user_message'
  /**
   * The conversation moved to another CLI at this turn. `eventData`: `fromProvider` / `fromProviderName`,
   * `toProvider` / `toProviderName`, `turns`, `resumed`, `level` (`compact` / `full`), `transcriptPath` and `text`
   * (a line to show as is). See `ChatHandoffEventData`.
   */
  | 'handoff'
  /**
   * A quiet line the application leaves at this point of the turn ("Switched from account A to account B and
   * continued"). `eventData`: `text` (`ChatNoticeEventData`). Stored with the turn's answer (`ThreadMessageDto.notices`).
   */
  | 'notice';

/** `eventData` of a `handoff` stream event. */
export interface ChatHandoffEventData {
  fromProvider: string;
  fromProviderName: string;
  toProvider: string;
  toProviderName: string;
  /** Turns handed over; with `resumed`, the turns the CLI missed (0: none). */
  turns: number;
  /** The CLI continued its own earlier session of this conversation. */
  resumed: boolean;
  level: 'compact' | 'full' | string;
  transcriptPath?: string;
  text?: string;
}

/** `eventData` of a `user_message` stream event. */
export interface ChatUserMessageEventData {
  /** The queued message. */
  messageId: string;
  /** Taken in by the agent; false when the CLI declined it (it is held in the queue). */
  taken: boolean;
  text?: string;
  /** Why the CLI did not take it (not taken only). */
  reason?: string;
  /** The user message it became in the thread (taken only). */
  threadMessageId?: string;
  /** The answer up to it, stored as its own message; absent when the agent had said nothing yet. */
  assistantMessageId?: string;
}

/** `eventData` of a `turn_completed` stream event. */
export interface ChatTurnCompletedEventData {
  /** The answer that just ended, already stored in the thread; absent when nothing was stored. */
  assistantMessageId?: string;
  /** Background tasks still running; the CLI answers again when they finish. */
  backgroundTasks: CliBackgroundTask[];
}

/** `eventData` of a `compacted` stream event. Counts the CLI did not report are absent. */
export interface ChatCompactedEventData {
  trigger?: 'manual' | 'auto' | string;
  preTokens?: number;
  postTokens?: number;
}

/** A background task of an external CLI agent (a command it started with `run_in_background`, say). */
export interface CliBackgroundTask {
  id: string;
  description?: string | null;
  /** The CLI's own kind (`local_bash`, `local_agent`, ...), passed through. */
  kind?: string | null;
}

/**
 * Plan-mode todo item as carried by a stream event (maps to backend `TodoItemDto`).
 * The stream serializer writes enums as numbers: `status` is 0 Pending, 1 InProgress, 2 Completed, 3 Skipped.
 */
export interface StreamTodoItemDto {
  content: string;
  status: number;
  order: number;
}

/**
 * Chat stream event - SSE delta model (each event contains incremental content, not cumulative).
 * Maps to backend StreamEvent class.
 */
export interface ChatStreamEvent {
  /** Incremental text (non-cumulative) */
  delta?: string | null;
  /** Reasoning incremental text (e.g., DeepSeek-R1 thinking process) */
  reasoningDelta?: string | null;
  /** Finish reason (stop, error, guardrail_rejected, etc.) */
  finishReason?: string | null;
  /** Model used */
  model?: string | null;
  /** Thread ID */
  threadId?: string | null;
  /** Token usage (only in final event) */
  usage?: TokenUsageDto | null;
  /** Whether this is the terminal event */
  isDone?: boolean;
  /** Whether this is an error event */
  isError?: boolean;
  /** Error message */
  errorMessage?: string | null;
  /** Error code */
  errorCode?: string | null;
  /** Whether a tool call is in progress (for heartbeat/loading UI) */
  isToolCall?: boolean;
  /** Tool names being called */
  toolCallNames?: string[] | null;
  /** Tool call details */
  toolCalls?: ToolCallDetailDto[] | null;
  /** Agent name change (Handoff scenario) */
  agentName?: string | null;
  /** RAG citations (only when isDone=true) */
  citations?: CitationDto[] | null;
  /** Workflow phase */
  phase?: string | null;
  /** Workflow node type */
  nodeType?: string | null;
  /** Workflow node ID */
  nodeId?: string | null;
  /** Workflow node name */
  nodeName?: string | null;
  /** Worker agent name */
  workerName?: string | null;
  /** Review verdict */
  reviewVerdict?: string | null;
  /** Awaiting human approval */
  awaitingApproval?: boolean;
  /** Associated run ID */
  runId?: string | null;
  /** Rich component reference (set by an application's own streaming endpoint; the framework never emits one) */
  componentRef?: ComponentRefDto | null;
  /**
   * Structured event type. `clarification` carries `eventData.type` and `eventData.options` (the question
   * text is also in `delta`); `todos_updated` carries `todos`; the `sub_agent_*` events carry
   * `eventData.agent` plus `task`, `result_length`, `timeout_seconds` or `error`.
   */
  eventType?: ChatStreamEventType | string | null;
  /** Payload of a structured event (shape depends on `eventType`) */
  eventData?: Record<string, unknown> | null;
  /** Todo list snapshot (`todos_updated` events) */
  todos?: StreamTodoItemDto[] | null;
  /** Files the run produced */
  artifacts?: AgentArtifactDto[] | null;
  /** Persisted user message ID (populated on the terminal event when the turn is persisted; null when persistence was skipped). */
  userMessageId?: string | null;
  /** Persisted assistant message ID (populated on the terminal event when the turn is persisted). Clients use this for message-scoped APIs such as feedback submission. */
  assistantMessageId?: string | null;
  /**
   * Position of the event in its run (external CLI agents). Reattach with
   * `getRunStreamUrl(runId, sequence)` to continue after the last event seen.
   */
  sequence?: number | null;
  /**
   * With `errorCode` `AI_USAGE_LIMIT_REACHED` (the limit this deployment set for the user) or
   * `AI_CLI_USAGE_LIMIT` (the external CLI's own account): when the limit resets (ISO, UTC), if known.
   */
  usageLimitResetsAt?: string | null;
  /** With `errorCode` `AI_USAGE_LIMIT_REACHED`: which window is at its limit. */
  usageLimitWindow?: UsageLimitWindow | null;
  /** With `errorCode` `AI_TURN_INTERRUPTED`: why the turn was cut off, if known. */
  interruptionCause?: InterruptionCause | null;
}

/** Content part (polymorphic: text | image | document | file) */
export interface ContentPartDto {
  type: 'text' | 'image' | 'document' | 'file';
}

export interface TextContentPartDto extends ContentPartDto {
  type: 'text';
  text: string;
}

export interface ImageContentPartDto extends ContentPartDto {
  type: 'image';
  url?: string | null;
  base64Data?: string | null;
  mediaType?: string | null;
  fileName?: string | null;
}

/** A PDF sent inline (base64 or a `data:` URI). External CLI agents receive it as a document block. */
export interface DocumentContentPartDto extends ContentPartDto {
  type: 'document';
  base64Data: string;
  mediaType?: string | null;
  fileName?: string | null;
}

export interface FileContentPartDto extends ContentPartDto {
  type: 'file';
  fileId: string;
  fileName?: string | null;
}

// ============================================
// Thread Types
// ============================================

/** Agent thread */
export interface AgentThreadDto {
  id: string;
  agentId?: string | null;
  /** Resolved agent display name; null when the agent was deleted or the thread is agent-less. */
  agentName?: string | null;
  title?: string | null;
  /**
   * True while the server is generating an AI title: `title` is the fallback (the first words of
   * the first message) and will change. Read the thread again shortly to pick up the new title.
   */
  titlePending?: boolean;
  /**
   * Where the thread came from: a short value the application defines and writes when the thread
   * is created (for example `Email` or `Schedule`); null when none was declared. The framework
   * passes it through as is; a product maps it to an icon (`TChatApp`'s `threadIcon`).
   */
  origin?: string | null;
  messageCount: number;
  lastActivityTime: string;
  creationTime: string;
  /** When the thread was archived; null when it is not. */
  archivedTime?: string | null;
  /**
   * A turn of the thread is going on on the server: a run of an external agent that is queued or
   * working (one that only waits on its background tasks after answering does not count). Turns of a
   * built-in agent run on the request that started them and are not reported.
   */
  running?: boolean;
  /**
   * A turn of the thread is blocked waiting for its owner: an external agent's permission request,
   * question or plan still unanswered, or whatever the application declares (its own confirmation
   * cards). The list puts these threads first.
   */
  awaitingOwner?: boolean;
  /**
   * When the owner last sent a message in the thread (ISO, UTC); null when they never did, and the list
   * then uses `creationTime`. A turn the application starts on the owner's behalf counts; replies, turn
   * ends, renames and read marks do not. Each tier of the list is ordered by it (`ThreadListSort`).
   */
  lastUserMessageTime?: string | null;
  /**
   * A server-side turn wrote a reply after the owner last saw the thread (`threadApi.markRead`):
   * there is something the owner has not read.
   */
  unread?: boolean;
  /** Whether the thread shows in its owner's lists (see `ThreadListing`); omitted = `Listed`. */
  listing?: ThreadListing;
  /** Where the thread was forked from (`chatApi.forkThread`); null when it was not. A list marks forks from it. */
  forkedFrom?: ThreadForkOriginDto | null;
}

/** Where a thread was forked from. */
export interface ThreadForkOriginDto {
  /** The source thread. */
  threadId: string;
  /** The answer in the source thread the fork was taken at. */
  messageId: string;
  /** The source thread's title; only in a thread's detail, and null when the source is gone. */
  threadTitle?: string | null;
}

/** `POST chat/threads/{id}/rewind`: go back to before one of the user's own messages, without sending. */
export interface RewindThreadRequestDto {
  messageId: string;
}

/** An attachment of a message taken out by a rewind, its content inline (the stored copy went with the message). */
export interface RewoundAttachmentDto {
  fileName?: string | null;
  mediaType: string;
  /** Base64. */
  data: string;
}

/** What a rewind took out: the message (for the composer) and the external runs the cut dropped. */
export interface RewindThreadResultDto {
  threadId: string;
  /** The message gone back to (no longer in the thread). */
  messageId: string;
  text: string;
  attachments: RewoundAttachmentDto[];
  /** Its stored per-turn metadata; null when it had none. */
  metadata?: Record<string, unknown> | null;
  /** The external CLI runs the cut dropped, in turn order: the first is the one the message started. */
  droppedRunIds: string[];
}

/** `POST chat/threads/{id}/fork`: branch a new conversation from an answer that ended a completed turn. */
export interface ForkThreadRequestDto {
  throughMessageId: string;
}

/** A fork's outcome. */
export interface ForkThreadResultDto {
  /** The new thread. */
  threadId: string;
  sourceThreadId: string;
  sourceMessageId: string;
  /** The external CLI run that wrote the answer forked from; null when that turn was not an external run. */
  sourceRunId?: string | null;
}

/** Create thread request */
export interface CreateAgentThreadDto {
  agentId?: string | null;
  title?: string | null;
  /** See `AgentThreadDto.origin`. A letter, then letters, digits, `_ . : -` (at most 64). */
  origin?: string | null;
}

/** Thread list query */
export interface ThreadListQueryDto extends PagedQueryDto {
  agentId?: string | null;
  /** Only threads of these agents (agent-less threads never match); omitted or empty = no filter. ANDed with `agentId`. */
  agentIds?: string[] | null;
  keyword?: string | null;
  /** The owner's last message (creation when none) at or after (ISO). */
  startTime?: string | null;
  /** The owner's last message (creation when none) at or before (ISO). */
  endTime?: string | null;
  /** Archive filter; omitted = `All`. */
  status?: ThreadListStatus;
  /** Order inside each tier; omitted = `LastUserMessage`. */
  sort?: ThreadListSort;
}

/** Which of the current user's threads need them (`threadApi.getAttention`). */
export interface ThreadAttentionQueryDto {
  /** Only threads of these agents, as `ThreadListQueryDto.agentIds`; omitted or empty = no filter. */
  agentIds?: string[] | null;
}

/**
 * The current user's threads awaiting them, with a turn going on on the server, and with a reply they
 * have not seen: the same rule as `AgentThreadDto.awaitingOwner` / `running` / `unread`, counted over
 * all their threads.
 */
export interface ThreadAttentionDto {
  awaitingOwnerCount: number;
  runningCount: number;
  unreadCount: number;
  /** The threads awaiting the user, in list order (at most 200; the count is exact beyond it). */
  awaitingOwnerThreadIds: string[];
  /** The running threads, in list order (at most 200; the count is exact beyond it). */
  runningThreadIds: string[];
  /** The unread threads, most recent reply first (at most 200; the count is exact beyond it). */
  unreadThreadIds: string[];
}

/**
 * Where `threadApi.search` looks: the conversation text (the user's messages, the replies, and identifiers
 * split into words), or that plus tool calls and their output.
 */
export enum ThreadSearchScope {
  Text = 'Text',
  All = 'All',
}

/** Full-text search over the current user's conversations (`threadApi.search`). */
export interface ThreadSearchQueryDto {
  /**
   * The search (1 to 200 characters). Plain words match any of them, best first; quotes, identifiers
   * (`parseConfig`, `parse_config.py`), paths, error words and `#123` make it literal (every part must match).
   * Two or more Chinese, Japanese or Korean characters match where they appear in the text.
   */
  query: string;
  /** Omitted = `Text`. */
  scope?: ThreadSearchScope;
  /** Page size, 1 to 50; omitted = 20. */
  limit?: number;
  /** `nextCursor` of the previous page; omitted for the first page. */
  cursor?: string | null;
  /** Only threads of these agents; omitted or empty = no filter. */
  agentIds?: string[] | null;
  /** Archive filter; omitted = `All`. */
  status?: ThreadListStatus;
  /** Search exactly as typed: no spelling correction (the "search for the original instead" link). */
  exact?: boolean;
}

/** A character range of `ThreadSearchHitDto.snippet` to highlight. */
export interface ThreadSearchHighlightDto {
  start: number;
  length: number;
}

/** One conversation found by `threadApi.search`, with its best matching message. */
export interface ThreadSearchHitDto {
  threadId: string;
  title?: string | null;
  agentId?: string | null;
  origin?: string | null;
  lastActivityTime: string;
  lastUserMessageTime?: string | null;
  archivedTime?: string | null;
  /** The best matching message; null when only the title matched. */
  messageId?: string | null;
  /** That message's `order`, to page the transcript back to it. */
  messageOrder?: number | null;
  /** `user`, `assistant` or `tool`; null when only the title matched. */
  role?: string | null;
  /** Text around the best match (the title when only it matched). */
  snippet: string;
  highlights: ThreadSearchHighlightDto[];
  /** Messages of the conversation that match (of those ranked). */
  matchCount: number;
  titleMatched: boolean;
  score: number;
}

/** The spelling a search was run with instead of the one typed ("Showing results for X"). */
export interface ThreadSearchCorrectionDto {
  original: string;
  corrected: string;
  terms: { from: string; to: string }[];
}

/** A page of `threadApi.search`: best first, then most recent. */
export interface ThreadSearchResultDto {
  items: ThreadSearchHitDto[];
  /** Pass as `cursor` for the next page; null on the last page. */
  nextCursor?: string | null;
  /** Set when nothing matched as typed and a corrected spelling did; the items are for the correction. */
  correction?: ThreadSearchCorrectionDto | null;
  /** The query was read literally (every part must match). */
  literal: boolean;
  /** The query had more terms than are searched; the extra ones were dropped. */
  truncated: boolean;
}

/** A message of one conversation that contains the text searched for (`chatApi.findInThread`). */
export interface ThreadFindHitDto {
  messageId: string;
  /** The message's `order` in the thread. */
  order: number;
  /** Occurrences in the message (case-insensitive). */
  count: number;
}

/** Where a text occurs in one conversation's stored messages, oldest message first. */
export interface ThreadFindResultDto {
  /** Occurrences over all hits. */
  total: number;
  /** False when the thread has more matching messages than the server searches; the hits are the oldest ones. */
  complete: boolean;
  hits: ThreadFindHitDto[];
}

/** Update thread title request */
export interface UpdateThreadTitleDto {
  title: string;
}

/** Thread detail with messages */
export interface AgentThreadDetailDto {
  id: string;
  agentId?: string | null;
  agentName?: string | null;
  title?: string | null;
  /** See `AgentThreadDto.titlePending`. */
  titlePending?: boolean;
  /** See `AgentThreadDto.origin`. */
  origin?: string | null;
  metadata?: string | null;
  messageCount: number;
  lastActivityTime: string;
  creationTime: string;
  /** When the thread was archived; null when it is not. */
  archivedTime?: string | null;
  /** See `AgentThreadDto.running`. */
  running?: boolean;
  /** See `AgentThreadDto.awaitingOwner`. */
  awaitingOwner?: boolean;
  /** See `AgentThreadDto.lastUserMessageTime`. */
  lastUserMessageTime?: string | null;
  /** See `AgentThreadDto.unread`. */
  unread?: boolean;
  /** See `AgentThreadDto.forkedFrom`; here with the source thread's title. */
  forkedFrom?: ThreadForkOriginDto | null;
  /** See `AgentThreadDto.listing`. */
  listing?: ThreadListing;
  messages: ThreadMessageDto[];
}

/** Thread message */
export interface ThreadMessageDto {
  id: string;
  role: string;
  content: string;
  toolCalls?: string | null;
  usage?: string | null;
  order: number;
  creationTime: string;
  componentRefs?: string | null;
  feedbackRating?: boolean | null;
  feedbackTags?: string | null;
  feedbackComment?: string | null;
  feedbackTime?: string | null;
  /**
   * How the reply ended when it did not simply complete: `stopped`, `failed`, `usage_limit`, `compacted` (the turn
   * only compacted the conversation, `/compact`; the reply has no text), or `interrupted` (cut off by a service restart
   * or the CLI process exiting; see `interruptionCause`, continued with `continueRun`). On a user message only
   * `continuation`: the platform's prompt of a turn that continues an interrupted one, not something the user wrote.
   */
  status?: string | null;
  /** With status `usage_limit`: when the external CLI's account limit resets (ISO, UTC), if known. */
  usageLimitResetsAt?: string | null;
  /** On a reply of an external run: the run that wrote it. */
  runId?: string | null;
  /** With status `interrupted`: why the turn was cut off, if recorded. */
  interruptionCause?: InterruptionCause | null;
  /** With status `interrupted`: what is known about it (the host's reason, an exit code; English). */
  interruptionDetail?: string | null;
  /** With status `interrupted`: when it was continued (ISO, UTC); absent while it has not been. Continued once at most. */
  continuedAt?: string | null;
  /**
   * On a reply: when the turn (the part of it this message holds) started working (ISO, UTC), as the writer of the
   * reply saw it. Absent when not known (built-in engine replies, older replies): show no duration then.
   */
  turnStartTime?: string | null;
  /** On a reply: when that part of the turn ended (ISO, UTC); written with `turnStartTime`. */
  turnEndTime?: string | null;
  /** On a user message: the per-turn metadata the client sent with it. */
  metadata?: Record<string, unknown> | null;
  /** Files shown on the message (uploads on a user message, tool images on a reply). No bytes. */
  attachments?: AttachmentDto[] | null;
  /** On a reply: the conversation moved to another external CLI at this turn (the `handoff` stream event, stored). */
  handoff?: CliHandoff | null;
  /**
   * Quiet lines shown before the message, left by the application (the `notice` stream event, stored with the answer,
   * or added on the server to an existing message). Not part of what the model sees.
   */
  notices?: ThreadMessageNotice[] | null;
}

/** A quiet line shown before a thread message (`ThreadMessageDto.notices`). */
export interface ThreadMessageNotice {
  /** The line, shown as is. */
  text: string;
  /** The application's own kind (`sign_in_switched` for the framework's account switch); not interpreted. */
  kind?: string | null;
  /** When it happened (ISO, UTC). */
  at?: string | null;
}

/** `eventData` of a `notice` stream event. */
export interface ChatNoticeEventData {
  /** The line, shown as is. */
  text: string;
}

/** Where a stored attachment came from. */
export type AttachmentOrigin = 'Upload' | 'ToolResult';

/**
 * A stored chat attachment (no bytes). Read its content with
 * `useThreadApi(http).getAttachment(threadId, id)`; only the thread's owner can.
 */
export interface AttachmentDto {
  id: string;
  origin: AttachmentOrigin;
  mediaType: string;
  fileName?: string | null;
  size: number;
  /** The tool call a tool image came from. */
  toolCallId?: string | null;
}

/** One page of a thread's messages, oldest first (`GET threads/{id}/messages`). */
export interface ThreadMessagePageDto {
  messages: ThreadMessageDto[];
  /** Older messages remain before this page. */
  hasMore: boolean;
}

/** Query for a page of thread messages: the `limit` newest before `beforeOrder` (exclusive). */
export interface ThreadMessagePageQuery {
  beforeOrder?: number | null;
  /** 1-200, default 50. */
  limit?: number;
}

/** A run of an external CLI agent on a thread, as the chat endpoints report it. */
/**
 * Why a turn was interrupted: the service stopped or restarted while it ran (a deploy), or the CLI process exited in the
 * middle of it.
 */
export type InterruptionCause = 'service_restart' | 'process_exited';

/** The body of `POST chat/runs/{runId}/continue`: the continuing turn's model and effort (as for any turn). */
export interface ContinueRunRequestDto {
  model?: string | null;
  effort?: string | null;
}

/** The turn that continues an interrupted one: follow `runId` like any run. */
export interface ContinuedRunDto {
  runId: string;
  threadId: string;
  /** The platform's prompt, stored as a user message with status `continuation`. */
  userMessageId?: string | null;
}

export interface ChatRunDto {
  runId: string;
  threadId?: string | null;
  /** The user message the run answers. */
  userMessageId?: string | null;
  /** `Queued`, `Dispatched`, `Running`, or a terminal status. */
  status: string;
  creationTime: string;
}

/**
 * A request a run still waits on (`GET chat/threads/{threadId}/permissions`, `GET chat/runs/{runId}/permissions`):
 * a permission, the agent's questions, or its plan. The fields are those of the `permission_request` stream event's
 * `eventData`, plus `runId` and `createdAt`. Answer with `answerRunPermission(runId, requestId, ...)`.
 */
export interface ChatPermissionRequestDto {
  runId: string;
  requestId: string;
  /** One of `CliInteractionKind` (`permission` / `question` / `plan`); a kind the client does not know is a permission. */
  kind: string;
  /** `Pending`. */
  status: string;
  tool?: string | null;
  toolCallId?: string | null;
  input?: Record<string, unknown> | null;
  /** The agent's description of the action. */
  description?: string | null;
  title?: string | null;
  reason?: string | null;
  blockedPath?: string | null;
  questions?: CliQuestion[] | null;
  plan?: string | null;
  planSource?: string | null;
  options: CliPermissionOption[];
  /**
   * Whether a refusal's words reach the agent with the refusal. When false, send them as the next message instead.
   * Absent (older requests) counts as true.
   */
  acceptsMessage?: boolean | null;
  expiresAt?: string | null;
  createdAt?: string | null;
}

/**
 * Where a queued message stands (backend `QueuedMessageState`): `Queued` waits (to be handed to the running agent, or
 * for the thread's turn to end; it goes at once when none runs); `Delivering` is going out as the next turn right now;
 * `Held` goes only when the user sends it now (the turn it waited for was stopped, its turn was refused, its sending
 * was interrupted, or the agent did not take it); `HandedOver` was written to the running agent, which takes it in
 * between two of its steps; `Delivered` was taken in: it is a user message of the thread (`threadMessageId`); `Sent`
 * went out (as a turn, or taken in by a turn that has ended). `Sent` is never listed: only `getQueuedMessage` answers
 * it, for a while after (`AI:Chat:Queue:SentRetention`).
 */
export type QueuedMessageState = 'Queued' | 'Delivering' | 'Held' | 'HandedOver' | 'Delivered' | 'Sent';

/**
 * How a queued message goes while a turn runs (backend `QueuedMessageDelivery`): `IntoTurn` is handed to the running
 * agent when that turn can take it (the default); `AfterTurn` waits for the turn to end and goes with the others as
 * the next turn. With no turn running both go at once.
 */
export type QueuedMessageDelivery = 'IntoTurn' | 'AfterTurn';

/**
 * A message queued in a thread while its turn runs (`GET chat/threads/{threadId}/queue`). It waits on the server: an
 * agent whose turn can take messages while it works (claude over stream-json) gets it at once and takes it in between
 * two steps; otherwise it goes out with the others as one turn when that turn ends. Once it went as a turn of its own,
 * it is a user message of the thread and no longer in the queue.
 */
export interface QueuedMessageDto {
  id: string;
  threadId: string;
  text: string;
  state: QueuedMessageState;
  /** How it goes while a turn runs; changeable while `Queued` or `Held` (`setQueuedMessageDelivery`). */
  delivery: QueuedMessageDelivery;
  /** It goes next, by itself, ahead of the others. */
  sendNow: boolean;
  /**
   * Why it is held: its turn was refused, its sending was interrupted, the agent did not take it in, the turn it
   * waited for (or was handed to) was stopped (`failureCode` `AI_QUEUED_TURN_STOPPED`), or that turn failed or was
   * interrupted (`AI_QUEUED_TURN_FAILED`). Null when it is not held.
   */
  failure?: string | null;
  /** The error code of `failure` (one of `AiChatErrorCodes`), for a localized message. */
  failureCode?: string | null;
  /** The model chosen for it; null for the thread's default. */
  model?: string | null;
  /** The reasoning effort chosen for it; null for none. */
  effort?: string | null;
  /** The per-turn metadata it goes with. */
  metadata?: Record<string, unknown> | null;
  /** The run it waits for; null when none was running when it was queued. */
  afterRunId?: string | null;
  queuedTime: string;
  /** Its attachments; their content is at `GET threads/{threadId}/attachments/{id}`. */
  attachments?: AttachmentDto[];
  /** The run it was handed to (`HandedOver`, `Delivered`). */
  handedToRunId?: string | null;
  /**
   * The thread's user message it became: once the agent took it in (`Delivered`), or the user message of the turn it
   * went out as (`Sent`; with others, that turn's one message; null when the server could not tell).
   */
  threadMessageId?: string | null;
  /** The client's own id for it (`QueueMessageRequestDto.clientMessageId`). */
  clientMessageId?: string | null;
  /**
   * Sending it now stops the turn that is running: that turn cannot take a message while it works, or this message
   * carries files the agent opens with its tools. False when nothing runs, or when it goes to the running agent
   * without stopping anything. Word the button by it ("Send now" vs. "Stop and send").
   */
  sendNowStopsTurn?: boolean;
}

/** A message to queue (`POST chat/threads/{threadId}/queue`): what the composer would have sent. */
export interface QueueMessageRequestDto {
  /** The words; may be empty when `content` carries attachments. */
  text: string;
  /**
   * Attachments, as on `ChatRequestDto.content` (image and document parts with inline data): the same rules as a chat
   * message's (types, sizes, `MaxCount`; a file that is not an image or a PDF only where the backend takes files).
   */
  content?: ContentPartDto[] | null;
  /** The model chosen in the composer; checked against the user's allowed models when it goes. */
  model?: string | null;
  /**
   * The reasoning effort chosen in the composer; checked against the model's efforts when it goes. One that differs
   * from the running turn's is not handed to that turn: it waits and goes as a turn of its own.
   */
  effort?: string | null;
  /** Same limits as `ChatRequestDto.metadata`. */
  metadata?: Record<string, unknown> | null;
  /** How it goes while a turn runs; null / absent for `IntoTurn`. */
  delivery?: QueuedMessageDelivery | null;
  /**
   * The client's own id for it. A thread queues one message per id: queueing again with an id it already has answers
   * the message queued the first time (as it is now, perhaps already `Sent`), so a request that broke off can be sent again.
   */
  clientMessageId?: string | null;
}

/**
 * Where a message sent or queued with a client id got to (`GET chat/messages/by-client-id/{id}`, and the
 * `errorDetails` of 409 `AI_DUPLICATE_CLIENT_MESSAGE`).
 */
export interface ClientMessageDto {
  clientMessageId: string;
  threadId: string;
  /** The conversation's user message it is; null while it waits in the queue (and in a 409 from a lost race). */
  messageId?: string | null;
  /** The run answering it right now (an external agent's turn): reattach to it. */
  runId?: string | null;
  /** The queued message it is, when it was queued. */
  queued?: QueuedMessageDto | null;
}

/** `eventData` of a `permission_request` stream event: a pending request as it appears (no `runId` / `createdAt`). */
export type ChatPermissionRequestEventData = Omit<ChatPermissionRequestDto, 'runId' | 'createdAt'>;

/** `eventData` of a `permission_resolved` stream event. */
export interface ChatPermissionResolvedEventData {
  requestId: string;
  kind?: string;
  /** `Allowed`, `Denied`, `TimedOut` or `Cancelled`. */
  status: string;
  optionId?: string | null;
  answeredBy?: string | null;
  answers?: Record<string, string[]> | null;
  /** The chosen option as the request named it. */
  optionLabel?: string | null;
  /** What the user told the agent with a refusal. */
  feedback?: string | null;
  /** The device or client the answer came from. */
  resolvedOn?: string | null;
  /** When it was resolved (UTC ISO). */
  resolvedAt?: string | null;
}

/** Thread export data */
export interface ThreadExportDto {
  id: string;
  agentId?: string | null;
  agentName?: string | null;
  title?: string | null;
  /** See `AgentThreadDto.origin`. */
  origin?: string | null;
  metadata?: string | null;
  messageCount: number;
  lastActivityTime: string;
  creationTime: string;
  exportedAt: string;
  messages: ThreadMessageDto[];
}

// ============================================
// Message Feedback Types
// ============================================

/** Message feedback submission */
export interface MessageFeedbackDto {
  rating: boolean;
  tags?: string[] | null;
  comment?: string | null;
}

/** Agent feedback statistics */
export interface AgentFeedbackStatsDto {
  agentId: string;
  agentName: string;
  totalRated: number;
  positiveCount: number;
  negativeCount: number;
  positiveRate: number;
  tagDistribution: Record<string, number>;
}

// ============================================
// Agent Run Types
// ============================================

/** Agent run record */
export interface AgentRunDto {
  id: string;
  agentId?: string | null;
  threadId?: string | null;
  workflowDefinitionId?: string | null;
  workflowExecutionId?: string | null;
  status: AgentRunStatus;
  executionMode: AgentExecutionMode;
  inputSummary: string;
  outputSummary?: string | null;
  totalInputTokens: number;
  totalOutputTokens: number;
  durationMs: number;
  error?: string | null;
  creationTime: string;
  lastModificationTime?: string | null;
}

/** Agent run node */
export interface AgentRunNodeDto {
  id: string;
  runId: string;
  nodeType: string;
  nodeName: string;
  agentId?: string | null;
  status: AgentRunNodeStatus;
  inputSummary?: string | null;
  output?: string | null;
  inputTokens: number;
  outputTokens: number;
  durationMs: number;
  error?: string | null;
  retryCount: number;
  orderIndex: number;
  creationTime: string;
}

/** Agent run trace */
export interface AgentRunTraceDto {
  id: string;
  runId: string;
  nodeId?: string | null;
  eventType: string;
  eventData?: string | null;
  durationMs: number;
  creationTime: string;
}

/** Agent run query */
export interface AgentRunQueryDto extends PagedQueryDto {
  agentId?: string | null;
  workflowDefinitionId?: string | null;
  status?: AgentRunStatus | null;
  executionMode?: AgentExecutionMode | null;
  startTime?: string | null;
  endTime?: string | null;
}

/** Agent run statistics */
export interface AgentRunStatsDto {
  totalRuns: number;
  pendingRuns: number;
  runningRuns: number;
  awaitingApprovalRuns: number;
  completedRuns: number;
  failedRuns: number;
  cancelledRuns: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  averageDurationMs: number;
  successRate: number;
  timestamp: string;
}

/** Approve run request */
export interface ApproveRunDto {
  comment?: string | null;
}

/** Reject run request */
export interface RejectRunDto {
  comment?: string | null;
}

// ============================================
// Usage Limits & Model Selection Types
// ============================================

/** One overridable limit: inherit, unlimited, or an amount in USD. */
export interface UsageLimitSettingDto {
  mode: UsageLimitMode;
  /** USD; only meaningful with `Limited`. */
  amountUsd?: number | null;
}

/** A saved policy (the tenant's defaults, or one user's own settings). Unset items follow the level below. */
export interface UsagePolicyDto {
  sessionLimit: UsageLimitSettingDto;
  weeklyLimit: UsageLimitSettingDto;
  /** Allowed model ids; null = follow the level below. */
  allowedModels?: string[] | null;
  /** Default model id; null = follow the level below. */
  defaultModel?: string | null;
  /** Reasoning efforts per model id; a model left out follows the level below. */
  modelEfforts?: Record<string, ChatModelEffortsDto> | null;
  note?: string | null;
  lastModificationTime?: string | null;
}

/** Save a policy. `allowedModels` may not be an empty list (leave it null to follow the level below). */
export interface SaveUsagePolicyDto {
  sessionLimit: UsageLimitSettingDto;
  weeklyLimit: UsageLimitSettingDto;
  allowedModels?: string[] | null;
  defaultModel?: string | null;
  /**
   * Reasoning efforts per model id (models of the model list); a model left out follows the level below. An empty
   * `efforts` list turns the choice off for that model.
   */
  modelEfforts?: Record<string, ChatModelEffortsDto> | null;
  note?: string | null;
}

/** The reasoning efforts an administrator set for one model. */
export interface ChatModelEffortsDto {
  /** Runtime-native values, in display order; empty = no effort choice for this model. */
  efforts: string[];
  /** One of `efforts`; null = nothing preselected. */
  defaultEffort?: string | null;
}

/** A model of the model list (`AI:Chat:Models`). */
export interface ChatModelDto {
  id: string;
  displayName: string;
  /** Provider the model runs on; null = any agent. */
  provider?: string | null;
  description?: string | null;
  /**
   * The reasoning efforts this model offers (runtime-native values such as Claude Code's `low` ... `max`, in display
   * order); empty = no effort choice. From the policy, else the model list, else what the agent's CLI runtime reported.
   */
  efforts?: string[];
  /** One of `efforts`, preselected; null = nothing preselected (the turn then carries no effort). */
  defaultEffort?: string | null;
}

/** The models the current user may pick for an agent. More than one: the chat shows a picker. */
export interface ChatModelsDto {
  models: ChatModelDto[];
  defaultModel?: string | null;
}

/** The policy in force after every level was applied. */
export interface EffectiveUsagePolicyDto {
  /** USD; null = no limit. */
  sessionLimitUsd?: number | null;
  /** USD; null = no limit. */
  weeklyLimitUsd?: number | null;
  allowedModels: ChatModelDto[];
  defaultModel?: string | null;
}

/** The configuration level (`AI:UsageLimits`): what an unset default follows. */
export interface UsageLimitConfigurationDto {
  sessionLimitUsd?: number | null;
  weeklyLimitUsd?: number | null;
  /** Empty = every model of the model list. */
  allowedModels: string[];
  defaultModel?: string | null;
  sessionWindowMinutes: number;
  weeklyWindowMinutes: number;
  /** 0-1 */
  warningThreshold: number;
}

/** Everyone's defaults (admin). */
export interface UsageLimitDefaultsDto {
  policy: UsagePolicyDto;
  configuration: UsageLimitConfigurationDto;
  effective: EffectiveUsagePolicyDto;
  catalog: ChatModelDto[];
}

/** One window's usage as an administrator sees it (amounts included). */
export interface UsageWindowStatusDto {
  window: UsageLimitWindow;
  durationMinutes: number;
  /** USD; null = no limit. */
  limitUsd?: number | null;
  usedUsd: number;
  /** 0-100 (above 100 when a turn overshot); null = no limit. */
  usedPercent?: number | null;
  startedAt?: string | null;
  /** UTC; null = the window has not started. */
  resetsAt?: string | null;
  exceeded: boolean;
  warningReached: boolean;
}

/** One user's usage, all windows (admin). */
export interface UsageLimitStatusDto {
  windows: UsageWindowStatusDto[];
  /** 0-1 */
  warningThreshold: number;
  checkedAt: string;
  lastUsedAt?: string | null;
}

/** One user's settings, what they resolve to, and current usage (admin). */
export interface UserUsageLimitsDto {
  userId: string;
  hasCustomPolicy: boolean;
  policy: UsagePolicyDto;
  /** Everyone's defaults: what this user's unset items resolve to. */
  defaults: EffectiveUsagePolicyDto;
  effective: EffectiveUsagePolicyDto;
  catalog: ChatModelDto[];
  usage: UsageLimitStatusDto;
}

/** One window of the current user's own usage: percentages and reset times, no amounts. */
export interface MyUsageWindowDto {
  window: UsageLimitWindow;
  /** False = no limit on this window (and no percentage). */
  limited: boolean;
  /** Length of the window in minutes (`AI:UsageLimits`), for wording such as "5 hours". */
  durationMinutes: number;
  usedPercent?: number | null;
  startedAt?: string | null;
  /** UTC; null = not started (the 5-hour window starts with the next message). */
  resetsAt?: string | null;
  /** Sending is refused until `resetsAt`. */
  exceeded: boolean;
  warningReached: boolean;
}

/** The current user's own usage (`GET usage-limits/me`). */
export interface MyUsageLimitsDto {
  windows: MyUsageWindowDto[];
  /** 0-1 */
  warningThreshold: number;
  /** When it was read (UTC): the "last updated" line. */
  checkedAt: string;
}

/** The `errorDetails` of an `AI_USAGE_LIMIT_REACHED` refusal. */
export interface UsageLimitDenialDto {
  window: UsageLimitWindow;
  /** UTC; null when the limit is zero (it does not reset on its own). */
  resetsAt?: string | null;
}

/** Admin list of metered users. */
export interface UsageMeterQueryDto extends PagedQueryDto {
  userId?: string | null;
}

/** One row of the admin list: a user who used AI and their windows. */
export interface UserUsageSummaryDto {
  userId: string;
  hasCustomPolicy: boolean;
  windows: UsageWindowStatusDto[];
  lastUsedAt?: string | null;
}

/**
 * Budget check status (USD cost budget). Serialized as the PascalCase member
 * name by the backend's global JsonStringEnumConverter.
 *
 * `Indeterminate`: the budget is enabled but nothing in the period recorded a
 * cost (cost tracking off, or no model rate configured), so the aggregated
 * 0 USD means "cannot be measured", not "nothing was spent". Render it as a
 * warning, never as a green "within budget".
 */
export type BudgetStatus = 'WithinBudget' | 'WarningThreshold' | 'BudgetExceeded' | 'Indeterminate';

/** Per-agent USD spend breakdown inside a budget summary. */
export interface AgentSpendDto {
  agentId?: string | null;
  agentName: string;
  spendUsd: number;
  /** Per-agent budget cap when `PerAgentBudgets` is configured. */
  agentBudgetLimitUsd?: number | null;
  requestCount: number;
}

/** USD cost budget summary for a tenant/time-range (advisory, UsageLog-aggregated). */
export interface BudgetSummaryDto {
  periodStart: string;
  periodEnd: string;
  currentSpendUsd: number;
  budgetLimitUsd: number;
  /** Usage ratio 0-1. */
  usagePercentage: number;
  status: BudgetStatus;
  byAgent: AgentSpendDto[];
}

// ============================================
// Usage Analytics Types
// ============================================

/** Usage summary */
export interface UsageSummaryDto {
  totalRequests: number;
  successfulRequests: number;
  failedRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  averageDurationMs: number;
  successRate: number;
  totalEstimatedCostUsd: number;
}

/** Usage summary query */
export interface UsageSummaryQueryDto {
  startTime: string;
  endTime: string;
  provider?: string | null;
  model?: string | null;
  agentId?: string | null;
  /** Only rows metered this way (null = all) */
  meteringSource?: UsageMeteringSource | null;
}

/** Usage log record */
export interface UsageLogDto {
  id: string;
  /** User the usage is metered to (null = not any user's) */
  userId?: string | null;
  agentId?: string | null;
  threadId?: string | null;
  /** Run that produced the row: a CLI run id or an agent run id */
  runId?: string | null;
  provider: string;
  model: string;
  operationType: string;
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  durationMs: number;
  isSuccess: boolean;
  errorMessage?: string | null;
  creationTime: string;
  /** Who metered and paid for this row; only `Platform` rows carry a cost */
  meteringSource: UsageMeteringSource;
  estimatedCostUsd?: number | null;
  cachedInputTokens: number;
  cacheCreationTokens: number;
}

/** Usage log query */
export interface UsageLogQueryDto extends PagedQueryDto {
  startTime?: string | null;
  endTime?: string | null;
  provider?: string | null;
  model?: string | null;
  operationType?: string | null;
  isSuccess?: boolean | null;
  agentId?: string | null;
  /** Rows metered to this user */
  userId?: string | null;
  /** Rows written for this run */
  runId?: string | null;
  /** Only rows metered this way (null = all) */
  meteringSource?: UsageMeteringSource | null;
}

/** Usage by provider */
export interface ProviderUsageDto {
  provider: string;
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  averageDurationMs: number;
  totalEstimatedCostUsd: number;
}

/** Usage by model */
export interface ModelUsageDto {
  provider: string;
  model: string;
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  averageDurationMs: number;
  totalEstimatedCostUsd: number;
}

/** Usage trend data point */
export interface UsageTrendPointDto {
  period: string;
  periodStart: string;
  totalRequests: number;
  successfulRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  averageDurationMs: number;
  totalEstimatedCostUsd: number;
}

/** Usage trend query */
export interface UsageTrendQueryDto {
  startTime: string;
  endTime: string;
  granularity?: UsageGranularity;
  provider?: string | null;
  model?: string | null;
  agentId?: string | null;
  /** Only rows metered this way (null = all) */
  meteringSource?: UsageMeteringSource | null;
}

/**
 * Optional narrowing for the usage breakdown endpoints (`by-agent`). Matches the
 * filters the summary and trend queries carry, so a dashboard that filters by
 * provider, model or agent draws every panel from the same rows.
 */
export interface UsageBreakdownFilters {
  provider?: string | null;
  model?: string | null;
  agentId?: string | null;
}

/** Usage by agent */
export interface AgentUsageDto {
  agentId: string;
  agentName: string;
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  averageDurationMs: number;
  successRate: number;
  totalEstimatedCostUsd: number;
}

/** Cost summary */
export interface CostSummaryDto {
  totalCostUsd: number;
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  averageCostPerRequest: number;
  byProvider: ProviderCostDto[];
  byModel: ModelCostDto[];
}

/** Cost by provider */
export interface ProviderCostDto {
  provider: string;
  totalCostUsd: number;
  totalRequests: number;
  costPercentage: number;
}

/** Cost by model */
export interface ModelCostDto {
  provider: string;
  model: string;
  totalCostUsd: number;
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  costPercentage: number;
}

// ============================================
// Provider Types
// ============================================

/** Provider default model info */
export interface ProviderDefaultModelDto {
  providerName: string;
  defaultModel?: string | null;
}

/**
 * Provider source - 'Database' (admin-entered entity, writable) or
 * 'Configuration' (appsettings AI:Providers, read-only: update/delete/testConnection return 400).
 */
export type ProviderSource = 'Database' | 'Configuration';

/** Provider dropdown option (enabled providers only) - for the Agent config Provider select. */
export interface ProviderOptionDto {
  id: string;
  name: string;
  providerType: string;
  defaultModel?: string | null;
  /** Source - 'Database' (entity) or 'Configuration' (appsettings AI:Providers). */
  source: ProviderSource;
}

/** Provider model list - live from /v1/models when available, else a static fallback. */
export interface ProviderModelsDto {
  models: string[];
  /** "live" = fetched from the provider's /v1/models; "fallback" = static curated list. */
  source: string;
}

/** Provider entity DTO - never exposes plaintext or ciphertext API key */
export interface ProviderDto {
  id: string;
  name: string;
  providerType: string;
  endpoint?: string | null;
  defaultModel?: string | null;
  /** Runtime tie-break when several rows share a name - NOT the list order. */
  priority: number;
  /** Display order (lower first), written by drag-to-reorder. */
  sortOrder: number;
  isEnabled: boolean;
  description?: string | null;
  hasApiKey: boolean;
  /** Visibility scope - System (shared across tenants) or Tenant (tenant-private). */
  scope: ResourceScope;
  /** Owning tenant - populated when scope=Tenant. */
  tenantId?: string | null;
  /**
   * Source - 'Database' (entity, writable) or 'Configuration' (appsettings
   * AI:Providers; synthetic stable id, pinned to the top of the list,
   * update/delete/testConnection rejected with 400, listModels works).
   */
  source: ProviderSource;
  /** Creation time - null for Configuration-sourced entries. */
  creationTime: string | null;
  lastModificationTime?: string | null;
}

/** Provider list paged query */
export interface ProviderQueryDto {
  pageIndex?: number;
  pageSize?: number;
  providerType?: string | null;
  isEnabled?: boolean | null;
  keyword?: string | null;
}

/** Provider create request */
export interface CreateProviderDto {
  name: string;
  providerType: string;
  endpoint?: string | null;
  apiKey?: string | null;
  defaultModel?: string | null;
  priority?: number;
  isEnabled?: boolean;
  description?: string | null;
  /** Optional explicit scope; when omitted the server infers (tenant context -> Tenant, else System). */
  scope?: ResourceScope | null;
}

/** Provider update request - apiKey: null = keep, '' = clear, non-empty = rotate */
export interface UpdateProviderDto {
  name?: string | null;
  providerType?: string | null;
  endpoint?: string | null;
  apiKey?: string | null;
  defaultModel?: string | null;
  priority?: number | null;
  isEnabled?: boolean | null;
  description?: string | null;
}

/** Provider connection test result */
export interface ProviderTestResultDto {
  success: boolean;
  message?: string | null;
  latencyMs: number;
}

// ============================================
// Evaluation Types
// ============================================

/** Evaluation run */
export interface EvaluationRunDto {
  id: string;
  agentId: string;
  caseCount: number;
  passedCount: number;
  averageScore: number;
  status: EvaluationRunStatus;
  duration: string;
  creationTime: string;
}

/** Evaluation run detail */
export interface EvaluationRunDetailDto extends EvaluationRunDto {
  resultsJson: string;
}

/** A single point in an agent's evaluation score trend. */
export interface EvaluationTrendPointDto {
  runId: string;
  /** ISO-8601 timestamp. */
  date: string;
  /** Average score (0-1). */
  score: number;
  /** Pass rate (0-1). */
  passRate: number;
}

/** Evaluation score trend across an agent's recent runs. */
export interface EvaluationTrendDto {
  agentId: string;
  points: EvaluationTrendPointDto[];
}

/** Aggregate evaluation stats for one agent version (used in A/B comparison). */
export interface VersionStatsDto {
  versionNumber: number;
  runCount: number;
  averageScore: number;
  averagePassRate: number;
  totalCases: number;
  totalPassed: number;
}

/** Side-by-side comparison of two agent versions' evaluation stats. */
export interface VersionComparisonDto {
  agentId: string;
  versionA: VersionStatsDto;
  versionB: VersionStatsDto;
  /** Score delta (B - A); positive means B scored higher. */
  scoreDelta: number;
  /** Winning version number (higher score), or null on a tie. */
  winner?: number | null;
}

/** Evaluation run query */
export interface EvaluationRunQueryDto extends PagedQueryDto {
  agentId?: string | null;
  status?: EvaluationRunStatus | null;
}

/** Evaluation case (input + optional expected output) */
export interface EvaluationCaseDto {
  input: string;
  expectedOutput?: string | null;
}

/** Create-and-run evaluation request */
export interface CreateEvaluationRunDto {
  agentId: string;
  versionNumber?: number | null;
  cases: EvaluationCaseDto[];
}

/** Batch evaluation target */
export interface BatchEvaluationTargetDto {
  agentId: string;
  versionNumber?: number | null;
}

/** Batch evaluation request */
export interface BatchEvaluationDto {
  targets: BatchEvaluationTargetDto[];
  cases: EvaluationCaseDto[];
}

/** A batch evaluation target that failed to evaluate */
export interface BatchEvaluationFailureDto {
  agentId: string;
  versionNumber?: number | null;
  /** Why the target failed */
  message: string;
}

/** Batch evaluation result */
export interface BatchEvaluationResultDto {
  /** Targets that were evaluated */
  results: EvaluationRunDetailDto[];
  /** Targets that failed; together with `results` they cover every requested target */
  failures: BatchEvaluationFailureDto[];
  totalDuration: string;
}

// ============================================
// Skill Types
// ============================================

/** Skill summary (for list display) */
export interface SkillSummaryDto {
  id: string;
  slug: string;
  scope: SkillScope;
  name: string;
  description?: string | null;
  whenToUse?: string | null;
  tags: string[];
  priority: number;
  version?: string | null;
  author?: string | null;
  enabled: boolean;
  source: SkillSource;
  /**
   * True when this row originates from a non-database source (file system /
   * plugin / managed / embedded / project). Admin UI hides Edit/Delete
   * buttons for read-only rows.
   */
  isReadOnly?: boolean;
  /**
   * Absolute path of the source SKILL.md (file-source rows only). Null for
   * database rows.
   */
  filePath?: string | null;
  /** Category the skill is filed under; null when uncategorised. */
  categoryId?: string | null;
  /** That category's display name, resolved server-side. */
  categoryName?: string | null;
  creationTime: string;
  lastModificationTime?: string | null;
}

/** Skill detail (full content and parameters) */
export interface SkillDetailDto extends SkillSummaryDto {
  content: string;
  parameters: SkillParameterDto[];
  allowedToolGroups?: string[] | null;
  requiredModel?: string | null;
  requiredProvider?: string | null;
  requirements?: SkillRequirementsDto | null;
  ownerUserId?: string | null;
}

/** Skill parameter definition */
export interface SkillParameterDto {
  name: string;
  description?: string | null;
  defaultValue?: string | null;
  required: boolean;
  allowedValues?: string[] | null;
}

/** Skill dependency requirements */
export interface SkillRequirementsDto {
  bins: string[];
  envs: string[];
  configs: string[];
  os: string[];
}

/** Create skill request */
export interface CreateSkillDto {
  slug: string;
  scope?: SkillScope;
  name: string;
  description?: string | null;
  content: string;
  whenToUse?: string | null;
  parameters?: SkillParameterDto[] | null;
  allowedToolGroups?: string[] | null;
  allowedTools?: string[] | null;
  deniedTools?: string[] | null;
  requiredModel?: string | null;
  requiredProvider?: string | null;
  requirements?: SkillRequirementsDto | null;
  tags?: string[] | null;
  priority?: number;
  version?: string | null;
  author?: string | null;
  enabled?: boolean;
}

/** Update skill request */
export interface UpdateSkillDto {
  name?: string | null;
  description?: string | null;
  content?: string | null;
  whenToUse?: string | null;
  parameters?: SkillParameterDto[] | null;
  allowedToolGroups?: string[] | null;
  allowedTools?: string[] | null;
  deniedTools?: string[] | null;
  requiredModel?: string | null;
  requiredProvider?: string | null;
  requirements?: SkillRequirementsDto | null;
  tags?: string[] | null;
  priority?: number | null;
  version?: string | null;
  author?: string | null;
  enabled?: boolean | null;
}

/** Skill activate request */
export interface SkillActivateDto {
  parameters?: Record<string, string> | null;
}

/** Skill activation result */
export interface SkillActivationResultDto {
  slug: string;
  name: string;
  renderedContent: string;
  allowedToolGroups?: string[] | null;
  requiredModel?: string | null;
  requiredProvider?: string | null;
  warnings: string[];
}

/** Skill paged query */
export interface SkillQueryDto extends PagedQueryDto {
  keyword?: string | null;
  scope?: SkillScope | null;
  enabled?: boolean | null;
  tag?: string | null;
  sortBy?: string | null;
  sortDesc?: boolean;
  /**
   * When true, file-system / plugin / managed / project / embedded skills
   * are merged into the paged result. File-source rows carry `isReadOnly=true`.
   */
  includeFileSource?: boolean;
}

/** Skill usage statistics */
export interface SkillUsageStatsDto {
  totalSkills: number;
  enabledSkills: number;
  disabledSkills: number;
  tenantScopeSkills: number;
  userScopeSkills: number;
  totalActivations: number;
}

/** Popular skill */
export interface PopularSkillDto {
  slug: string;
  name: string;
  scope: SkillScope;
  source: SkillSource;
  activationCount: number;
  lastActivatedAt?: string | null;
}

/** Skill export format */
export interface SkillExportDto {
  slug: string;
  name: string;
  description?: string | null;
  content: string;
  whenToUse?: string | null;
  parameters?: SkillParameterDto[] | null;
  allowedToolGroups?: string[] | null;
  allowedTools?: string[] | null;
  deniedTools?: string[] | null;
  requiredModel?: string | null;
  requiredProvider?: string | null;
  requirements?: SkillRequirementsDto | null;
  tags?: string[] | null;
  priority: number;
  version?: string | null;
  author?: string | null;
  enabled: boolean;
}

/** Skill import request */
export interface SkillImportRequestDto {
  skills: SkillExportDto[];
  targetScope?: SkillScope;
}

/** Skill import result */
export interface SkillImportResultDto {
  created: number;
  updated: number;
  skipped: number;
  errors: string[];
}

// ============================================
// Workflow Types
// ============================================

/** Workflow definition */
export interface WorkflowDefinitionDto {
  id: string;
  name: string;
  description?: string | null;
  steps: WorkflowStepDto[];
  executionMode: WorkflowExecutionMode;
  isEnabled: boolean;
  /** Graph configuration (conditional edges + loops); null when the workflow has none */
  configuration?: WorkflowGraphConfigurationDto | null;
  creationTime: string;
  lastModificationTime?: string | null;
}

/**
 * Workflow graph configuration: conditional edges and loops, persisted alongside the steps.
 * A router / conditional / review node's route only takes effect through a conditional edge
 * whose `fromNodeId` is that step; without one every dependent branch runs.
 */
export interface WorkflowGraphConfigurationDto {
  conditionalEdges?: WorkflowConditionalEdgeDto[] | null;
  /** Loops keyed by loop id */
  loops?: Record<string, WorkflowLoopDto> | null;
}

/** Conditional edge: route key (or matched output) -> target step id */
export interface WorkflowConditionalEdgeDto {
  fromNodeId: string;
  routes: Record<string, string>;
  defaultTarget?: string | null;
  /** OutputContains (default) | OutputEquals | JsonPath */
  conditionType?: string | null;
}

/** Loop: the listed steps re-run until the loop signals done, at most maxIterations times */
export interface WorkflowLoopDto {
  nodeIds: string[];
  maxIterations?: number;
}

/** Create workflow request */
export interface CreateWorkflowDefinitionDto {
  name: string;
  description?: string | null;
  steps: WorkflowStepDto[];
  executionMode?: WorkflowExecutionMode;
  isEnabled?: boolean;
  configuration?: WorkflowGraphConfigurationDto | null;
}

/** Update workflow request */
export interface UpdateWorkflowDefinitionDto {
  name?: string | null;
  description?: string | null;
  steps?: WorkflowStepDto[] | null;
  executionMode?: WorkflowExecutionMode | null;
  isEnabled?: boolean | null;
  /** Omit / null = leave untouched; an object with no edges and no loops clears the stored configuration */
  configuration?: WorkflowGraphConfigurationDto | null;
}

/** Workflow step */
export interface WorkflowStepDto {
  stepId?: string | null;
  agentId?: string | null;
  order: number;
  dependsOn?: string[] | null;
  condition?: string | null;
  provider?: string | null;
  model?: string | null;
  instructions?: string | null;
  maxRetries: number;
  retryDelaySeconds: number;
  timeoutSeconds?: number | null;
  requiresApproval: boolean;
  configuration?: Record<string, string> | null;
}

/** Workflow step result */
export interface WorkflowStepResultDto {
  stepId: string;
  output: string;
  skipped: boolean;
}

/** Run workflow request */
export interface RunWorkflowRequestDto {
  input: string;
  userId?: string | null;
}

/** Workflow execution result */
export interface WorkflowExecutionResultDto {
  executionId?: string | null;
  runId?: string | null;
  output: string;
  status: string;
  stepResults?: WorkflowStepResultDto[] | null;
}

/** Workflow execution status */
export interface WorkflowExecutionStatusDto {
  executionId: string;
  status: string;
  completedStepIds: string[];
  stepsAwaitingApproval: string[];
  createdAt: string;
  updatedAt: string;
}

/** Workflow definition query */
export interface WorkflowDefinitionQueryDto extends PagedQueryDto {
  keyword?: string | null;
  isEnabled?: boolean | null;
  executionMode?: WorkflowExecutionMode | null;
}

/** Workflow step approval request */
export interface WorkflowStepApprovalDto {
  feedback?: string | null;
}

/** Clone workflow request */
export interface CloneWorkflowRequestDto {
  newName?: string | null;
}

/** Workflow execution query (history) */
export interface WorkflowExecutionQueryDto extends PagedQueryDto {
  workflowDefinitionId?: string | null;
  status?: WorkflowExecutionStatus | null;
}

/** Workflow execution summary */
export interface WorkflowExecutionSummaryDto {
  id: string;
  executionId: string;
  workflowDefinitionId?: string | null;
  status: WorkflowExecutionStatus;
  completedStepCount: number;
  awaitingApprovalCount: number;
  startedAt?: string | null;
  durationMs?: number | null;
  creationTime: string;
  completedTime?: string | null;
  updatedTime: string;
  pendingSignalCount?: number;
  /** Why the execution is waiting; `cancel_requested` after a cancel was queued for a running execution */
  currentWaitReason?: string | null;
}

/** Workflow execution detail */
export interface WorkflowExecutionDetailDto extends WorkflowExecutionSummaryDto {
  initialInput: string;
  completedStepIds: string[];
  stepsAwaitingApproval: string[];
  stepOutputs: Record<string, string>;
}

/** Workflow statistics */
export interface WorkflowStatsDto {
  totalWorkflows: number;
  enabledWorkflows: number;
  disabledWorkflows: number;
  byExecutionMode: Record<string, number>;
  totalExecutions: number;
  runningExecutions: number;
  completedExecutions: number;
  failedExecutions: number;
}

/** Workflow validation result */
export interface WorkflowValidationResultDto {
  isValid: boolean;
  errors: string[];
  warnings: string[];
}

/** Workflow stream event */
export interface WorkflowStreamEventDto {
  executionId?: string | null;
  eventType: string;
  stepId?: string | null;
  status: string;
  output?: string | null;
  stepResults?: WorkflowStepResultDto[] | null;
  isDone: boolean;
  errorMessage?: string | null;
}

/**
 * Workflow definition version: a snapshot of the definition taken before each
 * update (and before each restore). `definition` is only populated by the
 * single-version read; the history list leaves it out.
 */
export interface WorkflowDefinitionVersionDto {
  id: string;
  workflowDefinitionId: string;
  versionNumber: number;
  changeDescription?: string | null;
  /** Full definition snapshot as a JSON string (name, description, steps, executionMode, isEnabled, configuration) */
  definition?: string | null;
  creationTime: string;
}

/** Restore a workflow to an earlier version */
export interface RestoreWorkflowVersionRequestDto {
  /** Note recorded on the snapshot of the current definition taken before the restore */
  changeDescription?: string | null;
}

/** Per-workflow execution statistics (duration analysis) */
export interface WorkflowExecutionStatsDto {
  workflowId: string;
  totalExecutions: number;
  avgDurationMs?: number | null;
  minDurationMs?: number | null;
  maxDurationMs?: number | null;
  p95DurationMs?: number | null;
  /** 0.0 to 1.0 */
  successRate: number;
}

/** Pending human-in-the-loop interrupt of a workflow execution */
export interface WorkflowInterruptDto {
  stepId: string;
  reason: string;
  /** Approval | HumanInput | ExternalEvent */
  type: string;
  /** Requested input fields: key to a free-form description of the expected value */
  requestedInput?: Record<string, unknown> | null;
  timeoutSeconds?: number | null;
  executionId: string;
}

/** Resume an interrupted workflow execution with external input */
export interface ResumeWorkflowInputDto {
  /** Must match the pending interrupt's step id */
  stepId: string;
  input: Record<string, unknown>;
}

/** Input payload carried by a workflow execution signal */
export interface WorkflowExecutionInputDto {
  message?: string | null;
  data?: Record<string, unknown> | null;
  submittedAt: string;
}

/** Node-level input carried by a workflow execution signal */
export interface AgentRunNodeInputDto {
  nodeKey?: string | null;
  nodeName?: string | null;
  inputKind?: string | null;
  input: WorkflowExecutionInputDto;
}

/** Pending signal in a workflow execution's mailbox (e.g. a requested cancel) */
export interface WorkflowExecutionSignalDto {
  signalId: string;
  /** `cancel` | `resume_input` */
  type: string;
  stepId?: string | null;
  nodeInput?: AgentRunNodeInputDto | null;
  reason?: string | null;
  createdAt: string;
}

// ============================================
// Skill Category Types
// ============================================

/** Skill category (tree node) */
export interface SkillCategoryDto {
  id: string;
  name: string;
  slug: string;
  description?: string | null;
  parentId?: string | null;
  sortOrder: number;
  icon?: string | null;
  skillCount: number;
  children?: SkillCategoryDto[] | null;
}

/** Create skill category request */
export interface CreateSkillCategoryDto {
  name: string;
  slug?: string | null;
  description?: string | null;
  parentId?: string | null;
  sortOrder?: number | null;
  icon?: string | null;
}

/** Update skill category request */
export interface UpdateSkillCategoryDto {
  name?: string | null;
  description?: string | null;
  sortOrder?: number | null;
  icon?: string | null;
}

// ============================================
// Artifact Types
// ============================================

/** Semantic artifact type derived from MIME content type */
export type ArtifactType = 'image' | 'text' | 'code' | 'document' | 'data' | 'audio' | 'video' | 'file';

/** Agent artifact (run output) */
export interface AgentArtifactDto {
  id: string;
  runId: string;
  threadId: string;
  virtualPath: string;
  fileName: string;
  /** MIME type of the artifact content */
  contentType?: string | null;
  /** Semantic artifact category derived from contentType */
  type?: ArtifactType | null;
  size?: number | null;
  creationTime: string;
}

// ============================================
// User Profile Types
// ============================================

/** User AI profile */
export interface UserProfileDto {
  id: string;
  userId: string;
  displayName?: string | null;
  role?: string | null;
  preferredLanguage?: string | null;
  content: string;
  creationTime: string;
  lastModificationTime?: string | null;
}

/** Update user profile request */
export interface UpdateUserProfileDto {
  displayName?: string | null;
  role?: string | null;
  preferredLanguage?: string | null;
  content?: string | null;
}

// ============================================
// MCP Types
// ============================================

/** MCP server status */
export interface McpServerStatusDto {
  enabled: boolean;
  endpoint: string;
  requireAuthentication: boolean;
  rateLimitPerMinute: number;
  exposedAgentCount: number;
  customToolCount: number;
  totalToolCount: number;
}

/** MCP tool info */
export interface McpToolInfoDto {
  name: string;
  description?: string | null;
}

/** MCP tool exposure options */
export interface McpToolExposureOptionsDto {
  toolName?: string | null;
  description?: string | null;
}

// --- MCP Server Registration ----------------------------------------------
// Entity-driven catalogue of EXTERNAL MCP servers Tnzi can connect to as a
// client. Distinct from McpServerStatusDto above (which describes Tnzi's own
// MCP-server-hosting status). Auth tokens are encrypted server-side via
// IDataProtectionProvider; DTOs only expose a `hasAuthToken` boolean - never
// plaintext or ciphertext. Enabled registrations are materialized into the
// MCP client runtime (merged with deployment-configured servers; same-name DB
// entries win). Only HTTP-family transports are allowed (sse / streamable-http
// / http) - stdio servers must be configured via deployment configuration.

/** MCP server registration entity DTO (read shape, no credential exposure) */
export interface McpServerRegistrationDto {
  id: string;
  name: string;
  serverUrl: string;
  transport: string;
  authType?: string | null;
  hasAuthToken: boolean;
  priority: number;
  isEnabled: boolean;
  description?: string | null;
  tags?: string | null;
  creationTime: string;
  lastModificationTime?: string | null;
}

/** Paged-query DTO for MCP server registrations */
export interface McpServerRegistrationQueryDto extends PagedQueryDto {
  transport?: string | null;
  isEnabled?: boolean | null;
  keyword?: string | null;
}

/** Create payload for MCP server registration */
export interface CreateMcpServerRegistrationDto {
  name: string;
  serverUrl: string;
  /** Transport mode - sse / streamable-http / http (stdio is rejected by the backend) */
  transport: string;
  /** Plaintext auth token - encrypted at rest by the backend */
  authToken?: string | null;
  authType?: string | null;
  priority?: number;
  isEnabled?: boolean;
  description?: string | null;
  tags?: string | null;
}

/**
 * Update payload for MCP server registration. Tri-state semantic for
 * authToken: `null`/omitted = keep current cipher; `""` = clear; non-empty
 * = encrypt and replace.
 */
export interface UpdateMcpServerRegistrationDto {
  name?: string | null;
  serverUrl?: string | null;
  /** Transport mode - sse / streamable-http / http (stdio is rejected by the backend) */
  transport?: string | null;
  authToken?: string | null;
  authType?: string | null;
  priority?: number | null;
  isEnabled?: boolean | null;
  description?: string | null;
  tags?: string | null;
}

/** MCP server registration test-connection result */
export interface McpServerTestResultDto {
  success: boolean;
  message?: string | null;
  latencyMs: number;
}

// ============================================
// MCP Tool Analytics Types
// ============================================

/** MCP tool statistics */
export interface McpToolStatsDto {
  toolName: string;
  totalCalls: number;
  avgDurationMs: number;
  p95DurationMs: number;
  errorRate: number;
  uniqueCallers: number;
  firstUsed?: string | null;
  lastUsed?: string | null;
}

/** MCP tool popularity ranking */
export interface McpToolPopularityDto {
  toolName: string;
  callCount: number;
  successRate: number;
  avgDurationMs: number;
}

/** MCP tool error info */
export interface McpToolErrorDto {
  errorMessage: string;
  count: number;
  lastOccurred: string;
}

// ============================================
// Workspace Agent / Persona (read-only, file-backed)
// ============================================

/** Workspace-discovered Agent definition (file-backed, read-only) */
export interface WorkspaceAgentDto {
  agentId: string;
  name: string;
  description?: string | null;
  provider?: string | null;
  model?: string | null;
  toolGroups?: string[] | null;
  executionMode?: string | null;
  domains?: string[] | null;
  roles?: string[] | null;
  qualityTier?: number | null;
  filePath: string;
  /** Where the file was found - "Global" or "Project". */
  workspaceScope: string;
  hasPersona: boolean;
  /** Markdown body of AGENT.md (system instructions, after frontmatter). */
  instructions?: string | null;
  /** Markdown body of the sibling PERSONA.md (if present). */
  personaContent?: string | null;
  /** Always "Workspace" - drives TSourceBadge. */
  source: string;
  /** Always true - workspace agents are file-backed and not editable. */
  isReadOnly: boolean;
}

/** Workspace-discovered Persona definition (sourced from PERSONA.md). */
export interface WorkspacePersonaDto {
  name: string;
  tone?: string | null;
  language?: string | null;
  agentId: string;
  filePath: string;
  workspaceScope: string;
  source: string;
  isReadOnly: boolean;
}
