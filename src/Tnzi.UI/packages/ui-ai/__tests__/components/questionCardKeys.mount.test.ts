/**
 * The agent's question card answered from the keyboard, and in the composer's place in `TChatApp`:
 * a draft typed when the question comes is kept, the keys of that sentence pick nothing, a
 * three-question card is answered with digits alone, an input method composing a digit picks
 * nothing, Escape folds the card without bringing the box back, and what was picked survives the
 * card being left and opened again.
 */
// @vitest-environment happy-dom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App, type Component } from 'vue';
import TQuestionCard from '../../src/components/approvals/TQuestionCard.vue';
import TPendingApprovals from '../../src/components/approvals/TPendingApprovals.vue';
import { createApprovalQueue, type ApprovalSource, type PendingInteraction } from '../../src/headless/approval-queue';
import { QUESTION_ADVANCE_MS, QUESTION_ARM_MS, questionCardMemory } from '../../src/headless/question-keys';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(component: Component, props: () => Record<string, unknown>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => () => h(component, props()) }));
  app.mount(host);
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const expires = () => new Date(Date.now() + 5 * 60_000).toISOString();
const LABELS = {
  submit: 'Send answers',
  decline: 'Skip',
  own: 'Other',
  ownPlaceholder: 'Write',
  multiple: 'Pick any',
  step: '{index} of {count}',
  waitingFor: 'Waiting for your answer: {title}',
};

const three = {
  key: 'run:three',
  title: 'The agent has 3 questions for you',
  questions: [
    { question: 'Which DB?', options: [{ label: 'Postgres' }, { label: 'SQLite' }], multiSelect: false },
    { question: 'Which port?', options: [{ label: '80' }, { label: '8080' }, { label: '3000' }], multiSelect: false },
    { question: 'Tests?', options: [{ label: 'Yes' }, { label: 'No' }], multiSelect: false },
  ],
  expiresAt: expires(),
};

function press(target: Element, key: string, init: KeyboardEventInit = {}): void {
  target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }));
}

const cardOf = (el: HTMLElement) => el.querySelector<HTMLElement>('[data-question-card]')!;
const shownQuestion = (el: HTMLElement) =>
  [...el.querySelectorAll<HTMLElement>('[data-question]')].find((f) => f.style.display !== 'none')!.getAttribute('data-question');
const checked = (el: HTMLElement, q: number) =>
  [...el.querySelectorAll<HTMLInputElement>(`[data-question="${q}"] input[data-option]`)].filter((i) => i.checked).map((i) => i.dataset.option);

beforeEach(() => {
  vi.useFakeTimers();
  questionCardMemory.clear();
});

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
});

describe('TQuestionCard from the keyboard', () => {
  it('takes the focus on the card itself, not on an answer', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    expect(document.activeElement).toBe(cardOf(el));
  });

  it('answers three questions with digits alone: each single choice moves on, Enter on the last sends', async () => {
    const submit = vi.fn();
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true, onSubmit: submit }));
    await settle();
    vi.advanceTimersByTime(QUESTION_ARM_MS);
    const card = cardOf(el);

    press(card, '2');
    await settle();
    expect(checked(el, 0)).toEqual(['SQLite']);
    vi.advanceTimersByTime(QUESTION_ADVANCE_MS);
    await settle();
    expect(shownQuestion(el)).toBe('1');

    press(card, '3');
    vi.advanceTimersByTime(QUESTION_ADVANCE_MS);
    await settle();
    expect(shownQuestion(el)).toBe('2');

    press(card, '1');
    vi.advanceTimersByTime(QUESTION_ADVANCE_MS);
    await settle();
    expect(shownQuestion(el)).toBe('2');
    press(card, 'Enter');
    expect(submit).toHaveBeenCalledWith({ 'Which DB?': ['SQLite'], 'Which port?': ['3000'], 'Tests?': ['Yes'] });
  });

  it('the keys of a sentence still being typed pick nothing: letters never, digits not right after it appears', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    const card = cardOf(el);
    for (const key of ['h', 'e', 'l', 'l', 'o', '1']) press(card, key);
    await settle();
    expect(checked(el, 0)).toEqual([]);
  });

  it('a digit an input method composes, a repeated key and one with a modifier pick nothing', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    vi.advanceTimersByTime(QUESTION_ARM_MS);
    const card = cardOf(el);
    press(card, '1', { isComposing: true });
    press(card, '1', { keyCode: 229 });
    press(card, '1', { repeat: true });
    press(card, '1', { ctrlKey: true });
    press(card, '1', { metaKey: true });
    press(card, '1', { altKey: true });
    await settle();
    expect(checked(el, 0)).toEqual([]);
  });

  it('digits typed in the "Other" box are text; ←/→ change question', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    vi.advanceTimersByTime(QUESTION_ARM_MS);
    el.querySelector<HTMLInputElement>('[data-question="0"] [data-option-own]')!.click();
    await settle();
    const own = el.querySelector<HTMLTextAreaElement>('[data-question="0"] [data-own-answer]')!;
    press(own, '1');
    await settle();
    expect(checked(el, 0)).toEqual([]);

    press(cardOf(el), 'ArrowRight');
    await settle();
    expect(shownQuestion(el)).toBe('1');
    press(cardOf(el), 'ArrowLeft');
    await settle();
    expect(shownQuestion(el)).toBe('0');
  });

  it('Enter on a button of the card is that button\'s, not a submit', async () => {
    const submit = vi.fn();
    const decline = vi.fn();
    const one = { ...three, key: 'run:one', questions: [three.questions[0]!] };
    const el = mount(TQuestionCard, () => ({ card: one, labels: LABELS, expiresText: (t: string) => t, onSubmit: submit, onDecline: decline }));
    await settle();
    vi.advanceTimersByTime(QUESTION_ARM_MS);
    press(cardOf(el), '1');
    await settle();
    press(el.querySelector('[data-choice="decline"]')!, 'Enter');
    expect(submit).not.toHaveBeenCalled();
  });

  it('Escape folds the card to one line; the line opens it again', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    press(cardOf(el), 'Escape');
    await settle();
    const folded = el.querySelector<HTMLButtonElement>('[data-question-folded]')!;
    expect(folded.textContent).toContain('Waiting for your answer: The agent has 3 questions for you');
    folded.click();
    await settle();
    expect(cardOf(el)).not.toBeNull();
  });

  it('what was picked and the question in view survive the card being left and opened again', async () => {
    const el = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t, autofocus: true }));
    await settle();
    vi.advanceTimersByTime(QUESTION_ARM_MS);
    press(cardOf(el), '2');
    vi.advanceTimersByTime(QUESTION_ADVANCE_MS);
    await settle();
    app?.unmount();
    host?.remove();

    const again = mount(TQuestionCard, () => ({ card: three, labels: LABELS, expiresText: (t: string) => t }));
    await settle();
    expect(checked(again, 0)).toEqual(['SQLite']);
    expect(shownQuestion(again)).toBe('1');
  });
});

function questionItem(): PendingInteraction {
  return {
    key: 'run:q',
    kind: 'question',
    expiresAt: expires(),
    createdAt: new Date().toISOString(),
    data: { runId: 'r1', requestId: 'q', kind: 'question', status: 'Pending', questions: three.questions, options: [] },
  };
}

function permissionItem(acceptsMessage: boolean): PendingInteraction {
  return {
    key: 'run:p',
    kind: 'permission',
    expiresAt: expires(),
    createdAt: new Date().toISOString(),
    data: {
      runId: 'r1',
      requestId: 'p',
      kind: 'permission',
      status: 'Pending',
      tool: 'Edit',
      input: { file_path: 'a.ts' },
      acceptsMessage,
      options: [
        { id: 'allow_once', name: 'Allow', kind: 'allow_once' },
        { id: 'reject_once', name: 'Reject', kind: 'reject_once' },
      ],
    },
  };
}

function queueOf(items: PendingInteraction[]) {
  const source: ApprovalSource = { id: 'run', load: async () => items, answer: vi.fn(async () => 'answered' as const) };
  const queue = createApprovalQueue({ sources: [source], intervalMs: 0 });
  queue.follow('t1', true);
  return { queue, source };
}

describe('a refusal with words', () => {
  async function refuseWithWords(el: HTMLElement): Promise<void> {
    el.querySelector<HTMLButtonElement>('[data-approval-deny-words]')!.click();
    await settle();
    const box = el.querySelector<HTMLTextAreaElement>('[data-approval-words] textarea')!;
    box.value = 'Try another way';
    box.dispatchEvent(new Event('input'));
    await settle();
    el.querySelector<HTMLButtonElement>('[data-approval-words-send]')!.click();
    await settle();
  }

  it('goes with the refusal when the request takes words', async () => {
    const { queue, source } = queueOf([permissionItem(true)]);
    const sendWords = vi.fn();
    const el = mount(TPendingApprovals, () => ({ queue, 'onSend-words': sendWords }));
    await settle();
    await refuseWithWords(el);
    expect(source.answer).toHaveBeenCalledWith(expect.objectContaining({ key: 'run:p' }), { optionId: 'reject_once', message: 'Try another way' });
    expect(sendWords).not.toHaveBeenCalled();
  });

  it('otherwise the refusal goes alone and the words come out to be sent next', async () => {
    const { queue, source } = queueOf([permissionItem(false)]);
    const sendWords = vi.fn();
    const el = mount(TPendingApprovals, () => ({ queue, 'onSend-words': sendWords }));
    await settle();
    await refuseWithWords(el);
    expect(source.answer).toHaveBeenCalledWith(expect.objectContaining({ key: 'run:p' }), { optionId: 'reject_once' });
    expect(sendWords).toHaveBeenCalledWith('Try another way');
  });
});

describe('TChatApp with a question waiting', () => {
  const messages = [
    { id: 'u1', role: 'user' as const, content: 'Set it up', createdAt: '' },
    { id: 'a1', role: 'assistant' as const, content: 'A few questions first.', createdAt: '' },
  ];
  const shell = (approvals: unknown, inputText: string) =>
    mount(TChatApp, () => ({ sidebarStorageKey: null, autoApplyTheme: false, activeThreadId: 'A', messages, inputText, approvals }));

  it('takes the composer\'s place, keeps the draft, and the permission cards stay above it', async () => {
    const { queue } = queueOf([permissionItem(true), questionItem()]);
    const el = shell(queue, 'half a sente');
    await settle();
    const root = el.querySelector('.t-chat-app')!;
    expect(root.className).toContain('t-chat-app--questioning');
    const bands = [...el.querySelectorAll('.t-thread-composer__top [data-pending-approvals]')];
    expect(bands).toHaveLength(2);
    expect(bands[0]!.querySelector('[data-approval="run:p"]')).not.toBeNull();
    expect(bands[0]!.querySelector('[data-question-card]')).toBeNull();
    expect(bands[1]!.querySelector('[data-question-card="run:q"]')).not.toBeNull();
    // The box is still there (hidden by the class), so its draft and files wait in it.
    expect(el.querySelector<HTMLTextAreaElement>('.t-thread-composer textarea')!.value).toBe('half a sente');

    queue.remove('run:q');
    await settle();
    expect(root.className).not.toContain('t-chat-app--questioning');
    expect(el.querySelector<HTMLTextAreaElement>('.t-thread-composer textarea')!.value).toBe('half a sente');
  });
});
