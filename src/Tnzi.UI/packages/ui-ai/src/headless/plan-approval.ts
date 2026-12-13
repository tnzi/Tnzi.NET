/**
 * "The agent's plan was approved", told once per plan. A page reacts to it (a composer whose
 * permission mode was "plan first" goes back to what it was before) without reading the messages.
 *
 * Two ways learn it: the run's stream (`permission_resolved` of a plan, allowed: answered on this
 * page, on another device, or by another client) and an answer this page's queue sent (a plan card
 * approved here, or one found already approved elsewhere). Both can tell the same plan, so the
 * notifier passes each request on once.
 */
import { CliInteractionKind, CliInteractionOptionId, type ChatPermissionResolvedEventData } from '@tnzi/core/services/ai';
import { allowsKind } from './approval-card';
import type { ApprovalAnswer, ApprovalAnswerOutcome, PendingInteraction } from './approval-queue';
import { RUN_REQUEST_SOURCE, type RunRequestItem } from './run-requests';

/** A plan that was approved. */
export interface PlanApproval {
  /** The plan request's id (`ChatPermissionRequestDto.requestId`). */
  requestId: string;
  /** The conversation it was asked in, when known. */
  threadId: string | null;
  /** The run that asked, when known. */
  runId: string | null;
  /** The approving option (`approve`, `approve_accept_edits`, ...), when known. */
  optionId: string | null;
  /** That option as the request named it, when known. */
  optionLabel: string | null;
  /** Where it was approved (`phone`, `desktop`, a client's word), when known. */
  resolvedOn: string | null;
  /** When, as an ISO time, when known. */
  resolvedAt: string | null;
  /** How this page learned it: the run's stream, or an answer its own queue sent. */
  via: 'stream' | 'answer';
}

/** A `permission_resolved` event's data as a plan approval; null for anything else (another kind, a refusal, a timeout). */
export function planApprovalFromEvent(
  data: ChatPermissionResolvedEventData,
  context: { threadId?: string | null; runId?: string | null } = {},
): PlanApproval | null {
  if (data.kind !== CliInteractionKind.Plan || data.status !== 'Allowed' || !data.requestId) return null;
  return {
    requestId: data.requestId,
    threadId: context.threadId ?? null,
    runId: context.runId ?? null,
    optionId: data.optionId ?? null,
    optionLabel: data.optionLabel ?? null,
    resolvedOn: data.resolvedOn ?? null,
    resolvedAt: data.resolvedAt ?? null,
    via: 'stream',
  };
}

/** Whether an option of a plan request approves it. */
function approves(item: RunRequestItem, optionId: string): boolean {
  if (optionId === CliInteractionOptionId.Approve || optionId === CliInteractionOptionId.ApproveAcceptEdits) return true;
  const option = item.data.options?.find((o) => o.id === optionId);
  return !!option && allowsKind(option.kind);
}

/**
 * An answer the queue sent, as a plan approval: a plan of the external agent's requests approved
 * here (the answer went through with an approving option), or found already approved elsewhere
 * (`closed` with an `approved` resolution). Null for anything else.
 */
export function planApprovalFromAnswer(
  item: PendingInteraction & { source?: string },
  answer: ApprovalAnswer,
  outcome: ApprovalAnswerOutcome,
  context: { threadId?: string | null } = {},
): PlanApproval | null {
  if (item.kind !== 'plan' || (item.source !== undefined && item.source !== RUN_REQUEST_SOURCE)) return null;
  const request = item as RunRequestItem;
  if (!request.data?.requestId) return null;
  const base = { requestId: request.data.requestId, threadId: context.threadId ?? null, runId: request.data.runId ?? null, via: 'answer' as const };
  if (outcome.status === 'answered') {
    if (!approves(request, answer.optionId)) return null;
    const label = request.data.options?.find((o) => o.id === answer.optionId)?.name ?? null;
    return { ...base, optionId: answer.optionId, optionLabel: label, resolvedOn: null, resolvedAt: new Date().toISOString() };
  }
  const resolution = outcome.resolution;
  if (resolution?.status !== 'approved') return null;
  return {
    ...base,
    optionId: resolution.optionId ?? null,
    optionLabel: resolution.optionLabel ?? null,
    resolvedOn: resolution.resolvedOn ?? null,
    resolvedAt: resolution.resolvedAt ?? null,
  };
}

/** Passes each plan's approval on once, however many ways tell it. */
export interface PlanApprovalNotifier {
  /** Calls the listener unless this plan's approval was passed on already; true when it was passed on now. */
  notify: (approval: PlanApproval | null) => boolean;
}

/** The most plans whose approval a notifier remembers (the oldest are forgotten first). */
export const PLAN_APPROVAL_MEMORY = 200;

export function createPlanApprovalNotifier(listener: ((approval: PlanApproval) => void) | null | undefined): PlanApprovalNotifier {
  let seen: readonly string[] = [];
  return {
    notify(approval) {
      if (!approval || !listener || seen.includes(approval.requestId)) return false;
      seen = [...seen, approval.requestId].slice(-PLAN_APPROVAL_MEMORY);
      listener(approval);
      return true;
    },
  };
}
