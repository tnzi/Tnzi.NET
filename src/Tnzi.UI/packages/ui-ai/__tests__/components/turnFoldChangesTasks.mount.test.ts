/**
 * A finished turn, mounted for real: folded to its answer behind one status line (opened again with a click, a failure
 * still in view), the files it changed in a card under the answer, and the agent's task list where it wrote it.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';

vi.mock('@iconify/vue', async (importOriginal) => {
  const original = await importOriginal<typeof import('@iconify/vue')>();
  const { defineComponent: define, h: render } = await import('vue');
  return {
    ...original,
    Icon: define({
      props: { icon: { type: String, default: '' } },
      setup: (props) => () => render('i', { 'data-icon': props.icon }),
    }),
  };
});

const { default: TThreadMessage } = await import('../../src/components/chat/TThreadMessage.vue');
const { default: TTaskDock } = await import('../../src/components/chat/TTaskDock.vue');
const { provideChatRenderContext } = await import('../../src/components/chat/chat-render-context');
const { expandedTurns } = await import('../../src/components/chat/turn-fold');
const { provideTaskListHistory, taskListHistory, dockedTaskList } = await import('../../src/headless/task-list');

import type { FileChangeTarget } from '../../src/components/chat/chat-render-context';
import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat';

let app: App | null = null;
let host: HTMLElement | null = null;

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  expandedTurns.clear();
});

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

async function mount(
  render: () => unknown,
  options: { openFileChange?: (target: FileChangeTarget) => void; messages?: ChatMessage[] } = {},
): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({
    setup() {
      provideChatRenderContext({ toolRenderers: {}, openFileChange: options.openFileChange });
      if (options.messages) provideTaskListHistory(ref(taskListHistory(options.messages)));
      return render;
    },
  }));
  app.mount(host);
  await settle();
  return host;
}

const ANSWER = 'All three files are fixed.';
const INTRO = 'Let me look around first.';

/** A turn that ran 30 tools between two pieces of text, then answered. */
function thirtyToolTurn(patch: Partial<ChatMessage> = {}): ChatMessage {
  const content = `${INTRO}\n\n${ANSWER}`;
  const at = content.indexOf('\n\n');
  const toolCalls: ToolCallInfo[] = Array.from({ length: 30 }, (_, i) => ({
    id: `c${i}`, name: 'Read', status: 'completed', textOffset: at, input: { file_path: `/w/f${i}.ts` },
  }));
  return {
    id: 'turn-30', role: 'assistant', content, createdAt: '', status: 'done', reasoning: 'Thinking it over.', toolCalls,
    turnStartedAt: '2026-12-11T10:00:00Z', turnEndedAt: '2026-12-11T10:04:00Z', ...patch,
  };
}

const edit = (id: string, path: string, lines: string[]): ToolCallInfo => ({
  id, name: 'Edit', status: 'completed', textOffset: 0, input: { file_path: path },
  fileChanges: [{ path, kind: 'update', hunks: [{ oldStart: 1, oldLines: 1, newStart: 1, newLines: 2, lines }] }],
});

describe('turn fold', () => {
  it('shows only the answer and one status line after a 30-tool turn, and the whole turn once opened', async () => {
    const el = await mount(() => h(TThreadMessage, { message: thirtyToolTurn() }));

    const line = el.querySelector<HTMLButtonElement>('[data-turn-fold]')!;
    expect(line.textContent).toContain('4 min · 30 steps');
    expect(line.getAttribute('aria-expanded')).toBe('false');
    expect(el.textContent).toContain(ANSWER);
    expect(el.textContent).not.toContain(INTRO);
    expect(el.querySelector('.t-tool-run')).toBeNull();
    expect(el.textContent).not.toContain('Thinking it over.');

    line.click();
    await settle();
    expect(line.getAttribute('aria-expanded')).toBe('true');
    expect(el.textContent).toContain(INTRO);
    expect(el.querySelector('.t-tool-run')).not.toBeNull();
    expect(expandedTurns.has('turn-30')).toBe(true);
  });

  it('keeps the receipt of an answered question in view while the turn is folded', async () => {
    const turn = thirtyToolTurn();
    const at = turn.content.indexOf('\n\n');
    const asked: ToolCallInfo = {
      id: 'ask', name: 'AskUserQuestion', status: 'completed', textOffset: at, input: {},
      interaction: { kind: 'question', status: 'Allowed', questions: [{ question: 'Which file?' }], answers: { 'Which file?': ['f1.ts'] } },
    };
    const el = await mount(() => h(TThreadMessage, { message: { ...turn, toolCalls: [...turn.toolCalls!, asked] } }));
    expect(el.querySelector('[data-turn-fold]')!.textContent).toContain('31 steps');
    expect(el.querySelector('.t-tool-run')).toBeNull();
    expect(el.querySelector('.t-resolution-receipt')).not.toBeNull();
    expect(el.textContent).toContain(ANSWER);
  });

  it('remembers an opened turn when it is drawn again', async () => {
    expandedTurns.add('turn-30');
    const el = await mount(() => h(TThreadMessage, { message: thirtyToolTurn() }));
    expect(el.textContent).toContain(INTRO);
  });

  it('does not fold, nor say how long, a turn without an end time', async () => {
    const el = await mount(() => h(TThreadMessage, { message: thirtyToolTurn({ turnEndedAt: null }) }));
    expect(el.querySelector('[data-turn-fold]')).toBeNull();
    expect(el.textContent).toContain(INTRO);
    expect(el.textContent).not.toContain('min');
  });

  it('stops a failed turn on its error, with the run it failed in', async () => {
    const message = thirtyToolTurn({ content: INTRO, status: 'error', error: 'The CLI crashed.' });
    message.toolCalls = message.toolCalls!.map((c, i) => (i === 29 ? { ...c, status: 'failed' } : c));
    const el = await mount(() => h(TThreadMessage, { message }));
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('The CLI crashed.');
    expect(el.querySelector('.t-tool-run')).not.toBeNull();
  });

  it('does not fold when the product turns it off', async () => {
    const el = await mount(() => h(TThreadMessage, { message: thirtyToolTurn(), foldTurn: false }));
    expect(el.querySelector('[data-turn-fold]')).toBeNull();
  });
});

describe('changed files card', () => {
  const threeFiles = (): ChatMessage => ({
    id: 'turn-3', role: 'assistant', content: ANSWER, createdAt: '', status: 'done',
    toolCalls: [
      edit('e1', '/w/src/a.ts', [' keep', '-old', '+new', '+added']),
      edit('e2', '/w/src/b.ts', ['+one']),
      { id: 'agent', name: 'Agent', status: 'completed', textOffset: 0, task: { kind: 'agent', status: 'completed' } },
      { ...edit('e3', '/w/c.md', ['-gone']), parentId: 'agent', textOffset: null },
    ],
  });

  it('lists the files of the turn, sub-agent edits too, with counts', async () => {
    const opened: FileChangeTarget[] = [];
    const el = await mount(() => h(TThreadMessage, { message: threeFiles() }), { openFileChange: (t) => opened.push(t) });

    const card = el.querySelector('.t-turn-changes')!;
    expect(card.querySelector('.t-turn-changes__title')!.textContent).toBe('Changed 3 files');
    expect(card.querySelector('.t-turn-changes__head')!.textContent).toContain('+3');
    expect(card.querySelector('.t-turn-changes__head')!.textContent).toContain('-2');
    expect([...card.querySelectorAll('[data-path]')].map((li) => li.getAttribute('data-path'))).toEqual(['/w/src/a.ts', '/w/src/b.ts', '/w/c.md']);

    card.querySelector<HTMLButtonElement>('[data-path="/w/src/a.ts"] [data-open-file-change]')!.click();
    expect(opened).toEqual([{ path: '/w/src/a.ts', oldPath: null, messageId: 'turn-3' }]);
  });

  it('opens a file on the turn\'s diff of it, with its line numbers', async () => {
    const el = await mount(() => h(TThreadMessage, { message: threeFiles() }));
    el.querySelector<HTMLButtonElement>('[data-path="/w/src/a.ts"] .t-turn-changes__file')!.click();
    await settle();
    const lines = [...el.querySelectorAll('[data-path="/w/src/a.ts"] .t-file-diff__line')];
    expect(lines.map((l) => l.className.match(/is-(\w+)/)![1])).toEqual(['context', 'remove', 'add', 'add']);
    expect(lines[2]!.querySelectorAll('.t-file-diff__number')[1]!.textContent).toBe('2');
  });

  it('offers no open action without a handler, and no card when turned off or still streaming', async () => {
    let el = await mount(() => h(TThreadMessage, { message: threeFiles() }));
    expect(el.querySelector('[data-open-file-change]')).toBeNull();
    app!.unmount();
    host!.remove();
    el = await mount(() => h(TThreadMessage, { message: threeFiles(), showTurnChanges: false }));
    expect(el.querySelector('.t-turn-changes')).toBeNull();
    app!.unmount();
    host!.remove();
    el = await mount(() => h(TThreadMessage, { message: { ...threeFiles(), isStreaming: true, status: 'streaming' } }));
    expect(el.querySelector('.t-turn-changes')).toBeNull();
  });

  it('shows the diff inside an edit step too', async () => {
    const message = { ...threeFiles(), turnStartedAt: null };
    const el = await mount(() => h(TThreadMessage, { message }));
    el.querySelector<HTMLButtonElement>('.t-tool-run__line')!.click();
    await settle();
    const step = [...el.querySelectorAll<HTMLButtonElement>('.t-file-edit .t-tool-step__line')][0]!;
    expect(step.textContent).toContain('+2');
    step.click();
    await settle();
    expect(el.querySelector('.t-file-edit .t-file-diff')).not.toBeNull();
  });
});

describe('task list', () => {
  const list = (id: string, statuses: string[]): ToolCallInfo => ({
    id, name: 'TodoWrite', status: 'completed', textOffset: 0,
    input: { todos: statuses.map((status, i) => ({ content: `Task ${i + 1}`, activeForm: `Doing task ${i + 1}`, status })) },
  });

  it('shows the whole list the first time, then only what changed', async () => {
    const first = list('t1', ['pending', 'pending', 'pending', 'pending', 'pending']);
    const second = list('t2', ['completed', 'in_progress', 'pending', 'pending', 'pending']);
    const messages: ChatMessage[] = [
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [first] },
      { id: 'r2', role: 'assistant', content: 'Working.', createdAt: '', status: 'done', toolCalls: [second] },
    ];
    const el = await mount(() => h('div', messages.map((message) => h(TThreadMessage, { message, key: message.id }))), { messages });

    const [inline1, inline2] = [...el.querySelectorAll('[data-task-list]')];
    expect(inline1!.textContent).toContain('Task list');
    expect(inline1!.querySelectorAll('.t-task-checklist__item')).toHaveLength(5);
    expect(inline2!.textContent).toContain('Updated tasks');
    expect([...inline2!.querySelectorAll('.t-task-checklist__item')].map((li) => li.textContent!.trim()))
      .toEqual(['CompletedTask 1', 'StartedDoing task 2']);

    inline2!.querySelector<HTMLButtonElement>('.t-task-list-call__toggle')!.click();
    await settle();
    expect(inline2!.querySelectorAll('.t-task-checklist__item')).toHaveLength(5);
  });

  it('docks "Tasks 0/5" above the composer and follows the count', async () => {
    const items = ref(dockedTaskList([{ id: 'r', role: 'assistant', content: '', createdAt: '', isStreaming: true, toolCalls: [list('t1', ['pending', 'pending', 'pending', 'pending', 'pending'])] }])!.items);
    const el = await mount(() => h(TTaskDock, { items: items.value }));
    expect(el.querySelector('.t-task-dock__count')!.textContent).toBe('Tasks 0/5');

    items.value = dockedTaskList([{ id: 'r', role: 'assistant', content: '', createdAt: '', isStreaming: true, toolCalls: [list('t2', ['completed', 'completed', 'in_progress', 'pending', 'pending'])] }])!.items;
    await settle();
    expect(el.querySelector('.t-task-dock__count')!.textContent).toBe('Tasks 2/5');
    expect(el.querySelector('.t-task-dock__current')!.textContent).toBe('Doing task 3');

    el.querySelector<HTMLButtonElement>('.t-task-dock__line')!.click();
    await settle();
    expect(el.querySelectorAll('.t-task-checklist__item')).toHaveLength(5);
  });

  it('turns the item in progress only while a turn runs', async () => {
    const items = dockedTaskList([{ id: 'r', role: 'assistant', content: '', createdAt: '', isStreaming: true, toolCalls: [list('t1', ['completed', 'in_progress', 'pending'])] }])!.items;
    const running = ref(false);
    const el = await mount(() => h(TTaskDock, { items, running: running.value }));
    el.querySelector<HTMLButtonElement>('.t-task-dock__line')!.click();
    await settle();
    const mark = () => el.querySelector('.t-task-checklist__item.is-in_progress .t-task-checklist__mark')!;
    expect(el.querySelector('.t-task-checklist.is-running')).toBeNull();
    expect(mark().getAttribute('data-icon')).toBe('lucide:circle-dot');

    running.value = true;
    await settle();
    expect(el.querySelector('.t-task-checklist.is-running')).not.toBeNull();
    expect(mark().getAttribute('data-icon')).toBe('lucide:loader-circle');
  });

  const named = (id: string, todos: Array<[string, string]>): ToolCallInfo => ({
    id, name: 'TodoWrite', status: 'completed', textOffset: 0,
    input: { todos: todos.map(([content, status]) => ({ content, activeForm: `Doing ${content}`, status })) },
  });
  const rows = (el: Element) => [...el.querySelectorAll('.t-task-checklist__item')].map((li) => li.textContent!.trim());

  async function mountTwoLists(second: ToolCallInfo): Promise<Element> {
    const messages: ChatMessage[] = [
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [named('t1', [['Old 1', 'completed'], ['Old 2', 'pending'], ['Old 3', 'pending']])] },
      { id: 'r2', role: 'assistant', content: 'Replanned.', createdAt: '', status: 'done', toolCalls: [second] },
    ];
    const el = await mount(() => h('div', messages.map((message) => h(TThreadMessage, { message, key: message.id }))), { messages });
    return el.querySelectorAll('[data-task-list]')[1]!;
  }

  it('folds the removed items of a replaced list into one line that opens on them', async () => {
    const inline = await mountTwoLists(named('t2', [['New 1', 'in_progress'], ['New 2', 'pending']]));
    expect(rows(inline)).toEqual(['AddedDoing New 1', 'AddedNew 2']);
    const fold = inline.querySelector<HTMLButtonElement>('[data-task-removed-fold] button')!;
    expect(fold.textContent!.trim()).toBe('Removed 3');
    expect(fold.getAttribute('aria-expanded')).toBe('false');

    fold.click();
    await settle();
    expect(fold.getAttribute('aria-expanded')).toBe('true');
    expect(rows(inline)).toEqual(['AddedDoing New 1', 'AddedNew 2', 'RemovedOld 1', 'RemovedOld 2', 'RemovedOld 3']);
  });

  it('lists each removed item of an ordinary update, with no fold', async () => {
    const inline = await mountTwoLists(named('t2', [['Old 1', 'completed'], ['Old 2', 'in_progress'], ['New 1', 'pending']]));
    expect(inline.querySelector('[data-task-removed-fold]')).toBeNull();
    expect(rows(inline)).toEqual(['StartedDoing Old 2', 'AddedNew 1', 'RemovedOld 3']);
  });

  it('never turns the item in progress inline, even while the reply streams', async () => {
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Working.', createdAt: '', status: 'streaming', isStreaming: true, toolCalls: [list('t1', ['completed', 'in_progress'])] };
    const el = await mount(() => h(TThreadMessage, { message }), { messages: [message] });
    expect(el.querySelector('[data-task-list] .t-task-checklist__item.is-in_progress')).not.toBeNull();
    expect(el.querySelector('[data-task-list] .t-task-checklist.is-running')).toBeNull();
    expect(el.querySelector('[data-task-list] .is-in_progress [data-icon]')!.getAttribute('data-icon')).toBe('lucide:circle-dot');
  });

  it('does not turn the item in progress in a reply that has ended', async () => {
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Stopped.', createdAt: '', status: 'done', toolCalls: [list('t1', ['completed', 'in_progress'])] };
    const el = await mount(() => h(TThreadMessage, { message }), { messages: [message] });
    expect(el.querySelector('[data-task-list] .t-task-checklist__item.is-in_progress')).not.toBeNull();
    expect(el.querySelector('[data-task-list] .t-task-checklist.is-running')).toBeNull();
    expect(el.querySelector('[data-task-list] .is-in_progress [data-icon]')!.getAttribute('data-icon')).toBe('lucide:circle-dot');
  });
});
