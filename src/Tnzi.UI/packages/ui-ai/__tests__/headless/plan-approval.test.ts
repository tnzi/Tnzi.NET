import { describe, expect, it, vi } from 'vitest';
import {
  PLAN_APPROVAL_MEMORY,
  createPlanApprovalNotifier,
  planApprovalFromAnswer,
  planApprovalFromEvent,
  type PlanApproval,
} from '../../src/headless/plan-approval';
import type { PendingInteraction } from '../../src/headless/approval-queue';

const planItem = (requestId = 'p-1', source = 'run'): PendingInteraction & { source: string } => ({
  key: `run:${requestId}`,
  kind: 'plan',
  expiresAt: '2026-12-12T12:00:00Z',
  source,
  data: {
    requestId,
    runId: 'r-1',
    kind: 'plan',
    options: [
      { id: 'approve', name: 'Approve', kind: 'allow_once' },
      { id: 'approve_accept_edits', name: 'Approve, accept edits', kind: 'allow_always' },
      { id: 'go', name: 'Go', kind: 'allow_once' },
      { id: 'reject', name: 'Keep planning', kind: 'reject_once' },
    ],
  },
});

describe('planApprovalFromEvent', () => {
  it('an allowed plan is an approval, with what the event says', () => {
    expect(planApprovalFromEvent({ requestId: 'p-1', kind: 'plan', status: 'Allowed', optionId: 'approve', optionLabel: 'Approve', resolvedOn: 'phone', resolvedAt: 'T' }, { threadId: 't', runId: 'r' })).toEqual({
      requestId: 'p-1', threadId: 't', runId: 'r', optionId: 'approve', optionLabel: 'Approve', resolvedOn: 'phone', resolvedAt: 'T', via: 'stream',
    });
  });

  it('anything else is not: another kind, a refusal, a timeout, a cancelled run, no kind', () => {
    expect(planApprovalFromEvent({ requestId: 'p', kind: 'permission', status: 'Allowed' })).toBeNull();
    expect(planApprovalFromEvent({ requestId: 'p', kind: 'plan', status: 'Denied' })).toBeNull();
    expect(planApprovalFromEvent({ requestId: 'p', kind: 'plan', status: 'TimedOut' })).toBeNull();
    expect(planApprovalFromEvent({ requestId: 'p', kind: 'plan', status: 'Cancelled' })).toBeNull();
    expect(planApprovalFromEvent({ requestId: 'p', status: 'Allowed' })).toBeNull();
    expect(planApprovalFromEvent({ requestId: '', kind: 'plan', status: 'Allowed' })).toBeNull();
  });
});

describe('planApprovalFromAnswer', () => {
  it('an approving option that went through is an approval, named as the request named it', () => {
    expect(planApprovalFromAnswer(planItem(), { optionId: 'approve' }, { status: 'answered', resolution: null }, { threadId: 't' })).toMatchObject({
      requestId: 'p-1', threadId: 't', runId: 'r-1', optionId: 'approve', optionLabel: 'Approve', via: 'answer',
    });
    expect(planApprovalFromAnswer(planItem(), { optionId: 'go' }, { status: 'answered', resolution: null })?.optionId).toBe('go');
  });

  it('a refusal, an unknown option, another kind or another source is not', () => {
    const answered = { status: 'answered' as const, resolution: null };
    expect(planApprovalFromAnswer(planItem(), { optionId: 'reject' }, answered)).toBeNull();
    expect(planApprovalFromAnswer(planItem(), { optionId: 'nope' }, answered)).toBeNull();
    expect(planApprovalFromAnswer({ ...planItem(), kind: 'permission' }, { optionId: 'approve' }, answered)).toBeNull();
    expect(planApprovalFromAnswer(planItem('p-1', 'mine'), { optionId: 'approve' }, answered)).toBeNull();
  });

  it('a plan found already approved elsewhere is an approval; already declined or closed without a word is not', () => {
    const closed = (resolution: unknown) => ({ status: 'closed' as const, resolution: resolution as never });
    expect(planApprovalFromAnswer(planItem(), { optionId: 'reject' }, closed({ status: 'approved', optionId: 'approve', resolvedOn: 'phone' }))).toMatchObject({
      requestId: 'p-1', optionId: 'approve', resolvedOn: 'phone', via: 'answer',
    });
    expect(planApprovalFromAnswer(planItem(), { optionId: 'approve' }, closed({ status: 'declined' }))).toBeNull();
    expect(planApprovalFromAnswer(planItem(), { optionId: 'approve' }, closed(null))).toBeNull();
  });
});

describe('createPlanApprovalNotifier', () => {
  const approval = (requestId: string): PlanApproval => ({
    requestId, threadId: null, runId: null, optionId: null, optionLabel: null, resolvedOn: null, resolvedAt: null, via: 'stream',
  });

  it('passes each plan on once, ignores null, and does nothing without a listener', () => {
    const listener = vi.fn();
    const notifier = createPlanApprovalNotifier(listener);
    expect(notifier.notify(approval('a'))).toBe(true);
    expect(notifier.notify({ ...approval('a'), via: 'answer' })).toBe(false);
    expect(notifier.notify(null)).toBe(false);
    expect(notifier.notify(approval('b'))).toBe(true);
    expect(listener.mock.calls.map(([a]) => a.requestId)).toEqual(['a', 'b']);
    expect(createPlanApprovalNotifier(undefined).notify(approval('a'))).toBe(false);
  });

  it('remembers a bounded number of plans', () => {
    const listener = vi.fn();
    const notifier = createPlanApprovalNotifier(listener);
    for (let i = 0; i <= PLAN_APPROVAL_MEMORY; i += 1) notifier.notify(approval(`p${i}`));
    expect(notifier.notify(approval('p0'))).toBe(true);
    expect(notifier.notify(approval(`p${PLAN_APPROVAL_MEMORY}`))).toBe(false);
  });
});
