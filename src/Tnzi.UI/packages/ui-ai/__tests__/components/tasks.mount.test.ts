/**
 * Tasks of an external CLI agent mounted for real: sub-agents and background commands counted in their run's line
 * and listed when it opens; a sub-agent's own view (in a panel, or in place where there is none); the side panel's
 * list with elapsed time, Stop and the finished ones folded; the run line's images (preview on hover, viewer on click,
 * arrow keys and Escape, a tap opening the viewer at once) and its line counts; and `TChatApp` opening its side panel
 * on a sub-agent and putting it back.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, reactive, type App } from 'vue';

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
const { default: TTaskPanel } = await import('../../src/components/reasoning/TTaskPanel.vue');
const { default: TTaskIndicator } = await import('../../src/components/reasoning/TTaskIndicator.vue');
const { default: TBackgroundTasks } = await import('../../src/components/reasoning/TBackgroundTasks.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { createSubAgentView, provideSubAgentView } = await import('../../src/components/reasoning/sub-agent-view');
const { provideChatRenderContext } = await import('../../src/components/chat/chat-render-context');
const { createAiI18n } = await import('../../src/i18n/index');
const { en } = await import('../../src/locales/en');
const { zhCn } = await import('../../src/locales/zh-cn');

import type { ToolRendererMap } from '../../src/components/chat/chat-render-context';
import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat';
import type { SubAgentView } from '../../src/components/reasoning/sub-agent-view';
import type { AiLocaleMessages } from '../../src/locales/en';
import type { ExternalTask } from '../../src/headless/external-tasks';

let app: App | null = null;
let host: HTMLElement | null = null;

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
});

interface MountOptions {
  locale?: AiLocaleMessages;
  view?: SubAgentView;
  resolve?: (id: string) => Promise<string | null>;
  renderers?: ToolRendererMap;
  slots?: Record<string, (scope: never) => unknown>;
}

async function mount(component: unknown, props: () => Record<string, unknown>, options: MountOptions = {}): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({
    setup() {
      if (options.locale) createAiI18n(options.locale);
      if (options.view) provideSubAgentView(options.view);
      if (options.resolve) provideChatRenderContext({ toolRenderers: options.renderers ?? {}, resolveAttachmentUrl: options.resolve });
      return () => h(component as never, props(), options.slots);
    },
  }));
  app.mount(host);
  await settle();
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const lead = 'Starting.';
const bg = (id: string, status: string, description: string, patch: Partial<NonNullable<ToolCallInfo['task']>> = {}): ToolCallInfo => ({
  id, name: 'Bash', status: 'completed', textOffset: lead.length,
  input: { command: `pnpm ${id}`, run_in_background: true },
  task: { taskId: `t-${id}`, kind: 'command', background: true, status, description, ...patch },
});
const agent = (id: string, patch: Partial<NonNullable<ToolCallInfo['task']>> = {}, call: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id, name: 'Agent', status: 'completed', textOffset: lead.length, ...call,
  task: { taskId: `t-${id}`, kind: 'agent', status: 'running', description: `Agent ${id}`, steps: [], ...patch },
});
const read = (id: string, parentId?: string, image?: string): ToolCallInfo => ({
  id, name: 'Read', status: 'completed',
  ...(parentId ? { parentId } : { textOffset: lead.length }),
  input: { file_path: `/w/${id}.png` },
  result: image ? [{ type: 'image', mediaType: 'image/png', attachmentId: image }] : [{ type: 'text', text: 'ok' }],
});

const PROMPT = 'Find every reader. '.repeat(30).trim();
const outer = agent('a1', {
  agentType: 'Explore', model: 'claude-haiku-5-5', prompt: PROMPT, startedAt: '2026-11-09T15:00:00Z', toolUseCount: 2,
  activity: 'Reading the adapter', result: 'Found **two** readers.',
  steps: [{ type: 'text', text: 'Looking around.' }, { type: 'tool', toolCallId: 'r1' }, { type: 'tool', toolCallId: 'a2' }],
});
const nested = agent('a2', { description: 'Nested survey', status: 'completed', durationMs: 3_000, result: 'Nested report.' }, { parentId: 'a1', textOffset: null });

const answer = (toolCalls: ToolCallInfo[], patch: Partial<ChatMessage> = {}): ChatMessage => ({
  id: 'm1', role: 'assistant', createdAt: '2026-11-09T15:00:00Z', content: `${lead}\n\nDone.`, status: 'done', toolCalls, ...patch,
});

const runLine = (el: HTMLElement, i = 0) => el.querySelectorAll<HTMLButtonElement>('.t-tool-run__line')[i]!;
const lineText = (el: HTMLElement, i = 0) => (runLine(el, i).querySelector('.t-tool-run__label')?.textContent ?? '').trim();

describe('tasks in a run', () => {
  it('are counted in the run’s line, and listed in their own rows once it opens', async () => {
    const el = await mount(TThreadMessage, () => ({
      message: answer([bg('b1', 'completed', 'Unit tests'), bg('b2', 'completed', 'Lint'), bg('b3', 'running', 'Watch'), outer, read('r1', 'a1'), nested]),
    }));

    expect(lineText(el)).toBe('Finished 2 background commands, a background command running, an agent running');
    expect(el.querySelectorAll('.t-tool-run__line')).toHaveLength(1);

    runLine(el).click();
    await settle();
    expect(el.querySelectorAll('[data-sub-agent-step]')).toHaveLength(1);
    const commands = Array.from(el.querySelectorAll('.t-background-command'));
    expect(commands.map((c) => c.className)).toEqual([
      expect.stringContaining('is-completed'), expect.stringContaining('is-completed'), expect.stringContaining('is-running'),
    ]);
    expect(commands[2]!.querySelector('.t-background-command__title')?.textContent).toBe('Watch');
  });

  it('open a sub-agent in place where no panel shows it', async () => {
    const el = await mount(TThreadMessage, () => ({ message: answer([outer, read('r1', 'a1'), nested]) }));
    runLine(el).click();
    await settle();

    const row = el.querySelector<HTMLButtonElement>('[data-sub-agent-step]')!;
    expect(row.getAttribute('aria-expanded')).toBe('false');
    row.click();
    await settle();
    await vi.dynamicImportSettled();
    await settle();

    expect(row.getAttribute('aria-expanded')).toBe('true');
    const inline = el.querySelector('.t-task-panel.is-embedded')!;
    expect(inline.textContent).toContain('Looking around.');
    expect(inline.querySelector('.t-task-panel__header')).toBeNull();
    expect(inline.querySelector('.t-task-panel__meta')).toBeNull();
  });

  it('open a sub-agent in the panel the view places', async () => {
    const view = createSubAgentView({ panel: () => true });
    const el = await mount(TThreadMessage, () => ({ message: answer([outer, read('r1', 'a1')]) }), { view });
    runLine(el).click();
    await settle();

    el.querySelector<HTMLButtonElement>('[data-sub-agent-step]')!.click();
    await settle();

    expect(view.current.value).toBe('a1');
    expect(el.querySelector('.t-task-panel')).toBeNull();
    expect(el.querySelector('[data-sub-agent-step]')?.getAttribute('aria-pressed')).toBe('true');
  });

  it('open a background command in the panel the view places, else in place with its command line', async () => {
    const view = createSubAgentView({ panel: () => true });
    const el = await mount(TThreadMessage, () => ({ message: answer([bg('b3', 'running', 'Watch')]) }), { view });
    runLine(el).click();
    await settle();
    el.querySelector<HTMLButtonElement>('.t-background-command__row')!.click();
    await settle();
    expect(view.current.value).toBe('b3');
    expect(el.querySelector('.t-background-command')?.classList.contains('is-current')).toBe(true);

    app?.unmount();
    const inPlace = await mount(TThreadMessage, () => ({ message: answer([bg('b1', 'completed', 'Unit tests', { result: 'Background command "Unit tests" completed (exit code 0)' })]) }));
    runLine(inPlace).click();
    await settle();
    inPlace.querySelector<HTMLButtonElement>('.t-background-command__row')!.click();
    await settle();
    await vi.dynamicImportSettled();
    await settle();
    expect(inPlace.querySelector('.t-task-panel.is-embedded .t-task-panel__command')?.textContent).toBe('pnpm b1');
    expect(inPlace.querySelector('.t-task-panel__exit')?.textContent).toBe('Exit code 0');
  });
});

describe('a task’s own panel', () => {
  const messages = [answer([outer, read('r1', 'a1'), nested])];

  it('puts what the sub-agent does now first, then its report, its steps and its folded instructions', async () => {
    const view = createSubAgentView({ stopTask: () => async () => true });
    view.open('a1');
    const el = await mount(TTaskPanel, () => ({ messages }), { view });

    expect(el.querySelector('.t-task-panel__title')?.textContent).toBe('Agent a1');
    expect(el.querySelector('.t-task-panel__pill')?.textContent).toContain(en.tasks.running);
    expect(el.querySelector('.t-task-panel__now')?.textContent?.trim()).toBe('Reading the adapter');
    const meta = el.querySelector('.t-task-panel__meta')?.textContent ?? '';
    expect(meta).toContain(`${en.tasks.agent} · Explore · claude-haiku-5-5 · 2 tool calls`);

    // The order of the sections: report, steps, instructions
    const headings = Array.from(el.querySelectorAll('.t-task-panel__heading')).map((h) => h.textContent);
    expect(headings).toEqual([en.tasks.result, en.tasks.steps, en.tasks.prompt]);
    expect(el.querySelector('.t-task-panel__report strong')?.textContent).toBe('two');

    const steps = el.querySelector('.t-task-panel__steps')!;
    expect(steps.querySelector('.t-task-panel__text-step')?.textContent).toBe('Looking around.');
    expect(steps.querySelectorAll('.t-tool-step')).toHaveLength(1);
    expect(steps.querySelector('.t-tool-run')).toBeNull();
    expect(steps.querySelector('[data-sub-agent-step]')?.textContent).toContain('Nested survey');

    const prompt = el.querySelector('.t-task-panel__prompt-text')!;
    expect(prompt.classList.contains('is-folded')).toBe(true);
    const more = Array.from(el.querySelectorAll<HTMLButtonElement>('.t-task-panel__more')).find((b) => b.textContent?.trim() === en.tasks.showMore)!;
    more.click();
    await settle();
    expect(prompt.classList.contains('is-folded')).toBe(false);
    expect(more.getAttribute('aria-expanded')).toBe('true');

    // The steps fold away
    const toggle = el.querySelector<HTMLButtonElement>('.t-task-panel__toggle')!;
    toggle.click();
    await settle();
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect((el.querySelector('.t-task-panel__steps') as HTMLElement).style.display).toBe('none');
  });

  it('stops the task, says it is stopping, and closes', async () => {
    let resolveStop: (ok: boolean) => void = () => {};
    const stopTask = vi.fn(() => new Promise<boolean>((r) => (resolveStop = r)));
    const view = createSubAgentView({ stopTask: () => stopTask });
    view.open('a1');
    const onClose = vi.fn();
    const el = await mount(TTaskPanel, () => ({ messages, onClose }), { view });

    const stop = el.querySelector<HTMLButtonElement>('.t-task-panel__stop')!;
    expect(stop.getAttribute('aria-label')).toBe('Stop Agent a1');
    stop.click();
    await settle();
    expect(stopTask).toHaveBeenCalledWith('t-a1');
    expect(stop.disabled).toBe(true);
    expect(stop.textContent).toContain(en.tasks.stopping);
    resolveStop(true);
    await settle();

    el.querySelector<HTMLButtonElement>(`.t-task-panel__header button[aria-label="${en.tasks.close}"]`)!.click();
    await settle();
    expect(view.current.value).toBeNull();
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('shows each step on a line of its own, by its own outcome', async () => {
    const working = agent('a3', { steps: [{ type: 'tool', toolCallId: 'r3' }, { type: 'tool', toolCallId: 'r4' }] });
    const failedRead: ToolCallInfo = { ...read('r4', 'a3'), status: 'failed', error: 'No such file' };
    const view = createSubAgentView({ panel: () => true });
    view.open('a3');
    const state = reactive({ calls: [working, read('r3', 'a3'), failedRead] as ToolCallInfo[] });
    const el = await mount(TTaskPanel, () => ({ messages: [answer(state.calls)] }), { view });

    const stateOf = (step: Element) => ['running', 'completed', 'failed', 'pending'].find((name) => step.classList.contains(`t-tool-step--${name}`));
    const lines = () => Array.from(el.querySelectorAll('.t-task-panel__steps .t-tool-step'));
    expect(lines().map(stateOf)).toEqual(['completed', 'failed']);
    expect(el.querySelector('.t-task-panel__now')?.textContent?.trim()).toBe(en.tasks.working);
    expect(el.querySelector('.t-task-panel__note')?.textContent).toBe(en.tasks.reportPending);

    state.calls = [
      { ...working, task: { ...working.task!, steps: [...working.task!.steps!, { type: 'tool', toolCallId: 'r5' }] } },
      read('r3', 'a3'), failedRead, { ...read('r5', 'a3'), status: 'running', result: undefined },
    ];
    await settle();
    expect(lines().map(stateOf)).toEqual(['completed', 'failed', 'running']);
  });

  it('folds a long timeline to its latest steps', async () => {
    const ids = Array.from({ length: 11 }, (_, i) => `s${i}`);
    const busy = agent('a4', { steps: ids.map((id) => ({ type: 'tool', toolCallId: id })) });
    const view = createSubAgentView();
    view.open('a4');
    const el = await mount(TTaskPanel, () => ({ messages: [answer([busy, ...ids.map((id) => read(id, 'a4'))])] }), { view });

    expect(el.querySelectorAll('.t-task-panel__steps .t-tool-step')).toHaveLength(8);
    const earlier = el.querySelector<HTMLButtonElement>('.t-task-panel__steps .t-task-panel__more')!;
    expect(earlier.textContent?.trim()).toBe('Show 3 earlier steps');
    expect(el.querySelector('.t-task-panel__count')?.textContent).toBe('11');
    earlier.click();
    await settle();
    expect(el.querySelectorAll('.t-task-panel__steps .t-tool-step')).toHaveLength(11);
  });

  it('opens a nested sub-agent with a way back, and says its steps are not streamed', async () => {
    const view = createSubAgentView({ panel: () => true });
    view.open('a1');
    const el = await mount(TTaskPanel, () => ({ messages }), { view });

    el.querySelector<HTMLButtonElement>('.t-task-panel__steps [data-sub-agent-step]')!.click();
    await settle();
    expect(view.current.value).toBe('a2');
    expect(el.querySelector('.t-task-panel__title')?.textContent).toBe('Nested survey');
    expect(el.querySelector('.t-task-panel__note')?.textContent).toBe(en.tasks.nestedSteps);
    expect(el.querySelector('.t-task-panel__stop')).toBeNull();

    el.querySelector<HTMLButtonElement>(`button[aria-label="${en.tasks.back}"]`)!.click();
    await settle();
    expect(view.current.value).toBe('a1');
  });

  it('shows a background command: its command line, then its exit code and how it ended', async () => {
    const view = createSubAgentView({ stopTask: () => async () => true });
    const state = reactive({ calls: [bg('b9', 'running', 'Build dependents', { startedAt: '2026-11-09T15:00:00Z' })] as ToolCallInfo[] });
    view.open('b9');
    const el = await mount(TTaskPanel, () => ({ messages: [answer(state.calls)] }), { view });

    expect(el.querySelector('.t-task-panel__title')?.textContent).toBe('Build dependents');
    expect(el.querySelector('.t-task-panel__now')?.textContent?.trim()).toBe(en.tasks.runningInBackground);
    expect(el.querySelector('.t-task-panel__meta')?.textContent).toMatch(new RegExp(`^${en.tasks.command}`));
    expect(el.querySelector('.t-task-panel__command')?.textContent).toBe('pnpm b9');
    expect(el.querySelector('.t-task-panel__stop')).not.toBeNull();
    expect(el.querySelector('.t-task-panel__toggle')).toBeNull();

    state.calls = [bg('b9', 'failed', 'Build dependents', { durationMs: 61_000, result: 'Background command "Build dependents" failed (exit code 1)' })];
    await settle();
    expect(el.querySelector('.t-task-panel__now')).toBeNull();
    expect(el.querySelector('.t-task-panel__pill')?.textContent).toContain(en.tasks.failed);
    const exit = el.querySelector('.t-task-panel__exit')!;
    expect(exit.textContent).toBe('Exit code 1');
    expect(exit.classList.contains('is-bad')).toBe(true);
    expect(el.querySelector('.t-task-panel__outcome-text')?.textContent).toContain('failed (exit code 1)');
  });
});

describe('the side panel’s list of background tasks', () => {
  const conversation = (): ChatMessage[] => [
    answer([
      bg('b1', 'completed', 'Unit tests', { durationMs: 52_000 }),
      bg('b2', 'failed', 'Lint', { durationMs: 9_000 }),
      { ...outer, task: { ...outer.task!, startedAt: '2026-11-09T15:00:00Z', durationMs: null } },
      bg('b3', 'running', 'Watch', { startedAt: '2026-11-09T15:04:00Z' }),
    ]),
  ];

  it('lists what runs in two lines, with its time and a Stop square, and folds the finished ones', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    vi.setSystemTime(new Date('2026-11-09T15:06:18Z'));
    const stopTask = vi.fn(async () => true);
    const view = createSubAgentView({ stopTask: () => stopTask });
    const el = await mount(TBackgroundTasks, () => ({ messages: conversation() }), { view });

    expect(el.querySelector('.t-background-tasks__title')?.textContent).toBe(en.tasks.listTitle);
    const rows = Array.from(el.querySelectorAll('.t-task-row.is-running'));
    expect(rows.map((r) => r.querySelector('.t-task-row__title')?.textContent)).toEqual(['Agent a1', 'Watch']);
    expect(rows.map((r) => r.querySelector('.t-task-row__time')?.textContent)).toEqual(['6m', '2m']);
    expect(rows.map((r) => r.querySelector('.t-task-row__detail')?.textContent)).toEqual([
      `${en.tasks.agent} · Explore · Reading the adapter`,
      `${en.tasks.command} · pnpm b3`,
    ]);
    expect(rows[0]!.querySelector('[data-icon="lucide:bot"]')).not.toBeNull();
    expect(rows[1]!.querySelector('[data-icon="lucide:terminal"]')).not.toBeNull();

    const toggle = el.querySelector<HTMLButtonElement>('.t-background-tasks__toggle')!;
    expect(toggle.textContent?.trim()).toBe('2 finished');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    await settle();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    const done = Array.from(el.querySelectorAll('.t-task-row:not(.is-running)'));
    expect(done.map((r) => r.querySelector('.t-task-row__time')?.textContent)).toEqual(['52s', '9s']);
    expect(done.map((r) => r.querySelector('.t-task-row__detail')?.textContent)).toEqual([
      `${en.tasks.completed} · ${en.tasks.command}`,
      `${en.tasks.failed} · ${en.tasks.command}`,
    ]);
    expect(done[1]!.querySelector('[data-icon="lucide:x"]')).not.toBeNull();

    el.querySelectorAll<HTMLButtonElement>('.t-task-row__stop')[1]!.click();
    await settle();
    expect(stopTask).toHaveBeenCalledWith('t-b3');

    rows[0]!.querySelector<HTMLButtonElement>('[data-task-row]')!.click();
    await settle();
    expect(view.current.value).toBe('a1');
  });

  it('opens a background command’s view too', async () => {
    const view = createSubAgentView();
    const onSelect = vi.fn();
    const el = await mount(TBackgroundTasks, () => ({ messages: conversation(), onSelect }), { view });

    const watch = Array.from(el.querySelectorAll('.t-task-row')).find((r) => r.querySelector('.t-task-row__title')?.textContent === 'Watch')!;
    watch.querySelector<HTMLButtonElement>('[data-task-row]')!.click();
    await settle();
    expect(view.current.value).toBe('b3');
    expect(onSelect).toHaveBeenCalledWith(expect.objectContaining({ id: 'b3', kind: 'command' }));
  });

  it('speaks the interface language, and offers no Stop without a way to stop', async () => {
    const el = await mount(TBackgroundTasks, () => ({ messages: conversation() }), { locale: zhCn });

    expect(el.querySelector('.t-background-tasks__title')?.textContent).toBe('任务');
    expect(el.querySelector('.t-background-tasks__toggle')?.textContent?.trim()).toBe('2 个已结束');
    expect(el.querySelector('.t-task-row__stop')).toBeNull();
  });
});

describe('the composer’s task indicator', () => {
  const conversation = (): ChatMessage[] => [
    answer([
      bg('b1', 'completed', 'Unit tests', { durationMs: 52_000 }),
      agent('a1', { activity: 'Reading the adapter', startedAt: '2026-11-09T15:00:00Z' }),
      bg('b3', 'running', 'Watch', { startedAt: '2026-11-09T15:04:00Z' }),
    ]),
  ];

  it('draws nothing while the conversation has no task', async () => {
    const el = await mount(TTaskIndicator, () => ({ messages: [answer([read('r1')])] }));
    expect(el.querySelector('[data-task-indicator]')).toBeNull();
  });

  it('counts what runs, opens a panel of it, and opens a task’s view from its row', async () => {
    const view = createSubAgentView({ stopTask: () => async () => true });
    const onViewAll = vi.fn();
    const el = await mount(TTaskIndicator, () => ({ messages: conversation(), viewAll: true, onViewAll }), { view });

    const trigger = el.querySelector<HTMLButtonElement>('[data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')?.textContent).toBe('1 command · 1 sub-agent');
    expect(trigger.getAttribute('aria-label')).toBe('1 command · 1 sub-agent');
    trigger.click();
    await settle();

    const panel = el.querySelector('.t-task-indicator__panel')!;
    expect(Array.from(panel.querySelectorAll('.t-task-row')).map((r) => r.querySelector('.t-task-row__title')?.textContent)).toEqual(['Agent a1', 'Watch']);
    expect(panel.querySelectorAll('.t-task-row__stop')).toHaveLength(2);
    expect(panel.querySelector('.t-task-indicator__toggle')?.textContent?.trim()).toBe('1 finished');

    panel.querySelectorAll<HTMLButtonElement>('[data-task-row]')[1]!.click();
    await settle();
    expect(view.current.value).toBe('b3');
    expect(el.querySelector('.t-task-indicator__panel')).toBeNull();

    trigger.click();
    await settle();
    el.querySelector<HTMLButtonElement>('.t-task-indicator__all')!.click();
    await settle();
    expect(onViewAll).toHaveBeenCalledOnce();
  });

  it('opens on a mouse resting on it without taking focus, stays while the pointer moves into it, and a touch does not', async () => {
    vi.useFakeTimers();
    try {
      const view = createSubAgentView({ stopTask: () => async () => true });
      const el = await mount(TTaskIndicator, () => ({ messages: conversation() }), { view });
      const root = el.querySelector<HTMLElement>('.t-popover-root')!;
      const panel = () => el.querySelector('.t-task-indicator__panel');
      const composer = document.createElement('textarea');
      document.body.appendChild(composer);
      composer.focus();

      root.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'touch' }));
      vi.advanceTimersByTime(1000);
      await settle();
      expect(panel()).toBeNull();

      root.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
      await settle();
      expect(panel()).toBeNull();
      vi.advanceTimersByTime(200);
      await settle();
      vi.advanceTimersByTime(50);
      expect(panel()).not.toBeNull();
      expect(document.activeElement).toBe(composer);

      /* Across the gap into the panel: left, then back within the grace period. */
      root.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }));
      vi.advanceTimersByTime(100);
      root.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
      vi.advanceTimersByTime(1000);
      await settle();
      expect(panel()).not.toBeNull();

      panel()!.querySelectorAll<HTMLButtonElement>('[data-task-row]')[0]!.click();
      await settle();
      expect(view.current.value).toBe('a1');
      expect(panel()).toBeNull();

      /* Leaving both closes it after the grace period. */
      root.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
      vi.advanceTimersByTime(200);
      await settle();
      expect(panel()).not.toBeNull();
      root.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }));
      vi.advanceTimersByTime(400);
      await settle();
      expect(panel()).toBeNull();
    } finally {
      vi.useRealTimers();
    }
  });

  it('says nothing runs once all have finished, and lists the finished ones on demand', async () => {
    const el = await mount(TTaskIndicator, () => ({ messages: [answer([bg('b1', 'completed', 'Unit tests', { durationMs: 52_000 })])] }), { locale: zhCn });
    const trigger = el.querySelector<HTMLButtonElement>('[data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')).toBeNull();
    expect(trigger.getAttribute('aria-label')).toBe('任务');
    trigger.click();
    await settle();
    expect(el.querySelector('.t-task-indicator__summary')?.textContent).toBe('没有在运行的任务');
    expect(el.querySelector('.t-task-indicator__all')).toBeNull();
    el.querySelector<HTMLButtonElement>('.t-task-indicator__toggle')!.click();
    await settle();
    expect(el.querySelector('.t-task-indicator__panel .t-task-row__title')?.textContent).toBe('Unit tests');
  });
});

describe('outside tasks (delegated messages) in the task lists', () => {
  const NOW = Date.parse('2026-12-11T17:00:00Z');
  const ago = (minutes: number) => new Date(NOW - minutes * 60_000).toISOString();
  const delegate = (id: string, status: ExternalTask['status'], minutes: number, extra: Partial<ExternalTask> = {}): ExternalTask => ({
    id, kind: 'delegate', name: `Session ${id}`, title: `Task ${id}`, status, changedAt: ago(minutes), ...extra,
  });
  const delegates = (): ExternalTask[] => [
    delegate('run', 'running', 2, { stoppable: true }),
    delegate('fail', 'failed', 30, { reason: 'Session closed' }),
    delegate('pending', 'pending', 1),
    delegate('await', 'awaiting', 10, { href: '/code/s2' }),
    delegate('stale', 'failed', 5 * 60),
  ];
  const titles = (el: Element) => Array.from(el.querySelectorAll('.t-external-row__title')).map((n) => n.textContent);

  afterEach(() => vi.useRealTimers());

  it('counts delegates apart from the run’s tasks on the chip, in either language', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const el = await mount(TTaskIndicator, () => ({
      messages: [answer([bg('b3', 'running', 'Watch', { startedAt: ago(4) })])],
      externalTasks: delegates(),
    }), { locale: zhCn });
    const trigger = el.querySelector<HTMLButtonElement>('[data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')?.textContent).toBe('4 个委托 · 1 个命令');
    expect(trigger.classList.contains('is-attention')).toBe(true);
    expect(trigger.getAttribute('aria-label')).toBe('4 个委托 · 1 个命令, 2 项在等你');
  });

  it('shows with delegates alone, those that need the user first, and leaves out one past 4 hours', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const el = await mount(TTaskIndicator, () => ({ messages: [], externalTasks: delegates() }));
    const trigger = el.querySelector<HTMLButtonElement>('[data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')?.textContent).toBe('4 delegates');
    trigger.click();
    await settle();
    const panel = el.querySelector('.t-task-indicator__panel')!;
    expect(titles(panel)).toEqual(['Task await', 'Task fail', 'Task pending', 'Task run']);
    expect(panel.querySelectorAll('.t-external-row__detail')[1]?.textContent).toBe('Failed · Session fail · Session closed');
    expect(panel.querySelector('a[data-external-row]')?.getAttribute('href')).toBe('/code/s2');
  });

  it('opens the other side from a row, and Stop and Clear go to the product', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const onOpenExternal = vi.fn();
    const onStopExternal = vi.fn();
    const onDismissExternal = vi.fn();
    const onDismissAllExternal = vi.fn();
    const el = await mount(TTaskIndicator, () => ({
      messages: [], externalTasks: delegates(), onOpenExternal, onStopExternal, onDismissExternal, onDismissAllExternal,
    }));
    const open = async () => { el.querySelector<HTMLButtonElement>('[data-task-indicator]')!.click(); await settle(); };
    const rows = () => Array.from(el.querySelectorAll('.t-external-row'));

    await open();
    /* Stop only on the stoppable one under way; Clear on those that need the user or are settled. */
    expect(rows().map((r) => !!r.querySelector('[data-external-stop]'))).toEqual([false, false, false, true]);
    expect(rows().map((r) => !!r.querySelector('[data-external-dismiss]'))).toEqual([true, true, false, false]);

    rows()[3]!.querySelector<HTMLButtonElement>('[data-external-stop]')!.click();
    rows()[1]!.querySelector<HTMLButtonElement>('[data-external-dismiss]')!.click();
    el.querySelector<HTMLButtonElement>('[data-external-dismiss-all]')!.click();
    await settle();
    expect(onStopExternal).toHaveBeenCalledWith(expect.objectContaining({ id: 'run' }));
    expect(onDismissExternal).toHaveBeenCalledWith(expect.objectContaining({ id: 'fail' }));
    expect(onDismissAllExternal.mock.calls[0]![0].map((t: ExternalTask) => t.id)).toEqual(['await', 'fail']);

    /* A plain click on a link row is the product's to handle; a modified one is left to the browser. */
    const link = rows()[0]!.querySelector<HTMLAnchorElement>('a[data-external-row]')!;
    const modified = new MouseEvent('click', { bubbles: true, cancelable: true, ctrlKey: true });
    link.dispatchEvent(modified);
    expect(modified.defaultPrevented).toBe(false);
    expect(onOpenExternal).not.toHaveBeenCalled();
    const plain = new MouseEvent('click', { bubbles: true, cancelable: true });
    link.dispatchEvent(plain);
    await settle();
    expect(plain.defaultPrevented).toBe(true);
    expect(onOpenExternal).toHaveBeenCalledWith(expect.objectContaining({ id: 'await' }));
    expect(el.querySelector('.t-task-indicator__panel')).toBeNull();
  });

  it('shows the progress line, the outcome in place of the status, and the product’s own status word', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const el = await mount(TBackgroundTasks, () => ({
      messages: [],
      externalTasks: [
        delegate('prog', 'running', 20, { progress: { text: 'Running the migrations', at: ago(3) } }),
        delegate('blocked', 'answered', 5, { reason: 'ignored', outcome: { kind: 'blocked', note: 'Needs the staging password' } }),
        delegate('label', 'running', 1, { statusLabel: 'Reviewing' }),
      ],
    }));
    const rows = Array.from(el.querySelectorAll('.t-external-row'));
    /* Blocked needs the user: it comes first, in the warning tone, with the outcome's icon word and note. */
    expect(rows.map((r) => r.querySelector('.t-external-row__title')?.textContent)).toEqual(['Task blocked', 'Task label', 'Task prog']);
    expect(rows[0]!.classList.contains('is-attention')).toBe(true);
    expect(rows[0]!.classList.contains('is-tone-warning')).toBe(true);
    expect(rows[0]!.querySelector('.t-external-row__detail')?.textContent).toBe('Blocked · Session blocked · Needs the staging password');
    expect(rows[0]!.querySelector('.t-external-row__icon')?.getAttribute('aria-label')).toBe('Blocked');
    expect(rows[1]!.querySelector('.t-external-row__detail')?.textContent).toBe('Reviewing · Session label');
    const progress = rows[2]!.querySelector('[data-external-progress]');
    expect(progress?.querySelector('.t-external-row__progress-text')?.textContent).toBe('Running the migrations');
    expect(progress?.querySelector('.t-external-row__time')?.textContent).toBe('3m');
    expect(rows[0]!.querySelector('[data-external-progress]')).toBeNull();
  });

  it('lists them first in the side panel’s list, with the same events', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const onOpenExternal = vi.fn();
    const el = await mount(TBackgroundTasks, () => ({
      messages: [answer([bg('b3', 'running', 'Watch', { startedAt: ago(4) })])],
      externalTasks: delegates(),
      onOpenExternal,
    }));
    expect(el.querySelector('.t-background-tasks__empty')).toBeNull();
    expect(titles(el)).toEqual(['Task await', 'Task fail', 'Task pending', 'Task run']);
    const first = el.querySelector('.t-background-tasks__rows .t-external-row, .t-background-tasks__rows .t-task-row');
    expect(first?.classList.contains('t-external-row')).toBe(true);
    el.querySelectorAll<HTMLElement>('[data-external-row]')[2]!.click();
    expect(onOpenExternal).toHaveBeenCalledWith(expect.objectContaining({ id: 'pending' }));
  });

  it('passes TChatApp’s externalTasks to the composer’s indicator and its events out', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    const onDismissExternal = vi.fn();
    const el = await mount(TChatApp, () => ({
      sidebarStorageKey: null,
      asideStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't1',
      messages: [{ id: 'u1', role: 'user', content: 'go', createdAt: '2026-11-09T15:00:00Z' }],
      externalTasks: [delegate('fail', 'failed', 3)],
      onDismissExternal,
    }));
    const trigger = el.querySelector<HTMLButtonElement>('.t-thread-composer [data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')?.textContent).toBe('1 delegate');
    trigger.click();
    await settle();
    el.querySelector<HTMLButtonElement>('[data-external-dismiss]')!.click();
    expect(onDismissExternal).toHaveBeenCalledWith(expect.objectContaining({ id: 'fail' }));
  });
});

describe('the run line’s images and line counts', () => {
  const images: Record<string, string> = { 'img-1': 'data:image/png;base64,AAAA', 'img-2': 'data:image/png;base64,BBBB' };
  const resolve = async (id: string) => images[id] ?? null;
  const editCall: ToolCallInfo = {
    id: 'e1', name: 'Edit', status: 'completed', textOffset: lead.length,
    input: { file_path: '/w/a.ts', old_string: 'a\nb', new_string: 'a\nc\nd' },
  };

  it('shows the images and counts without opening the run', async () => {
    const el = await mount(TThreadMessage, () => ({ message: answer([read('r1', undefined, 'img-1'), editCall, read('r2', undefined, 'img-2')]) }), { resolve });

    expect(el.querySelector('.t-tool-run__added')?.textContent).toBe('+2');
    expect(el.querySelector('.t-tool-run__removed')?.textContent).toBe('-1');
    expect(el.querySelector('.t-tool-run__added')?.getAttribute('aria-label')).toBe('2 lines added');
    const thumbs = Array.from(el.querySelectorAll<HTMLButtonElement>('[data-run-image]'));
    expect(thumbs.map((t) => t.getAttribute('aria-label'))).toEqual(['Read a file · 1 of 2', 'Read a file · 2 of 2']);
    expect(thumbs.map((t) => t.querySelector('img')?.getAttribute('src'))).toEqual([images['img-1'], images['img-2']]);
    expect(el.querySelector('.t-tool-run__box')?.getAttribute('style')).toContain('display: none');
  });

  it('previews on hover, opens the viewer on a click, steps with the arrow keys and closes on Escape', async () => {
    const el = await mount(TThreadMessage, () => ({ message: answer([read('r1', undefined, 'img-1'), read('r2', undefined, 'img-2')]) }), { resolve });
    const thumbs = Array.from(el.querySelectorAll<HTMLButtonElement>('[data-run-image]'));

    thumbs[1]!.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
    await settle();
    const preview = document.querySelector('[data-run-image-preview]')!;
    expect(preview.querySelector('.t-run-images__source')?.textContent).toBe(en.tools.readFile);
    expect(preview.textContent).toContain('2 of 2');
    expect(preview.querySelector('img')?.getAttribute('src')).toBe(images['img-2']);

    thumbs[0]!.click();
    await settle();
    await vi.dynamicImportSettled();
    await settle();
    const viewer = document.querySelector<HTMLElement>('[data-image-viewer]')!;
    expect(viewer).not.toBeNull();
    expect(document.querySelector('[data-run-image-preview]')).toBeNull();
    expect(viewer.querySelector('img')?.getAttribute('src')).toBe(images['img-1']);

    viewer.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    await settle();
    expect(document.querySelector('[data-image-viewer] img')?.getAttribute('src')).toBe(images['img-2']);

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    viewer.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    expect(document.querySelector('[data-image-viewer]')).toBeNull();
  });

  it('names the step in the interface’s language, as the run lists it', async () => {
    const el = await mount(TThreadMessage, () => ({ message: answer([read('r1', undefined, 'img-1'), read('r2', undefined, 'img-2')]) }), { resolve, locale: zhCn });
    const thumbs = Array.from(el.querySelectorAll<HTMLButtonElement>('[data-run-image]'));

    thumbs[0]!.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
    await settle();

    const preview = document.querySelector('[data-run-image-preview]')!;
    expect(preview.querySelector('.t-run-images__source')?.textContent).toBe(zhCn.tools.readFile);
    expect(preview.textContent).not.toContain('Read');
    expect(thumbs[0]!.getAttribute('aria-label')).toBe(`${zhCn.tools.readFile} · 第 1 张，共 2 张`);
  });

  it('leaves out the images of a step whose renderer shows them itself, and keeps the others’', async () => {
    const shot = (id: string, image: string, label?: string): ToolCallInfo => ({
      id, name: 'mcp__desk__screenshot', status: 'completed', textOffset: lead.length,
      input: label ? { label } : {},
      result: [{ type: 'image', mediaType: 'image/png', attachmentId: image }],
    });
    const ShotCard = defineComponent({
      props: { toolCall: { type: Object, required: true }, streaming: Boolean },
      setup: (props) => () => h('div', { class: 'shot-card' }, (props.toolCall as ToolCallInfo).id ?? ''),
    });
    const thumbIds = (el: HTMLElement) =>
      Array.from(el.querySelectorAll<HTMLButtonElement>('[data-run-image] img')).map((img) => img.getAttribute('src'));

    const always = await mount(TThreadMessage, () => ({ message: answer([shot('s1', 'img-1'), read('r1', undefined, 'img-2')]) }), {
      resolve, renderers: { screenshot: { component: ShotCard, showsImages: true } },
    });
    expect(thumbIds(always)).toEqual([images['img-2']]);
    expect(always.querySelectorAll('[data-run-image]')[0]?.getAttribute('aria-label')).toBe('Read a file · 1 of 1');
    app?.unmount();
    host?.remove();

    // Per call: only a call that carries the card's own data keeps its images off the line
    const perCall = await mount(TThreadMessage, () => ({ message: answer([shot('s1', 'img-1', 'before'), shot('s2', 'img-2')]) }), {
      resolve, renderers: { screenshot: { component: ShotCard, showsImages: (call) => Boolean((call.input as { label?: string }).label) } },
    });
    expect(thumbIds(perCall)).toEqual([images['img-2']]);
    app?.unmount();
    host?.remove();

    // A renderer that says nothing keeps the default: every image at the line's end
    const plain = await mount(TThreadMessage, () => ({ message: answer([shot('s1', 'img-1'), shot('s2', 'img-2')]) }), {
      resolve, renderers: { screenshot: ShotCard },
    });
    expect(thumbIds(plain)).toEqual([images['img-1'], images['img-2']]);
  });

  it('shows no preview for a touch, where a tap opens the viewer', async () => {
    const el = await mount(TThreadMessage, () => ({ message: answer([read('r1', undefined, 'img-1')]) }), { resolve });
    const thumb = el.querySelector<HTMLButtonElement>('[data-run-image]')!;

    thumb.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'touch' }));
    await settle();
    expect(document.querySelector('[data-run-image-preview]')).toBeNull();

    thumb.click();
    await settle();
    await vi.dynamicImportSettled();
    await settle();
    expect(document.querySelector('[data-image-viewer]')).not.toBeNull();
  });
});

describe('TChatApp and a sub-agent', () => {
  it('opens its side panel on the sub-agent’s tab, and puts it back when the view closes', async () => {
    const state = reactive({ tab: '' });
    const el = await mount(TChatApp, () => ({
      sidebarStorageKey: null,
      asideStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't1',
      messages: [{ id: 'u1', role: 'user', content: 'go', createdAt: '2026-11-09T15:00:00Z' }, answer([outer, read('r1', 'a1')])],
      subAgentAside: 'sub-agent',
      asideDefaultTab: 'tasks',
      stopTask: null,
    }), {
      slots: {
        aside: ((scope: { tab: string }) => {
          state.tab = scope.tab;
          return scope.tab === 'sub-agent' ? h(TTaskPanel, { messages: [answer([outer, read('r1', 'a1')])] }) : h('div', { class: 'tasks-tab' });
        }) as never,
      },
    });

    expect(el.querySelector('.t-task-panel')).toBeNull();
    runLine(el).click();
    await settle();
    el.querySelector<HTMLButtonElement>('[data-sub-agent-step]')!.click();
    await settle();

    expect(state.tab).toBe('sub-agent');
    expect(el.querySelector('.t-task-panel__title')?.textContent).toBe('Agent a1');
    expect(el.querySelector('.t-task-panel__stop')).toBeNull();

    el.querySelector<HTMLButtonElement>(`.t-task-panel__header button[aria-label="${en.tasks.close}"]`)!.click();
    await settle();
    expect(el.querySelector('.t-task-panel')).toBeNull();
    expect(el.querySelector('.t-chat-app__aside, .t-aside-panel')).toBeNull();
  });

  it('shows the task indicator in the thread composer, whose View all opens the tasks tab', async () => {
    const state = reactive({ tab: '' });
    const onViewAllTasks = vi.fn();
    const el = await mount(TChatApp, () => ({
      sidebarStorageKey: null,
      asideStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't1',
      messages: [{ id: 'u1', role: 'user', content: 'go', createdAt: '2026-11-09T15:00:00Z' }, answer([outer, read('r1', 'a1')])],
      subAgentAside: 'sub-agent',
      tasksAside: 'tasks',
      stopTask: null,
      onViewAllTasks,
    }), {
      slots: {
        aside: ((scope: { tab: string }) => {
          state.tab = scope.tab;
          return h('div', { class: 'tab-content' });
        }) as never,
      },
    });

    const trigger = el.querySelector<HTMLButtonElement>('.t-thread-composer [data-task-indicator]')!;
    expect(trigger.querySelector('.t-task-indicator__chip')?.textContent).toBe('1 sub-agent');
    trigger.click();
    await settle();
    el.querySelector<HTMLButtonElement>('.t-task-indicator__all')!.click();
    await settle();
    expect(state.tab).toBe('tasks');
    expect(onViewAllTasks).toHaveBeenCalledOnce();
  });

  it('leaves the indicator out with taskIndicator off', async () => {
    const el = await mount(TChatApp, () => ({
      sidebarStorageKey: null,
      asideStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't1',
      messages: [{ id: 'u1', role: 'user', content: 'go', createdAt: '2026-11-09T15:00:00Z' }, answer([outer, read('r1', 'a1')])],
      taskIndicator: false,
    }));
    expect(el.querySelector('[data-task-indicator]')).toBeNull();
  });
});
