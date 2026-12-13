/**
 * @tnzi/core/services/ai
 *
 * AI Service - Agents, Chat, and LLM integration.
 */

export * from './metadata';
export * from './types';
export * from './api';
export * from './streaming';
export * from './model-choice';
export { StreamRequestError } from './stream-request-error';
export { useRagApi, useAdminKnowledgeBaseApi } from './rag';
export type {
  RagQueryParams,
  RagChatParams,
  RagQueryResult,
  RagChatResult,
  KnowledgeBaseCreateParams,
  KnowledgeBaseUpdateParams,
  SearchTestParams,
  ReindexResultDto,
  DocumentQueryParams,
  DocumentStatus,
  KnowledgeBaseDto,
  KnowledgeDocumentDto,
  DocumentUploadResultDto,
  SearchResultDto,
} from './rag';

// Permission rule engine (admin/permissions)
export { usePermissionAdminApi, PermissionBehavior, ToolPermissionScope } from './permission';
export type {
  PermissionRuleItemDto,
  PermissionRulesDto,
  PermissionEvaluateRequestDto,
  PermissionEvaluateResultDto,
  PersistedPermissionRuleDto,
  CreatePersistedPermissionRuleDto,
} from './permission';

// Agent tasks (admin/ai/tasks)
export { useAdminTaskApi, AgentTaskStatus } from './task';
export type { AgentTaskDto } from './task';

// Sub-agent types (admin/ai/sub-agent-types)
export { useAdminSubAgentTypeApi, ToolApprovalMode } from './sub-agent-type';
export type { SubAgentTypeDto, SubAgentTypeInputDto } from './sub-agent-type';

// Channels + Gateway (admin/channels, admin/gateway) - Tnzi.AI.Channels
export { useChannelsAdminApi } from './channels';
export type {
  ChannelAdapterDto,
  ChannelModuleStatusDto,
  GatewayStatusDto,
  GatewayConnectionInfo,
  GatewaySessionScope,
  SessionBindingRuleDto,
  SessionBindingRuleSource,
} from './channels';

// Sandbox (admin/sandbox) - Tnzi.AI.Sandbox
export { useSandboxAdminApi } from './sandbox';
export type { SandboxStatusDto } from './sandbox';


// External CLI agent runtime (admin/ai/cli-*, ai/cli-runs) - Tnzi.AI.Cli
export {
  useAdminCliRuntimeApi,
  useAdminCliBindingApi,
  useAdminCliRunApi,
  useCliRunApi,
  CliRunStatus,
  CliAgentEventType,
  CliPermissionStatus,
  CliPermissionOptionKind,
  CliInteractionKind,
  CliInteractionOptionId,
  CliPlanSource,
  CliRunFailureReason,
  CliRunInterruptionCause,
  CliRuntimeMode,
  CliRuntimeStatus,
  CliWorkDirectoryMode,
  CLI_RUN_TERMINAL_STATUSES,
  CliTaskStatus,
  CliTaskKind,
  CliRateLimitStatus,
  CliRunActivityType,
} from './cli';
export type {
  CliRuntimeDto,
  UpdateCliRuntimeDto,
  CliAgentBindingDto,
  UpsertCliAgentBindingDto,
  CliRunRequestDto,
  CliRunDto,
  CliRunActivity,
  CliRunMessageDto,
  CliAgentEvent,
  CliAgentPermission,
  CliTurnBoundary,
  CliCompaction,
  CliHandoff,
  CliTask,
  CliRateLimitReading,
  CliPermissionOption,
  CliPermissionAnswerDto,
  CliQuestion,
  CliRunQueryDto,
  CliProviderOptionDto,
  CliRuntimeProbeResultDto,
} from './cli';

export { streamCliRun, lastCliRunSequence } from './cli-stream';
export type { CliRunStreamOptions, CliRunStreamResult } from './cli-stream';

// Agent resource grants (admin/agents/grants): per-grant enable / delete + reverse lookups
export { useAdminAgentGrantApi } from './grant';
export type {
  AgentGrantResourceType,
  AgentGrantDto,
  AgentGrantListDto,
  AgentGrantUsageDto,
} from './grant';
