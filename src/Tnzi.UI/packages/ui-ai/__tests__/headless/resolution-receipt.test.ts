import { describe, expect, it } from 'vitest';
import { receiptOf, isResolvedInteraction, resolvedOnText } from '../../src/headless/resolution-receipt';
import { receiptLabels } from '../../src/components/approvals/labels';
import { en } from '../../src/locales/en';
import { zhCn } from '../../src/locales/zh-cn';
import type { ToolCallInfo } from '../../src/headless/useChat';

const EN = receiptLabels(en.approvals);
const ZH = receiptLabels(zhCn.approvals);
const at = '2026-12-11T15:42:00Z';

const bash = (interaction: ToolCallInfo['interaction']): ToolCallInfo => ({ id: 'b1', name: 'Bash', input: { command: 'npm test' }, interaction });

describe('receiptOf', () => {
  it('a permission allowed says what ran', () => {
    const receipt = receiptOf(bash({ kind: 'permission', status: 'Allowed', optionId: 'allow_once' }), ZH)!;
    expect(receipt.text).toBe('你允许了 Bash：npm test');
    expect(receipt.tone).toBe('allow');
  });

  it('a permission denied with words says them', () => {
    const edit: ToolCallInfo = { id: 'e1', name: 'Edit', input: {}, interaction: { kind: 'permission', status: 'Denied', feedback: '换个办法' } };
    expect(receiptOf(edit, ZH)!.text).toBe('你拒绝了 Edit，并说：换个办法');
    expect(receiptOf({ ...edit, interaction: { ...edit.interaction!, feedback: 'Try another way' } }, EN)!.text).toBe('You denied Edit, and said: Try another way');
  });

  it('a request that timed out or ended with the run says it was cancelled', () => {
    expect(receiptOf(bash({ kind: 'permission', status: 'TimedOut' }), ZH)!.text).toBe('请求已取消（超时）');
    expect(receiptOf(bash({ kind: 'question', status: 'Cancelled' }), EN)!.tone).toBe('muted');
  });

  it('questions list each question with its answer, in the order asked', () => {
    const call: ToolCallInfo = {
      id: 'q1',
      name: 'AskUserQuestion',
      interaction: {
        kind: 'question',
        status: 'Allowed',
        questions: [{ question: 'Which DB?' }, { question: 'Which parts?', multiSelect: true }],
        answers: { 'Which parts?': ['API', 'UI'], 'Which DB?': ['SQLite'] },
      },
    };
    expect(receiptOf(call, EN)!.answers.map((a) => `${a.question} -> ${a.answer}`)).toEqual(['Which DB? -> SQLite', 'Which parts? -> API, UI']);
  });

  it('a plan keeps the whole plan', () => {
    const call: ToolCallInfo = { id: 'p1', name: 'ExitPlanMode', interaction: { kind: 'plan', status: 'Allowed', plan: '# Plan\n1. Do it' } };
    const receipt = receiptOf(call, ZH)!;
    expect(receipt.text).toBe('你批准了计划');
    expect(receipt.plan).toBe('# Plan\n1. Do it');
  });

  it('the footer says where and when it was answered', () => {
    const receipt = receiptOf(bash({ kind: 'permission', status: 'Allowed', resolvedOn: 'phone', resolvedAt: at }), ZH, 'zh-CN')!;
    expect(receipt.footer).toMatch(/^在手机上回答 · \d{2}:\d{2}$/);
    expect(resolvedOnText('desktop', EN)).toBe('Answered on your computer');
    expect(resolvedOnText('TUAN-PC', EN)).toBe('Answered on TUAN-PC');
    expect(resolvedOnText(null, EN)).toBeNull();
  });

  it('a request still waiting, and a call that waited on nothing, have no receipt', () => {
    expect(receiptOf(bash({ kind: 'permission', status: 'Pending' }), EN)).toBeNull();
    expect(isResolvedInteraction({ interaction: { kind: 'permission', status: 'Pending' } })).toBe(false);
    expect(receiptOf({ id: 'x', name: 'Read' }, EN)).toBeNull();
  });
});
