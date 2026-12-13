/**
 * How a queued message goes while a turn runs, mounted for real. In the composer Enter queues the way
 * the app's default says and Ctrl+Enter (Cmd+Enter on a Mac) that one message the other way; with the
 * box empty Ctrl/Cmd+Enter moves the first message waiting for the turn's end into the turn; with no
 * turn running it sends as Enter does. Each waiting message in the list has a toggle for it.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue';
import type { QueuedMessageDto } from '@tnzi/core/services/ai';
import TThreadComposer from '../../src/components/chat/TThreadComposer.vue';
import TQueuedMessages from '../../src/components/chat/TQueuedMessages.vue';
import { createMessageQueue, type MessageQueue } from '../../src/headless/message-queue';
import type { ChatMessage } from '../../src/headless/useChat';
import { en } from '../../src/locales/en';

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

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

const ok = <T>(data: T) => ({ succeeded: true, success: true, code: 200, data });
const enter = (mods: KeyboardEventInit = {}) => new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true, ...mods });

function message(id: string, patch: Partial<QueuedMessageDto> = {}): QueuedMessageDto {
  return { id, threadId: 't-1', text: `words of ${id}`, state: 'Queued', delivery: 'IntoTurn', sendNow: false, afterRunId: 'r-1', queuedTime: '', ...patch };
}

/** A real queue over a fake server, following conversation t-1 while a server run goes on. */
async function queueOf(list: QueuedMessageDto[], delivery?: () => 'IntoTurn' | 'AfterTurn') {
  let server = [...list];
  const api = {
    getQueue: vi.fn(async () => ok([...server])),
    queueMessage: vi.fn(),
    updateQueuedMessage: vi.fn(),
    removeQueuedMessage: vi.fn(),
    sendQueuedMessageNow: vi.fn(),
    resumeQueue: vi.fn(),
    setQueuedMessageDelivery: vi.fn(async (_t: string, id: string, next: 'IntoTurn' | 'AfterTurn') => {
      server = server.map((m) => (m.id === id ? { ...m, delivery: next } : m));
      return ok(server.find((m) => m.id === id)!);
    }),
  };
  const queue = createMessageQueue({ api: api as never, intervalMs: 0, delivery });
  queue.follow('t-1', true, true);
  await vi.waitFor(() => expect(queue.items.value).toHaveLength(list.length));
  return { queue, api };
}

describe('TThreadComposer Ctrl/Cmd+Enter', () => {
  it('queues that one message the other way, with Ctrl or Cmd, and plain Enter as before', async () => {
    const queue = vi.fn();
    const text = ref('a');
    const el = mount(TThreadComposer, () => ({ modelValue: text.value, running: true, queueWhileRunning: true, onQueue: queue }));
    await settle();
    const box = el.querySelector('textarea')!;

    box.dispatchEvent(enter());
    box.dispatchEvent(enter({ ctrlKey: true }));
    box.dispatchEvent(enter({ metaKey: true }));

    expect(queue.mock.calls).toEqual([['a', []], ['a', [], { alternate: true }], ['a', [], { alternate: true }]]);
  });

  it('with the box empty while a turn runs asks for a queued message to go sooner, and queues nothing', async () => {
    const queue = vi.fn();
    const hurry = vi.fn();
    const el = mount(TThreadComposer, () => ({ modelValue: '', running: true, queueWhileRunning: true, onQueue: queue, onHurryQueued: hurry }));
    await settle();
    const box = el.querySelector('textarea')!;

    box.dispatchEvent(enter());
    expect(hurry).not.toHaveBeenCalled();
    box.dispatchEvent(enter({ ctrlKey: true }));
    expect(hurry).toHaveBeenCalledTimes(1);
    expect(queue).not.toHaveBeenCalled();
  });

  it('with no turn running sends as Enter does', async () => {
    const send = vi.fn();
    const hurry = vi.fn();
    const el = mount(TThreadComposer, () => ({ modelValue: 'hello', queueWhileRunning: true, onSend: send, onHurryQueued: hurry }));
    await settle();
    el.querySelector('textarea')!.dispatchEvent(enter({ ctrlKey: true }));
    expect(send).toHaveBeenCalledWith('hello', []);
    expect(hurry).not.toHaveBeenCalled();
  });

  it('without queueing while running, Ctrl/Cmd+Enter in an empty box does nothing', async () => {
    const hurry = vi.fn();
    const el = mount(TThreadComposer, () => ({ modelValue: '', running: true, onHurryQueued: hurry }));
    await settle();
    el.querySelector('textarea')!.dispatchEvent(enter({ ctrlKey: true }));
    expect(hurry).not.toHaveBeenCalled();
  });
});

describe('TChatApp queueDelivery', () => {
  const messages: ChatMessage[] = [
    { id: 'u1', role: 'user', content: 'Refactor', createdAt: '' },
    { id: 'a1', role: 'assistant', content: 'Working on it', createdAt: '', isStreaming: true, status: 'streaming' },
  ];

  /** The shell over a server queue, typing `words` in turn and pressing Enter with the given modifiers. */
  async function typeAndQueue(extra: Record<string, unknown>, presses: Array<[string, KeyboardEventInit]>) {
    const send = vi.fn();
    const text = ref('');
    const el = mount(TChatApp, () => ({
      sidebarStorageKey: null,
      autoApplyTheme: false,
      activeThreadId: 't-1',
      messages,
      isStreaming: true,
      inputText: text.value,
      'onUpdate:inputText': (v: string) => (text.value = v),
      onSend: send,
      ...extra,
    }));
    await settle();
    for (const [words, mods] of presses) {
      text.value = words;
      await settle();
      el.querySelector('.t-thread-composer textarea')!.dispatchEvent(enter(mods));
      await settle();
    }
    return { el, send };
  }

  it('by default Enter queues as before and Ctrl+Enter sends that one after the turn', async () => {
    const { queue } = await queueOf([]);
    const { send } = await typeAndQueue({ messageQueue: queue }, [['one', {}], ['two', { ctrlKey: true }], ['three', {}]]);
    expect(send.mock.calls).toEqual([['one', []], ['two', [], { delivery: 'AfterTurn' }], ['three', []]]);
  });

  it("with 'AfterTurn' Enter waits for the turn's end, and Ctrl/Cmd+Enter flags only the messages it queued", async () => {
    const { queue } = await queueOf([]);
    const { send } = await typeAndQueue({ messageQueue: queue, queueDelivery: 'AfterTurn' }, [
      ['one', {}],
      ['two', { ctrlKey: true }],
      ['three', {}],
      ['four', { metaKey: true }],
      ['five', {}],
    ]);
    // Against the queue's own default (into the turn) the Enter ones say AfterTurn; the two shortcut ones go as the default.
    expect(send.mock.calls).toEqual([
      ['one', [], { delivery: 'AfterTurn' }],
      ['two', []],
      ['three', [], { delivery: 'AfterTurn' }],
      ['four', []],
      ['five', [], { delivery: 'AfterTurn' }],
    ]);
  });

  it("follows the queue's own default (useChatThreads' queueDelivery) when unset", async () => {
    const { queue } = await queueOf([], () => 'AfterTurn');
    const { send } = await typeAndQueue({ messageQueue: queue }, [['one', {}], ['two', { ctrlKey: true }]]);
    expect(send.mock.calls).toEqual([['one', []], ['two', [], { delivery: 'IntoTurn' }]]);
  });

  it('an app with its own queue gets the delivery on `queue`', async () => {
    const queued = vi.fn();
    const text = ref('later');
    const el = mount(TChatApp, () => ({
      sidebarStorageKey: null,
      autoApplyTheme: false,
      messages,
      isStreaming: true,
      queueWhileRunning: true,
      messageQueue: null,
      inputText: text.value,
      onQueue: queued,
    }));
    await settle();
    el.querySelector('.t-thread-composer textarea')!.dispatchEvent(enter({ ctrlKey: true }));
    expect(queued).toHaveBeenCalledWith('later', [], { delivery: 'AfterTurn' });
  });

  it('Ctrl+Enter in an empty composer moves the first message waiting for the turn into it, and nothing else', async () => {
    const { queue, api } = await queueOf([
      message('a'),
      message('b', { delivery: 'AfterTurn', state: 'Held' }),
      message('c', { delivery: 'AfterTurn' }),
      message('d', { delivery: 'AfterTurn' }),
    ]);
    const { el, send } = await typeAndQueue({ messageQueue: queue }, [['', { ctrlKey: true }]]);

    expect(send).not.toHaveBeenCalled();
    expect(api.setQueuedMessageDelivery).toHaveBeenCalledTimes(1);
    expect(api.setQueuedMessageDelivery).toHaveBeenCalledWith('t-1', 'c', 'IntoTurn');
    expect(queue.items.value.map((m) => m.delivery)).toEqual(['IntoTurn', 'AfterTurn', 'IntoTurn', 'AfterTurn']);
    expect(el.querySelector('[data-queued-id="c"] [data-queued-delivery]')!.getAttribute('aria-pressed')).toBe('false');
  });
});

describe('TQueuedMessages delivery toggle', () => {
  it('shows which waiting messages wait for the turn to end, and flips one', async () => {
    const { queue, api } = await queueOf([
      message('a'),
      message('b', { delivery: 'AfterTurn' }),
      message('c', { state: 'HandedOver' }),
    ]);
    const el = mount(TQueuedMessages, () => ({ queue: queue as MessageQueue }));
    await settle();
    const toggle = (id: string) => el.querySelector<HTMLButtonElement>(`[data-queued-id="${id}"] [data-queued-delivery]`);

    expect(toggle('a')!.getAttribute('aria-pressed')).toBe('false');
    expect(toggle('b')!.getAttribute('aria-pressed')).toBe('true');
    expect(toggle('a')!.getAttribute('aria-label')).toBe(en.queue.afterTurn);
    // With the agent: it can no longer change, so there is nothing to press.
    expect(toggle('c')).toBeNull();

    toggle('a')!.click();
    await settle();
    expect(api.setQueuedMessageDelivery).toHaveBeenCalledWith('t-1', 'a', 'AfterTurn');
    expect(toggle('a')!.getAttribute('aria-pressed')).toBe('true');

    toggle('b')!.click();
    await settle();
    expect(api.setQueuedMessageDelivery).toHaveBeenLastCalledWith('t-1', 'b', 'IntoTurn');
    expect(toggle('b')!.getAttribute('aria-pressed')).toBe('false');
  });
});
