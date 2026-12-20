/**
 * A finished turn, mounted for real: folded to its answer behind one status line (opened again with a click, a failure
 * still in view), the files it changed in a card under the answer, and the agent's task list where it wrote it.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { computed, createApp, defineComponent, h, nextTick, ref, type App, type Ref } from 'vue';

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
  const rows = (el: Element) => [...el.querySelectorAll('.t-task-checklist__item')].map((li) => li.textContent!.trim());
  const cards = (el: Element) => [...el.querySelectorAll('[data-task-list]')];
  const steps = (el: Element) => [...el.querySelectorAll('[data-task-list-step]')];
  const runLines = (el: Element) => [...el.querySelectorAll<HTMLButtonElement>('.t-tool-run__line')];

  async function mountReplies(messages: ChatMessage[]): Promise<HTMLElement> {
    return mount(() => h('div', messages.map((message) => h(TThreadMessage, { message, key: message.id }))), { messages });
  }

  it('shows the first list as a card, whole, each item as its content', async () => {
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [list('t1', ['completed', 'in_progress', 'pending'])] };
    const el = await mountReplies([message]);
    expect(cards(el)).toHaveLength(1);
    expect(cards(el)[0]!.querySelector('.t-task-list-call__title')!.textContent).toBe('Tasks 1/3');
    expect(cards(el)[0]!.querySelector('.t-task-list-call__toggle')).toBeNull();
    expect(rows(cards(el)[0]!)).toEqual(['Task 1', 'Task 2', 'Task 3'].map((text, i) => ['Done', 'In progress', 'To do'][i] + text));
    expect(el.textContent).not.toContain('Doing task 2');
  });

  it('makes an update in a later reply a quiet step that opens on what changed, with the whole list behind a toggle', async () => {
    const messages: ChatMessage[] = [
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [list('t1', ['pending', 'pending', 'pending', 'pending', 'pending'])] },
      { id: 'q', role: 'user', content: 'go on', createdAt: '' },
      { id: 'r2', role: 'assistant', content: 'Working.', createdAt: '', status: 'done', toolCalls: [list('t2', ['completed', 'in_progress', 'pending', 'pending', 'pending'])] },
    ];
    const el = await mountReplies(messages);
    expect(cards(el)).toHaveLength(1);
    const line = runLines(el).at(-1)!;
    expect(line.textContent).toContain('Updated tasks');

    line.click();
    await settle();
    const [step] = steps(el);
    expect(step!.textContent).toContain('Tasks 1/5');
    expect(rows(step!)).toEqual(['CompletedTask 1', 'StartedTask 2']);
    expect(el.textContent).not.toContain('Doing task');

    step!.querySelector<HTMLButtonElement>('.t-task-list-call__toggle')!.click();
    await settle();
    expect(rows(step!)).toHaveLength(5);
  });

  it('counts the update into the step group\'s line, beside the commands, and shows no card for it', async () => {
    const command = (id: string): ToolCallInfo => ({ id, name: 'Bash', status: 'completed', textOffset: 0, input: { command: 'ls' } });
    const el = await mountReplies([
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [list('t1', ['pending', 'pending'])] },
      { id: 'r2', role: 'assistant', content: 'Done.', createdAt: '', status: 'done', toolCalls: [command('b1'), command('b2'), list('t2', ['completed', 'pending'])] },
    ]);
    expect(cards(el)).toHaveLength(1);
    const line = runLines(el).at(-1)!;
    expect(line.textContent).toContain('Ran 2 commands, updated tasks');
    line.click();
    await settle();
    expect(steps(el)).toHaveLength(1);
    expect(rows(steps(el)[0]!)).toEqual(['CompletedTask 1']);
    expect(el.querySelectorAll('.t-tool-run__box .t-task-list-call')).toHaveLength(0);
  });

  it('lists a card in its step group by its words only, so its list is not drawn twice', async () => {
    const command: ToolCallInfo = { id: 'b1', name: 'Bash', status: 'completed', textOffset: 0, input: { command: 'ls' } };
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [command, list('t1', ['pending', 'pending'])] };
    const el = await mountReplies([message]);
    runLines(el)[0]!.click();
    await settle();
    expect(cards(el)).toHaveLength(1);
    expect(steps(el)).toHaveLength(0);
    expect(el.querySelectorAll('.t-task-checklist')).toHaveLength(1);
  });

  it('keeps an update that stands alone between two pieces of text as a quiet line', async () => {
    const content = 'Starting.\n\nAll done.';
    const at = content.indexOf('\n\n');
    const messages: ChatMessage[] = [
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [list('t1', ['pending', 'pending'])] },
      { id: 'r2', role: 'assistant', content, createdAt: '', status: 'done', toolCalls: [{ ...list('t2', ['completed', 'in_progress']), textOffset: at }] },
    ];
    const el = await mountReplies(messages);
    expect(cards(el)).toHaveLength(1);
    const lines = runLines(el);
    expect(lines.at(-1)!.textContent).toContain('Updated tasks');
    expect(el.textContent).toContain('Starting.');
    expect(el.textContent).toContain('All done.');
  });

  it('makes an emptied list a quiet step, not a card', async () => {
    const messages: ChatMessage[] = [
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [list('t1', ['completed'])] },
      { id: 'r2', role: 'assistant', content: 'Cleared.', createdAt: '', status: 'done', toolCalls: [list('t2', [])] },
    ];
    const el = await mountReplies(messages);
    expect(cards(el)).toHaveLength(1);
    expect(runLines(el).at(-1)!.textContent).toContain('Cleared the task list');
  });

  it('draws a call whose arguments are still arriving neither as a card nor as a step, then settles on one', async () => {
    const first = list('t1', ['pending', 'pending']);
    const message = ref<ChatMessage>({
      id: 'r1', role: 'assistant', content: '', createdAt: '', status: 'streaming', isStreaming: true,
      toolCalls: [{ id: 't1', name: 'TodoWrite', status: 'running', textOffset: 0, input: '{"todos":[{"content":"Task 1"' }],
    });
    const el = await mount(() => h(TThreadMessage, { message: message.value }), { messages: [message.value] });
    expect(cards(el)).toHaveLength(0);
    expect(steps(el)).toHaveLength(0);
    expect(el.textContent).not.toContain('Updated tasks');

    // Its arguments arrived but it has not finished: still undecided, even though it now reads as an update of nothing
    message.value = { ...message.value, toolCalls: [{ ...first, status: 'running' }] };
    await settle();
    expect(cards(el)).toHaveLength(0);
    expect(el.textContent).not.toContain('Updated tasks');

    message.value = { ...message.value, toolCalls: [first] };
    await settle();
    expect(cards(el)).toHaveLength(1);
  });

  it('docks "Tasks 0/5" above the composer and follows the count, in the items\' in-progress words', async () => {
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
    expect(el.querySelector('.t-task-checklist__item.is-in_progress')!.textContent).toContain('Doing task 3');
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

  async function mountTwoLists(second: ToolCallInfo): Promise<HTMLElement> {
    return mountReplies([
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [named('t1', [['Old 1', 'completed'], ['Old 2', 'pending'], ['Old 3', 'pending']])] },
      { id: 'r2', role: 'assistant', content: 'Replanned.', createdAt: '', status: 'done', toolCalls: [second] },
    ]);
  }

  it('shows a replaced list as a card of its own, whole, without the old items; the old card keeps its last state', async () => {
    const el = await mountTwoLists(named('t2', [['New 1', 'in_progress'], ['New 2', 'pending']]));
    expect(cards(el)).toHaveLength(2);
    const [old, inline] = cards(el) as [Element, Element];
    expect(inline.querySelector('.t-task-list-call__title')!.textContent).toBe('Tasks 0/2');
    expect(rows(inline)).toEqual(['In progressNew 1', 'To doNew 2']);
    expect(inline.querySelector('[data-task-removed-fold]')).toBeNull();
    expect(inline.querySelector('.t-task-list-call__toggle')).toBeNull();
    expect(inline.textContent).not.toContain('Added');
    expect(rows(old)).toEqual(['DoneOld 1', 'To doOld 2', 'To doOld 3']);
  });

  it('lists each removed item of an ordinary update in its step, with no fold and no card', async () => {
    const el = await mountTwoLists(named('t2', [['Old 1', 'completed'], ['Old 2', 'in_progress'], ['New 1', 'pending']]));
    expect(cards(el)).toHaveLength(1);
    runLines(el).at(-1)!.click();
    await settle();
    const [step] = steps(el);
    expect(step!.querySelector('[data-task-removed-fold]')).toBeNull();
    expect(rows(step!)).toEqual(['StartedOld 2', 'AddedNew 1', 'RemovedOld 3']);
  });

  it('never turns the item in progress inline, even while the reply streams', async () => {
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Working.', createdAt: '', status: 'streaming', isStreaming: true, toolCalls: [list('t1', ['completed', 'in_progress'])] };
    const el = await mount(() => h(TThreadMessage, { message }), { messages: [message] });
    expect(el.querySelector('[data-task-list] .t-task-checklist__item.is-in_progress')).not.toBeNull();
    expect(el.querySelector('[data-task-list] .t-task-checklist.is-running')).toBeNull();
    expect(el.querySelector('[data-task-list] .is-in_progress [data-icon]')!.getAttribute('data-icon')).toBe('lucide:circle-dot');
  });

  /** Replies drawn from a live message list, with the conversation's task lists following it, as `TChatApp` does. */
  async function mountLive(messages: Ref<ChatMessage[]>): Promise<HTMLElement> {
    host = document.createElement('div');
    document.body.appendChild(host);
    app = createApp(defineComponent({
      setup() {
        provideChatRenderContext({ toolRenderers: {} });
        provideTaskListHistory(computed(() => taskListHistory(messages.value)));
        return () => h('div', messages.value.map((message) => h(TThreadMessage, { message, key: message.id })));
      },
    }));
    app.mount(host);
    await settle();
    return host;
  }
  const title = (card: Element) => card.querySelector('.t-task-list-call__title')!.textContent;

  it('moves the card with each update of its list in the same reply, live while it streams, and not before a call finished', async () => {
    const statuses = (done: number) => Array.from({ length: 10 }, (_, i) => (i < done ? 'completed' : i === done ? 'in_progress' : 'pending'));
    const reply = (calls: ToolCallInfo[], streaming = true): ChatMessage => ({
      id: 'r1', role: 'assistant', content: '', createdAt: '', toolCalls: calls,
      ...(streaming ? { status: 'streaming' as const, isStreaming: true } : { status: 'done' as const }),
    });
    const messages = ref<ChatMessage[]>([reply([list('t1', statuses(2))])]);
    const el = await mountLive(messages);
    expect(cards(el)).toHaveLength(1);
    expect(title(cards(el)[0]!)).toBe('Tasks 2/10');
    expect(el.textContent).not.toContain('Added');

    // An update still arriving does not move it
    messages.value = [reply([list('t1', statuses(2)), { ...list('t2', statuses(5)), status: 'running' }])];
    await settle();
    expect(title(cards(el)[0]!)).toBe('Tasks 2/10');

    messages.value = [reply([list('t1', statuses(2)), list('t2', statuses(5))])];
    await settle();
    expect(cards(el)).toHaveLength(1);
    expect(title(cards(el)[0]!)).toBe('Tasks 5/10');
    expect(rows(cards(el)[0]!)).toHaveLength(10);

    // A failed call and a sub-agent's call leave it where it is
    messages.value = [reply([
      list('t1', statuses(2)), list('t2', statuses(5)),
      { ...list('t3', statuses(9)), status: 'failed', isSuccess: false }, { ...list('t4', statuses(9)), parentId: 'agent' },
    ], false)];
    await settle();
    expect(title(cards(el)[0]!)).toBe('Tasks 5/10');
    // ...and keep their own cards of what they wrote
    expect(cards(el)).toHaveLength(3);
    expect(cards(el).filter((card) => card.hasAttribute('data-task-list-card'))).toHaveLength(1);
  });

  it('moves the card of an earlier reply with an update in a later one, renamed and dropped items included', async () => {
    const messages = ref<ChatMessage[]>([
      { id: 'r1', role: 'assistant', content: 'Planned.', createdAt: '', status: 'done', toolCalls: [named('t1', [['Read', 'pending'], ['Fix', 'pending'], ['Test', 'pending']])] },
    ]);
    const el = await mountLive(messages);
    messages.value = [
      ...messages.value,
      { id: 'q', role: 'user', content: 'go on', createdAt: '' },
      { id: 'r2', role: 'assistant', content: 'Working.', createdAt: '', status: 'done', toolCalls: [named('t2', [['Read', 'completed'], ['Fix the parser', 'in_progress']])] },
    ];
    await settle();
    expect(cards(el)).toHaveLength(1);
    expect(title(cards(el)[0]!)).toBe('Tasks 1/2');
    expect(rows(cards(el)[0]!)).toEqual(['DoneRead', 'In progressFix the parser']);
    // The update itself is still a quiet step
    expect(runLines(el).at(-1)!.textContent).toContain('Updated tasks');
  });

  it('freezes the card when the list is emptied or replaced; a replacement gets its own card that follows', async () => {
    const messages = ref<ChatMessage[]>([
      { id: 'r1', role: 'assistant', content: '', createdAt: '', status: 'done', toolCalls: [named('t1', [['A', 'completed'], ['B', 'in_progress']])] },
    ]);
    const el = await mountLive(messages);
    messages.value = [...messages.value, { id: 'r2', role: 'assistant', content: '', createdAt: '', status: 'done', toolCalls: [named('t2', [])] }];
    await settle();
    expect(cards(el)).toHaveLength(1);
    expect(title(cards(el)[0]!)).toBe('Tasks 1/2');

    messages.value = [
      ...messages.value,
      { id: 'r3', role: 'assistant', content: '', createdAt: '', status: 'done', toolCalls: [named('t3', [['X', 'in_progress'], ['Y', 'pending']]), named('t4', [['X', 'completed'], ['Y', 'in_progress']])] },
    ];
    await settle();
    expect(cards(el)).toHaveLength(2);
    expect(title(cards(el)[0]!)).toBe('Tasks 1/2');
    expect(rows(cards(el)[0]!)).toEqual(['DoneA', 'In progressB']);
    expect(title(cards(el)[1]!)).toBe('Tasks 1/2');
    expect(rows(cards(el)[1]!)).toEqual(['DoneX', 'In progressY']);
  });

  it('does not turn the item in progress in a reply that has ended', async () => {
    const message: ChatMessage = { id: 'r1', role: 'assistant', content: 'Stopped.', createdAt: '', status: 'done', toolCalls: [list('t1', ['completed', 'in_progress'])] };
    const el = await mount(() => h(TThreadMessage, { message }), { messages: [message] });
    expect(el.querySelector('[data-task-list] .t-task-checklist__item.is-in_progress')).not.toBeNull();
    expect(el.querySelector('[data-task-list] .t-task-checklist.is-running')).toBeNull();
    expect(el.querySelector('[data-task-list] .is-in_progress [data-icon]')!.getAttribute('data-icon')).toBe('lucide:circle-dot');
  });
});
