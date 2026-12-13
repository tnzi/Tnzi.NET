/**
 * A task's view in `TChatApp`'s side panel, left by Escape: one level per press (a nested sub-agent back to its
 * parent, then closed, the side panel put back as it was), focus back on what opened the level, and the press taken
 * from every other handler. Escape stays with fields, menus and input methods. Closing the side panel, by its toggle
 * or by leaving the view, leaves the conversation's scroll where it was (the conversation itself is measured in
 * `__tests__/browser/asideCloseScroll.browser.test.ts`; here, that nothing writes the scroller or scrolls to focus).
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';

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

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { default: TTaskPanel } = await import('../../src/components/reasoning/TTaskPanel.vue');
const { default: TBackgroundTasks } = await import('../../src/components/reasoning/TBackgroundTasks.vue');

import type { ChatMessage, ToolCallInfo } from '../../src/headless/useChat';

let app: App | null = null;
const windowListeners: Array<(event: Event) => void> = [];

afterEach(() => {
  app?.unmount();
  app = null;
  for (const listener of windowListeners.splice(0)) window.removeEventListener('keydown', listener);
  document.body.innerHTML = '';
  vi.restoreAllMocks();
});

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const lead = 'Starting.';
const agent = (id: string, patch: Partial<NonNullable<ToolCallInfo['task']>> = {}, call: Partial<ToolCallInfo> = {}): ToolCallInfo => ({
  id, name: 'Agent', status: 'completed', textOffset: lead.length, ...call,
  task: { taskId: `t-${id}`, kind: 'agent', status: 'running', description: `Agent ${id}`, steps: [], ...patch },
});
const read: ToolCallInfo = { id: 'r1', name: 'Read', status: 'completed', parentId: 'a1', input: { file_path: '/w/r1.ts' }, result: [{ type: 'text', text: 'ok' }] };
const outer = agent('a1', { steps: [{ type: 'tool', toolCallId: 'r1' }, { type: 'tool', toolCallId: 'a2' }] });
const nested = agent('a2', { description: 'Nested survey', status: 'completed', result: 'Nested report.' }, { parentId: 'a1', textOffset: null });
const messages: ChatMessage[] = [
  { id: 'u1', role: 'user', content: 'go', createdAt: '2026-11-09T15:00:00Z' },
  { id: 'm1', role: 'assistant', createdAt: '2026-11-09T15:00:00Z', content: `${lead}\n\nDone.`, status: 'done', toolCalls: [outer, read, nested] },
];

async function mountApp(props: Record<string, unknown> = {}): Promise<HTMLElement> {
  const host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({
    setup: () => () => h(TChatApp as never, {
      sidebarStorageKey: null,
      asideStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't1',
      messages,
      subAgentAside: 'sub-agent',
      stopTask: null,
      ...props,
    }, {
      aside: (scope: { tab: string }) => (scope.tab === 'sub-agent'
        ? h(TTaskPanel, { messages })
        : h('div', { class: 'tasks-tab' }, [h(TBackgroundTasks, { messages })])),
    }),
  }));
  app.mount(host);
  await settle();
  return host;
}

/** Escape pressed on `target`; returns the event and whether a window listener (the page's other handlers) saw it. */
async function escape(target: Element, init: KeyboardEventInit = {}): Promise<{ event: KeyboardEvent; reachedWindow: boolean }> {
  let reachedWindow = false;
  const listener = () => (reachedWindow = true);
  window.addEventListener('keydown', listener);
  windowListeners.push(listener);
  const event = new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true, ...init });
  target.dispatchEvent(event);
  await settle();
  return { event, reachedWindow };
}

async function openFromStep(el: HTMLElement): Promise<HTMLButtonElement> {
  el.querySelector<HTMLButtonElement>('.t-tool-run__line')!.click();
  await settle();
  const step = el.querySelector<HTMLButtonElement>('.t-chat-app__thread [data-sub-agent-step]')!;
  step.focus();
  step.click();
  await settle();
  return step;
}

const panelTitle = (el: HTMLElement) => el.querySelector('.t-task-panel__title')?.textContent ?? null;

describe('Escape in a task’s view', () => {
  it('closes the view opened from a step, puts the side panel back and focuses the step, and nothing else hears it', async () => {
    const el = await mountApp();
    const step = await openFromStep(el);
    expect(panelTitle(el)).toBe('Agent a1');

    const { event, reachedWindow } = await escape(step);
    expect(event.defaultPrevented).toBe(true);
    expect(reachedWindow).toBe(false);
    expect(el.querySelector('.t-task-panel')).toBeNull();
    expect(el.querySelector('.t-aside-panel')).toBeNull();
    expect(document.activeElement).toBe(step);
  });

  it('steps from a nested sub-agent back to its parent, focusing the nested row, then closes', async () => {
    const el = await mountApp();
    const step = await openFromStep(el);
    const row = el.querySelector<HTMLButtonElement>('.t-task-panel [data-task-opener="a2"]')!;
    row.focus();
    row.click();
    await settle();
    expect(panelTitle(el)).toBe('Nested survey');

    await escape(el.querySelector('.t-task-panel__title')!);
    expect(panelTitle(el)).toBe('Agent a1');
    expect(el.querySelector('.t-aside-panel')).not.toBeNull();
    expect(document.activeElement).toBe(el.querySelector('.t-task-panel [data-task-opener="a2"]'));

    await escape(document.activeElement!);
    expect(el.querySelector('.t-aside-panel')).toBeNull();
    expect(document.activeElement).toBe(step);
  });

  it('takes the press before the narrow side panel would close on it', async () => {
    const el = await mountApp({ isMobile: true });
    await openFromStep(el);
    el.querySelector<HTMLButtonElement>('.t-task-panel [data-task-opener="a2"]')!.click();
    await settle();

    await escape(el.querySelector('.t-task-panel button')!);
    expect(panelTitle(el)).toBe('Agent a1');
    expect(el.querySelector('.t-aside-panel--narrow')).not.toBeNull();
  });

  it('returns to the side panel’s list it was opened from, on the row that opened it', async () => {
    const el = await mountApp({ asideDefaultOpen: true, asideDefaultTab: 'tasks' });
    const row = el.querySelector<HTMLButtonElement>('.tasks-tab [data-task-opener="a1"]')!;
    row.focus();
    row.click();
    await settle();
    expect(panelTitle(el)).toBe('Agent a1');

    await escape(el.querySelector('.t-task-panel')!);
    expect(el.querySelector('.tasks-tab')).not.toBeNull();
    expect(document.activeElement).toBe(el.querySelector('.tasks-tab [data-task-opener="a1"]'));
  });

  it('leaves Escape to the composer, a menu and an input method', async () => {
    const el = await mountApp();
    await openFromStep(el);

    const textarea = el.querySelector<HTMLTextAreaElement>('.t-chat-app textarea')!;
    expect((await escape(textarea)).reachedWindow).toBe(true);
    expect(panelTitle(el)).toBe('Agent a1');

    const menu = document.createElement('div');
    menu.setAttribute('role', 'menu');
    const item = document.createElement('button');
    menu.appendChild(item);
    el.querySelector('.t-task-panel')!.appendChild(menu);
    await escape(item);
    expect(panelTitle(el)).toBe('Agent a1');
    menu.remove();

    await escape(el.querySelector('.t-task-panel__title')!, { isComposing: true });
    expect(panelTitle(el)).toBe('Agent a1');
  });

  it('closes with its close button onto the step too', async () => {
    const el = await mountApp();
    const step = await openFromStep(el);
    el.querySelector<HTMLButtonElement>('.t-task-panel__header button:last-of-type')!.click();
    await settle();
    expect(el.querySelector('.t-aside-panel')).toBeNull();
    expect(document.activeElement).toBe(step);
  });
});

describe('closing the side panel keeps the conversation’s scroll', () => {
  const scrollerOf = (el: HTMLElement) => el.querySelector<HTMLElement>('.t-chat-app__thread')!;

  /** A scroller that is mid-way through a long conversation, as far as anything reading it can tell. */
  function midway(scroller: HTMLElement): void {
    Object.defineProperty(scroller, 'scrollHeight', { configurable: true, get: () => 4000 });
    Object.defineProperty(scroller, 'clientHeight', { configurable: true, get: () => 600 });
    scroller.scrollTop = 1200;
    scroller.dispatchEvent(new Event('scroll'));
  }

  function watchScrolls(scroller: HTMLElement): { calls: string[] } {
    const calls: string[] = [];
    for (const name of ['scrollTo', 'scrollBy', 'scroll'] as const) {
      vi.spyOn(scroller, name as 'scrollTo').mockImplementation(() => calls.push(name));
    }
    vi.spyOn(HTMLElement.prototype, 'scrollIntoView').mockImplementation(() => calls.push('scrollIntoView'));
    const focus = HTMLElement.prototype.focus;
    vi.spyOn(HTMLElement.prototype, 'focus').mockImplementation(function (this: HTMLElement, options?: FocusOptions) {
      if (!options?.preventScroll && scroller.contains(this)) calls.push('focus that scrolls');
      focus.call(this, options);
    });
    return { calls };
  }

  it('by the top bar’s toggle', async () => {
    const el = await mountApp({ asideDefaultOpen: true, asideDefaultTab: 'tasks' });
    const scroller = scrollerOf(el);
    midway(scroller);
    await settle();
    const { calls } = watchScrolls(scroller);

    el.querySelector<HTMLButtonElement>('.t-chat-app__aside-toggle')!.click();
    await settle();
    expect(el.querySelector('.t-aside-panel')).toBeNull();
    expect(scroller.scrollTop).toBe(1200);
    expect(calls).toEqual([]);
  });

  it('by leaving a task’s view with Escape, focus going back to its step', async () => {
    const el = await mountApp();
    const step = await openFromStep(el);
    const scroller = scrollerOf(el);
    midway(scroller);
    await settle();
    const { calls } = watchScrolls(scroller);

    await escape(el.querySelector('.t-task-panel')!);
    expect(el.querySelector('.t-aside-panel')).toBeNull();
    expect(document.activeElement).toBe(step);
    expect(scroller.scrollTop).toBe(1200);
    expect(calls).toEqual([]);
  });
});
