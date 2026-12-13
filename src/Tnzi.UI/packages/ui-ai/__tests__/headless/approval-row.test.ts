import { describe, expect, it } from 'vitest';
import { APPROVAL_ROW_PEER_MAX, approvalRowChoices, approvalRowDetail, approvalRowState, type ApprovalRowLabels } from '../../src/headless/approval-row';
import type { ApprovalChoice } from '../../src/headless/approval-card';

const allowOnce: ApprovalChoice = { id: 'once', label: 'Allow once', tone: 'allow', primary: true };
const allowAlways: ApprovalChoice = { id: 'always', label: 'Always allow', tone: 'allow' };
const deny: ApprovalChoice = { id: 'no', label: 'Deny', tone: 'deny' };
const denyAlways: ApprovalChoice = { id: 'never', label: 'Never', tone: 'deny' };

const LABELS: ApprovalRowLabels = {
  approved: 'Approved',
  approvedWhere: 'Approved {where}',
  declined: 'Declined',
  declinedWhere: 'Declined {where}',
  expired: 'Timed out',
  cancelled: 'Cancelled',
  onPhone: 'on your phone',
  onTablet: 'on your tablet',
  onDesktop: 'on your computer',
  onDevice: 'on {device}',
};

describe('approvalRowChoices', () => {
  it('puts the main answer and the first refusal in the row, the rest below, in the card order', () => {
    const split = approvalRowChoices([allowOnce, allowAlways, deny, denyAlways]);
    expect(split.row.map((c) => c.id)).toEqual(['once', 'no']);
    expect(split.below.map((c) => c.id)).toEqual(['always', 'never']);
  });

  it('keeps the card order when the refusal comes first', () => {
    expect(approvalRowChoices([deny, allowOnce]).row.map((c) => c.id)).toEqual(['no', 'once']);
  });

  it('without a primary shows every answer as a peer at the row end, in the card order', () => {
    const plainAllow = { ...allowOnce, primary: false };
    expect(approvalRowChoices([deny, allowAlways, plainAllow])).toEqual({ row: [deny, allowAlways, plainAllow], below: [], peers: true });
    const a: ApprovalChoice = { id: 'a', label: 'A', tone: 'allow' };
    const b: ApprovalChoice = { id: 'b', label: 'B', tone: 'allow' };
    expect(approvalRowChoices([a, b])).toEqual({ row: [a, b], below: [], peers: true });
  });

  it('peers that do not fit the row all go under it together, none kept in the row', () => {
    const many: ApprovalChoice[] = ['a', 'b', 'c', 'd'].map((id) => ({ id, label: id, tone: 'allow' }));
    expect(many.length).toBeGreaterThan(APPROVAL_ROW_PEER_MAX);
    expect(approvalRowChoices(many)).toEqual({ row: [], below: many, peers: true });
  });

  it('a primary sets the split apart from peers', () => {
    expect(approvalRowChoices([allowOnce, deny]).peers).toBe(false);
  });

  it('a single answer or none', () => {
    expect(approvalRowChoices([allowOnce])).toEqual({ row: [allowOnce], below: [], peers: false });
    expect(approvalRowChoices([])).toEqual({ row: [], below: [], peers: true });
  });
});

describe('approvalRowDetail', () => {
  it('prefers the summary, then the first non-empty line of the text, then the first field', () => {
    expect(approvalRowDetail({ summary: ' Clean ', detail: { text: 'rm' }, fields: [] })).toBe('Clean');
    expect(approvalRowDetail({ summary: null, detail: { text: '\n  npm test\nmore' }, fields: [] })).toBe('npm test');
    expect(approvalRowDetail({ detail: null, fields: [{ label: 'File', value: '/a' }] })).toBe('File: /a');
    expect(approvalRowDetail({ fields: [] })).toBeNull();
  });
});

describe('approvalRowState', () => {
  it('says where an approval or refusal was given', () => {
    expect(approvalRowState({ status: 'approved', resolvedOn: 'phone' }, LABELS)).toEqual({ text: 'Approved on your phone', tone: 'allow' });
    expect(approvalRowState({ status: 'approved', resolvedOn: 'Mobile' }, LABELS).text).toBe('Approved on your phone');
    expect(approvalRowState({ status: 'declined', resolvedOn: 'tablet' }, LABELS)).toEqual({ text: 'Declined on your tablet', tone: 'deny' });
    expect(approvalRowState({ status: 'approved', resolvedOn: 'web' }, LABELS).text).toBe('Approved on your computer');
    expect(approvalRowState({ status: 'declined', resolvedOn: 'Slack' }, LABELS).text).toBe('Declined on Slack');
  });

  it('without a place, the bare word', () => {
    expect(approvalRowState({ status: 'approved' }, LABELS).text).toBe('Approved');
    expect(approvalRowState({ status: 'declined', resolvedOn: '  ' }, LABELS).text).toBe('Declined');
  });

  it('timed out and cancelled are muted and say nothing of a place', () => {
    expect(approvalRowState({ status: 'expired', resolvedOn: 'phone' }, LABELS)).toEqual({ text: 'Timed out', tone: 'muted' });
    expect(approvalRowState({ status: 'cancelled' }, LABELS)).toEqual({ text: 'Cancelled', tone: 'muted' });
  });
});
