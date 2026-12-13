/**
 * Rewind to here (on user messages) and Fork from here (on completed answers) in the chat shell, mounted for real:
 * when they are offered, the default rewind (confirm, rewind, the message back after the draft), a handler of the
 * app's own in its place, the events without a threads instance, and the line at the top of a forked conversation.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { computed, createApp, defineComponent, h, nextTick, ref, shallowRef, type App } from 'vue';
import type { ChatMessage } from '../../src/headless/useChat';
import type { ChatThreadActions } from '../../src/headless/chat-approvals-key';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { provideChatThreads } = await import('../../src/headless/chat-approvals-key');
const { createApprovalQueue } = await import('../../src/headless/approval-queue');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const transcript = (): ChatMessage[] => [
  { id: 'u1', role: 'user', content: 'first', createdAt: '' },
  { id: 'a1', role: 'assistant', content: 'one', createdAt: '', status: 'done' },
  { id: 'u2', role: 'user', content: 'second', createdAt: '' },
  { id: 'a2', role: 'assistant', content: 'failed', createdAt: '', status: 'error', error: 'x' },
];

interface Harness {
  el: HTMLElement;
  emitted: Record<string, unknown[][]>;
  inputText: { value: string };
}

function mountShell(props: Record<string, unknown>, thread?: ChatThreadActions): Harness {
  host = document.createElement('div');
  document.body.appendChild(host);
  const emitted: Record<string, unknown[][]> = {};
  const record = (name: string) => (...args: unknown[]) => {
    (emitted[name] ??= []).push(args);
  };
  const inputText = ref('draft');
  const messages = shallowRef(transcript());
  const Root = defineComponent({
    setup() {
      if (thread) provideChatThreads({ messages, approvals: createApprovalQueue({ sources: [] }), thread });
      return () =>
        h(TChatApp, {
          sidebarStorageKey: null,
          autoApplyTheme: false,
          messages: messages.value,
          activeThreadId: 't-1',
          inputText: inputText.value,
          'onUpdate:inputText': (v: string) => {
            inputText.value = v;
            record('update:input-text')(v);
          },
          onRewind: record('rewind'),
          onFork: record('fork'),
          onSelectThread: record('select-thread'),
          ...props,
        });
    },
  });
  app = createApp(Root);
  app.mount(host);
  return { el: host, emitted, inputText };
}

function threadActions(patch: Partial<ChatThreadActions> = {}): ChatThreadActions {
  return {
    canRewind: computed(() => true),
    forkedFrom: computed(() => null),
    rewind: vi.fn(async (messageId: string) => ({
      threadId: 't-1',
      messageId,
      text: 'second',
      attachments: [],
      droppedRunIds: ['r-2'],
    })),
    fork: vi.fn(async () => 't-2'),
    ...patch,
  };
}

const rewindButtons = (el: HTMLElement) => [...el.querySelectorAll<HTMLButtonElement>('[data-message-rewind]')];
const forkButtons = (el: HTMLElement) => [...el.querySelectorAll<HTMLButtonElement>('[data-message-fork]')];

describe('Rewind to here', () => {
  it('is not offered unless asked for', async () => {
    const { el } = mountShell({});
    await settle();
    expect(rewindButtons(el)).toHaveLength(0);
    expect(forkButtons(el)).toHaveLength(0);
  });

  it('confirms, rewinds and puts the message back after the draft', async () => {
    const thread = threadActions();
    const { el, inputText } = mountShell({ enableRewind: true }, thread);
    await settle();
    const buttons = rewindButtons(el);
    expect(buttons).toHaveLength(2);

    buttons[1]!.click();
    await settle();
    const ok = document.querySelector<HTMLButtonElement>('[data-confirm-ok]');
    expect(ok?.textContent?.trim()).toBe(en.chat.rewindAction);
    expect(thread.rewind).not.toHaveBeenCalled();
    ok!.click();
    await settle();

    expect(thread.rewind).toHaveBeenCalledWith('u2');
    expect(inputText.value).toBe('draft\nsecond');
  });

  it('is unavailable while the conversation is busy', async () => {
    const { el } = mountShell({ enableRewind: true }, threadActions({ canRewind: computed(() => false) }));
    await settle();
    expect(rewindButtons(el).every((b) => b.disabled)).toBe(true);
  });

  it('is unavailable while a reply runs', async () => {
    const { el } = mountShell({ enableRewind: true, isStreaming: true }, threadActions());
    await settle();
    expect(rewindButtons(el).every((b) => b.disabled)).toBe(true);
  });

  it('runs the app handler instead, with the steps of the default', async () => {
    const thread = threadActions();
    const rewindHandler = vi.fn(async (context: { rewind: () => Promise<unknown>; restore: (r: never) => void }) => {
      const result = await context.rewind();
      context.restore(result as never);
    });
    const { el, inputText } = mountShell({ enableRewind: true, rewindHandler }, thread);
    await settle();

    rewindButtons(el)[0]!.click();
    await settle();

    expect(document.querySelector('[data-confirm-ok]')).toBeNull();
    expect(rewindHandler).toHaveBeenCalledWith(expect.objectContaining({ messageId: 'u1' }));
    expect(thread.rewind).toHaveBeenCalledWith('u1');
    expect(inputText.value).toBe('draft\nsecond');
  });

  it('is emitted without a threads instance', async () => {
    const { el, emitted } = mountShell({ enableRewind: true });
    await settle();
    rewindButtons(el)[0]!.click();
    await settle();
    expect(emitted.rewind).toEqual([['u1']]);
  });
});

describe('Fork from here', () => {
  it('is offered on completed answers only and forks through the threads instance', async () => {
    const thread = threadActions();
    const { el } = mountShell({ enableFork: true }, thread);
    await settle();
    const buttons = forkButtons(el);
    expect(buttons).toHaveLength(1);

    buttons[0]!.click();
    await settle();
    expect(thread.fork).toHaveBeenCalledWith('a1');
  });

  it('is emitted without a threads instance', async () => {
    const { el, emitted } = mountShell({ enableFork: true });
    await settle();
    forkButtons(el)[0]!.click();
    await settle();
    expect(emitted.fork).toEqual([['a1']]);
  });
});

describe('a forked conversation', () => {
  it('says at its top where it came from, linking back', async () => {
    const thread = threadActions({ forkedFrom: computed(() => ({ threadId: 't-0', messageId: 'a0', threadTitle: 'Plans' })) });
    const { el, emitted } = mountShell({}, thread);
    await settle();
    const line = el.querySelector('[data-fork-origin]');
    expect(line?.textContent?.trim()).toBe(en.chat.forkedFrom.replace('{title}', 'Plans'));

    line!.querySelector('button')!.click();
    await settle();
    expect(emitted['select-thread']).toEqual([['t-0']]);
  });

  it('names no source it cannot read', async () => {
    const { el } = mountShell({ forkedFrom: { threadId: 't-0', messageId: 'a0', threadTitle: null } });
    await settle();
    const line = el.querySelector('[data-fork-origin]');
    expect(line?.textContent?.trim()).toBe(en.chat.forkedFromDeleted);
    expect(line?.querySelector('button')).toBeNull();
  });
});
