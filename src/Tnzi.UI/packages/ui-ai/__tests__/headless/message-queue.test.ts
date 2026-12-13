import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { QueuedMessageDto } from '@tnzi/core/services/ai';
import {
  createMessageQueue,
  isChangeable,
  deliveryOf,
  nextAfterTurn,
  queuedLine,
  queuedText,
  waitsToGo,
  wentOut,
  QUEUE_POLL_MS,
  QUEUE_AFTER_TURN_MS,
  QUEUE_HELD_POLL_MS,
} from '../../src/headless/message-queue';

/**
 * A conversation's queued messages on the server: read when a conversation opens and when its turn
 * ends, read again while one waits to go, and changed one by one. A message that went out without
 * this page taking it away is a turn the page did not start, so `onDelivered` fires.
 */
function message(id: string, patch: Partial<QueuedMessageDto> = {}): QueuedMessageDto {
  return { id, threadId: 't-1', text: id, state: 'Queued', delivery: 'IntoTurn', sendNow: false, queuedTime: '2026-11-09T00:00:00Z', ...patch };
}

const ok = <T>(data: T) => ({ succeeded: true, success: true, code: 200, data });
const refused = (errorCode: string, code = 409) => ({ succeeded: false, success: false, code, errorCode, message: errorCode });

function fakeApi(initial: QueuedMessageDto[] = []) {
  let server = [...initial];
  return {
    set: (next: QueuedMessageDto[]) => (server = [...next]),
    getQueue: vi.fn(async () => ok([...server])),
    queueMessage: vi.fn(async (_t: string, input: { text: string; delivery?: 'IntoTurn' | 'AfterTurn' | null }) => {
      const queued = message(`q-${server.length + 1}`, { text: input.text, afterRunId: 'r-1', delivery: input.delivery ?? 'IntoTurn' });
      server = [...server, queued];
      return ok(queued);
    }),
    updateQueuedMessage: vi.fn(async (_t: string, id: string, text: string) => {
      server = server.map((m) => (m.id === id ? { ...m, text } : m));
      return ok(server.find((m) => m.id === id)!);
    }),
    removeQueuedMessage: vi.fn(async (_t: string, id: string) => {
      server = server.filter((m) => m.id !== id);
      return ok(undefined);
    }),
    sendQueuedMessageNow: vi.fn(async (_t: string, id: string) => {
      server = server.map((m) => (m.id === id ? { ...m, sendNow: true, state: 'Queued' as const } : m));
      return ok(server.find((m) => m.id === id)!);
    }),
    setQueuedMessageDelivery: vi.fn(async (_t: string, id: string, delivery: 'IntoTurn' | 'AfterTurn') => {
      server = server.map((m) => (m.id === id ? { ...m, delivery } : m));
      return ok(server.find((m) => m.id === id)!);
    }),
    /** No turn runs: the held ones go out as one turn and leave the queue. */
    resumeQueue: vi.fn(async () => {
      server = server.filter((m) => m.state !== 'Held');
      return ok([...server]);
    }),
  };
}

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

describe('queue helpers', () => {
  it('wentOut: what was listed, is gone, and was not removed here (a held one too: another page acted on it)', () => {
    const before = [message('a'), message('b', { state: 'Held' }), message('c'), message('d', { state: 'Delivering' })];
    expect(wentOut(before, [message('c')], new Set(['a']))).toEqual(['b', 'd']);
  });

  it('waitsToGo: anything that is not held', () => {
    expect(waitsToGo([message('a', { state: 'Held' })])).toBe(false);
    expect(waitsToGo([message('a', { state: 'Held' }), message('b')])).toBe(true);
  });

  it('queuedLine says where a message stands', () => {
    expect(queuedLine(message('a'))).toBe('waiting');
    expect(queuedLine(message('a', { sendNow: true }))).toBe('next');
    expect(queuedLine(message('a', { state: 'Delivering' }))).toBe('sending');
    expect(queuedLine(message('a', { state: 'Held', failure: 'The turn was stopped, so this was not sent.', failureCode: 'AI_QUEUED_TURN_STOPPED' }))).toBe('stopped');
    // An older server held it for the same cause without a reason.
    expect(queuedLine(message('a', { state: 'Held' }))).toBe('stopped');
    expect(queuedLine(message('a', { state: 'Held', failureCode: 'AI_MODEL_NOT_ALLOWED' }))).toBe('failed');
    expect(queuedLine(message('a', { state: 'Held', failure: 'nope' }))).toBe('failed');
    expect(
      queuedLine(message('a', { state: 'Held', failure: 'The turn before it failed, so this was not sent.', failureCode: 'AI_QUEUED_TURN_FAILED' })),
    ).toBe('turn-failed');
    expect(queuedLine(message('a', { state: 'HandedOver' }))).toBe('handed');
  });

  it('only a waiting or held message can still be changed; one with the agent goes on by itself', () => {
    expect(isChangeable(message('a'))).toBe(true);
    expect(isChangeable(message('a', { state: 'Held' }))).toBe(true);
    for (const state of ['Delivering', 'HandedOver', 'Delivered'] as const) {
      expect(isChangeable(message('a', { state }))).toBe(false);
    }
    expect(waitsToGo([message('a', { state: 'Delivering' })])).toBe(true);
    expect(waitsToGo([message('a', { state: 'HandedOver' })])).toBe(true);
  });

  it('a message the agent took in waits for nothing, and its row clearing at the turn end is not a turn that went out', () => {
    expect(waitsToGo([message('a', { state: 'Delivered' })])).toBe(false);
    expect(wentOut([message('a', { state: 'Delivered' })], [], new Set())).toEqual([]);
    // One handed over and gone without being seen taken in may have gone out as a turn of its own.
    expect(wentOut([message('a', { state: 'HandedOver' })], [], new Set())).toEqual(['a']);
  });

  it('queuedText trims, and has nothing for blank words', () => {
    expect(queuedText('  hi \n')).toBe('hi');
    expect(queuedText('   ')).toBeNull();
  });
});

describe('createMessageQueue', () => {
  it('reads a conversation when it opens, and only a turn with a server run can be queued behind', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never });

    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value.map((m) => m.id)).toEqual(['a']));
    expect(api.getQueue).toHaveBeenCalledWith('t-1');
    expect(queue.available.value).toBe(false);

    queue.follow('t-1', true, false);
    expect(queue.available.value).toBe(false);
    queue.follow('t-1', true, true);
    expect(queue.available.value).toBe(true);
    expect(queue.running.value).toBe(true);
  });

  it('queues, edits, removes, and lists the one to send now first', async () => {
    const api = fakeApi();
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalled());

    await queue.add({ text: 'one' });
    await queue.add({ text: 'two' });
    expect(api.queueMessage).toHaveBeenCalledWith('t-1', { text: 'one', clientMessageId: expect.any(String) });
    expect(queue.items.value.map((m) => m.text)).toEqual(['one', 'two']);

    expect(await queue.edit('q-1', '  better  ')).toBe(true);
    expect(api.updateQueuedMessage).toHaveBeenCalledWith('t-1', 'q-1', 'better');
    expect(await queue.edit('q-1', '   ')).toBe(false);

    expect(await queue.sendNow('q-2')).toBe(true);
    expect(queue.items.value.map((m) => m.id)).toEqual(['q-2', 'q-1']);

    expect(await queue.remove('q-1')).toBe(true);
    expect(queue.items.value.map((m) => m.id)).toEqual(['q-2']);
  });

  it('when the turn ends and the messages went out, says the conversation has a turn it did not start', async () => {
    const api = fakeApi([message('a', { afterRunId: 'r-1' }), message('b', { afterRunId: 'r-1' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(2));

    // The turn ends here; the server has not got to them yet.
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(onDelivered).not.toHaveBeenCalled();

    // Read again while they wait: now they went out.
    api.set([]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS);
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).toHaveBeenCalledTimes(1);

    // Nothing waits any more: no more reading.
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(3);
  });

  it('a message the agent takes in mid-turn leaves the list, and its row clearing at the turn end follows nothing', async () => {
    const api = fakeApi([message('a', { state: 'HandedOver', handedToRunId: 'r-1' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    // Taken in: a user message of the conversation now; the server keeps the row until the turn ends.
    api.set([message('a', { state: 'Delivered', handedToRunId: 'r-1', threadMessageId: 'u-1' })]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS);
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).not.toHaveBeenCalled();
    // Nothing waits to go: no reading while the turn runs on.
    const reads = api.getQueue.mock.calls.length;
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(reads);

    // The turn ends; the server clears the row: no turn went out, nothing to follow.
    api.set([]);
    queue.follow('t-1', false, false);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(reads + 1);
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).not.toHaveBeenCalled();
  });

  it('beside a message the agent took in, one waiting for the turn end still goes out and is followed', async () => {
    const api = fakeApi([
      message('a', { state: 'Delivered', handedToRunId: 'r-1', threadMessageId: 'u-1' }),
      message('b', { afterRunId: 'r-1' }),
    ]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value.map((m) => m.id)).toEqual(['b']));

    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(onDelivered).not.toHaveBeenCalled();

    // The server cleared the taken-in row and sent the waiting one as the next turn.
    api.set([]);
    await vi.advanceTimersByTimeAsync(QUEUE_AFTER_TURN_MS);
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).toHaveBeenCalledTimes(1);
  });

  it('a message seen gone while this page still shows the last turn is followed once that turn ends here', async () => {
    const api = fakeApi([message('a', { afterRunId: 'r-1' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    // The server ended the run and sent the message as the next turn before this page's stream ended.
    api.set([]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS);
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).not.toHaveBeenCalled();

    // The stream ends: nothing is gone any more (the list is empty), but the turn is owed.
    queue.follow('t-1', false, false);
    expect(onDelivered).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 2);
    expect(onDelivered).toHaveBeenCalledTimes(1);
  });

  it('a page opened while the turn runs follows the turn the server started the same way', async () => {
    const api = fakeApi([message('a', { afterRunId: 'r-1' }), message('b', { state: 'Held' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    // Opened (and reattached to the run) mid-turn.
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(2));

    api.set([message('b', { state: 'Held' })]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS);
    expect(onDelivered).not.toHaveBeenCalled();

    queue.follow('t-1', false, false);
    expect(onDelivered).toHaveBeenCalledTimes(1);
  });

  it('a debt for a conversation the page left is dropped', async () => {
    const api = fakeApi([message('a', { afterRunId: 'r-1' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));
    api.set([]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS);

    queue.follow('t-2', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledWith('t-2'));
    expect(onDelivered).not.toHaveBeenCalled();
  });

  it('right after a turn is stopped, the message it held shows why within moments, as after a reload', async () => {
    const api = fakeApi([message('a', { afterRunId: 'r-1' })]);
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    // Stopped here; the server has not held it yet when the page reads at the turn's end.
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(queuedLine(queue.items.value[0])).toBe('waiting');

    api.set([message('a', { state: 'Held', failure: 'The turn was stopped, so this was not sent.', failureCode: 'AI_QUEUED_TURN_STOPPED' })]);
    await vi.advanceTimersByTimeAsync(QUEUE_AFTER_TURN_MS);
    expect(queuedLine(queue.items.value[0])).toBe('stopped');

    // Held only: read on the slow interval, not the quick one.
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(3);
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS - QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(4);
  });

  it('held messages only are not read on the quick interval, and a removed one is not a delivery', async () => {
    const api = fakeApi([message('a', { state: 'Held' }), message('b')]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(2));

    await queue.remove('b');
    api.set([message('a', { state: 'Held' })]);
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 2);
    expect(onDelivered).not.toHaveBeenCalled();
    expect(api.getQueue).toHaveBeenCalledTimes(1);
  });

  it('counts the held messages, and resuming them sends them as one turn the conversation then follows', async () => {
    const api = fakeApi([message('a', { state: 'Held', failureCode: 'AI_QUEUED_TURN_FAILED' }), message('b', { state: 'Held', failureCode: 'AI_QUEUED_TURN_FAILED' })]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(2));
    expect(queue.held.value).toBe(2);

    const pending = queue.resume();
    expect(queue.resuming.value).toBe(true);
    expect(await pending).toBe(true);

    expect(api.resumeQueue).toHaveBeenCalledWith('t-1');
    expect(queue.resuming.value).toBe(false);
    expect(queue.items.value).toEqual([]);
    expect(queue.held.value).toBe(0);
    expect(onDelivered).toHaveBeenCalledTimes(1);
  });

  it('resuming while a turn runs lists them waiting behind it, and follows nothing yet', async () => {
    const api = fakeApi([message('a', { state: 'Held', failureCode: 'AI_QUEUED_TURN_FAILED' })]);
    api.resumeQueue.mockResolvedValueOnce(ok([message('a', { afterRunId: 'r-2' })]));
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    await queue.resume();

    expect(queue.items.value[0]!.state).toBe('Queued');
    expect(queue.held.value).toBe(0);
    expect(onDelivered).not.toHaveBeenCalled();
  });

  it('a refused resume is reported as resume-queue and the queue is read again', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    api.resumeQueue.mockResolvedValueOnce(refused('AI_QUEUE_NOT_ALLOWED', 403) as never);
    const onError = vi.fn();
    const queue = createMessageQueue({ api: api as never, onError });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    expect(await queue.resume()).toBe(false);

    expect(onError).toHaveBeenCalledWith('resume-queue', expect.objectContaining({ errorCode: 'AI_QUEUE_NOT_ALLOWED' }));
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(queue.items.value[0]!.state).toBe('Held');
  });

  it('a message queued when nothing ran went at once: it is not listed and the conversation is followed', async () => {
    const api = fakeApi();
    api.queueMessage.mockResolvedValueOnce(ok(message('now', { state: 'Delivering', afterRunId: null })));
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', false, false);

    const queued = await queue.add({ text: 'hello' });

    expect(queued?.state).toBe('Delivering');
    expect(queue.items.value).toEqual([]);
    expect(onDelivered).toHaveBeenCalledTimes(1);
  });

  it('reports a refusal with its operation, and reads the queue again after a refused change', async () => {
    const api = fakeApi([message('a')]);
    const onError = vi.fn();
    const queue = createMessageQueue({ api: api as never, onError });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    api.queueMessage.mockResolvedValueOnce(refused('AI_QUEUE_FULL') as never);
    expect(await queue.add({ text: 'x' })).toBeNull();
    expect(onError).toHaveBeenLastCalledWith('queue', expect.objectContaining({ errorCode: 'AI_QUEUE_FULL' }));

    api.removeQueuedMessage.mockResolvedValueOnce(refused('AI_QUEUED_MESSAGE_DELIVERING') as never);
    expect(await queue.remove('a')).toBe(false);
    expect(onError).toHaveBeenLastCalledWith('remove-queued', expect.anything());
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));

    api.sendQueuedMessageNow.mockRejectedValueOnce(new Error('offline'));
    expect(await queue.sendNow('a')).toBe(false);
    expect(onError).toHaveBeenLastCalledWith('send-queued-now', expect.any(Error));
    expect(queue.busy.value.size).toBe(0);
  });

  it('switching conversations empties the list and drops a slow read of the old one', async () => {
    const api = fakeApi([message('old')]);
    let release: (() => void) | undefined;
    api.getQueue.mockImplementationOnce(async () => {
      await new Promise<void>((r) => (release = r));
      return ok([message('old')]);
    });
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', false, false);
    api.set([message('new', { threadId: 't-2' })]);
    queue.follow('t-2', false, false);
    await vi.waitFor(() => expect(queue.items.value.map((m) => m.id)).toEqual(['new']));
    release?.();
    await vi.advanceTimersByTimeAsync(0);
    expect(queue.items.value.map((m) => m.id)).toEqual(['new']);

    queue.follow(null, false, false);
    expect(queue.items.value).toEqual([]);
    expect(await queue.add({ text: 'x' })).toBeNull();
  });

  it('a held message another page sent goes from the list on the slow interval, and the conversation is followed', async () => {
    const held = message('a', { state: 'Held', failure: 'The turn was stopped, so this was not sent.', failureCode: 'AI_QUEUED_TURN_STOPPED' });
    const api = fakeApi([held]);
    const onDelivered = vi.fn();
    const queue = createMessageQueue({ api: api as never, onDelivered });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    // Send now in the other page: the server sends it as a turn and deletes the row.
    api.set([]);
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS);
    expect(queue.items.value).toEqual([]);
    // Held rows go only when someone acts on them: another page did, so the turn it started is followed.
    expect(onDelivered).toHaveBeenCalledTimes(1);

    // Nothing listed: no more reading.
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(2);
  });

  it('a held message edited in another page shows the new words on the slow interval', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));
    api.set([message('a', { state: 'Held', text: 'edited elsewhere' })]);
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS);
    expect(queue.items.value[0].text).toBe('edited elsewhere');
  });

  it('heldIntervalMs 0 reads held-only lists only on events', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never, heldIntervalMs: 0 });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(1);
  });

  it('an empty list is not read on an interval', async () => {
    const api = fakeApi();
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));
    await vi.advanceTimersByTimeAsync(QUEUE_HELD_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(1);
  });

  it('reads at once when the page is shown again or gains focus, not while it is hidden', async () => {
    let visibility: DocumentVisibilityState = 'visible';
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => visibility });
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never, heldIntervalMs: 0 });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));

    visibility = 'hidden';
    document.dispatchEvent(new Event('visibilitychange'));
    await vi.advanceTimersByTimeAsync(0);
    expect(api.getQueue).toHaveBeenCalledTimes(1);

    api.set([]);
    visibility = 'visible';
    document.dispatchEvent(new Event('visibilitychange'));
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(queue.items.value).toEqual([]);

    window.dispatchEvent(new Event('focus'));
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(3));

    // Disposed: the page returning reads nothing.
    queue.dispose();
    window.dispatchEvent(new Event('focus'));
    document.dispatchEvent(new Event('visibilitychange'));
    await vi.advanceTimersByTimeAsync(0);
    expect(api.getQueue).toHaveBeenCalledTimes(3);
  });

  it('listens for the page coming back only while it follows a conversation', () => {
    const added = vi.spyOn(window, 'addEventListener');
    const removed = vi.spyOn(window, 'removeEventListener');
    try {
      const queue = createMessageQueue({ api: fakeApi() as never });
      expect(added.mock.calls.filter(([type]) => type === 'focus')).toHaveLength(0);

      queue.follow('t-1', false, false);
      queue.follow('t-2', false, false);
      expect(added.mock.calls.filter(([type]) => type === 'focus')).toHaveLength(1);

      queue.follow(null, false, false);
      expect(removed.mock.calls.filter(([type]) => type === 'focus')).toHaveLength(1);
      queue.dispose();
      expect(removed.mock.calls.filter(([type]) => type === 'focus')).toHaveLength(1);
    } finally {
      added.mockRestore();
      removed.mockRestore();
    }
  });

  it('queues in the conversation it is told, and lists it only while that one is on screen', async () => {
    const api = fakeApi();
    const queue = createMessageQueue({ api: api as never, intervalMs: 0 });
    queue.follow('t-2', true, true);

    const queued = await queue.add({ text: 'for the first one' }, 't-1');

    expect(queued?.text).toBe('for the first one');
    expect(api.queueMessage).toHaveBeenCalledWith('t-1', { text: 'for the first one', clientMessageId: expect.any(String) });
    expect(queue.items.value).toEqual([]);
    queue.dispose();
  });

  it('readOnPageReturn false leaves the page events alone', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never, heldIntervalMs: 0, readOnPageReturn: false });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));
    window.dispatchEvent(new Event('focus'));
    await vi.advanceTimersByTimeAsync(0);
    expect(api.getQueue).toHaveBeenCalledTimes(1);
    queue.dispose();
  });

  it('reads at once when a turn of the conversation starts on this page', async () => {
    const api = fakeApi([message('a', { state: 'Held' })]);
    const queue = createMessageQueue({ api: api as never, heldIntervalMs: 0 });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));

    // A turn starts (the held message went with a turn another page started, say).
    api.set([]);
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    expect(queue.items.value).toEqual([]);

    // The run being named later is the same turn: no extra read.
    queue.follow('t-1', true, true);
    await vi.advanceTimersByTimeAsync(0);
    expect(api.getQueue).toHaveBeenCalledTimes(2);
  });

  it('removing a message already gone on the server takes it off quietly', async () => {
    const api = fakeApi([message('a', { state: 'Held' }), message('b', { state: 'Held' })]);
    const onError = vi.fn();
    const queue = createMessageQueue({ api: api as never, onError, heldIntervalMs: 0 });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(2));

    api.removeQueuedMessage.mockResolvedValueOnce(refused('AI_QUEUED_MESSAGE_NOT_FOUND', 404) as never);
    expect(await queue.remove('a')).toBe(true);
    expect(queue.items.value.map((m) => m.id)).toEqual(['b']);

    // A bare 404 (no error code) and a thrown 404 the same way.
    api.removeQueuedMessage.mockRejectedValueOnce(Object.assign(new Error('Not Found'), { status: 404 }));
    expect(await queue.remove('b')).toBe(true);
    expect(queue.items.value).toEqual([]);
    expect(onError).not.toHaveBeenCalled();
    expect(queue.busy.value.size).toBe(0);
  });

  it('stops reading when disposed', async () => {
    const api = fakeApi([message('a')]);
    const queue = createMessageQueue({ api: api as never });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(1));
    queue.dispose();
    await vi.advanceTimersByTimeAsync(QUEUE_POLL_MS * 3);
    expect(api.getQueue).toHaveBeenCalledTimes(1);
  });
});

describe('how a queued message goes while a turn runs', () => {
  it('deliveryOf reads a row from a server that does not say as going into the turn', () => {
    expect(deliveryOf(message('a', { delivery: 'AfterTurn' }))).toBe('AfterTurn');
    expect(deliveryOf({ ...message('a'), delivery: undefined as never })).toBe('IntoTurn');
  });

  it('nextAfterTurn: the first one still waiting for the turn to end, in the order they go', () => {
    const items = [
      message('a', { delivery: 'AfterTurn', state: 'Held' }),
      message('b'),
      message('c', { delivery: 'AfterTurn' }),
      message('d', { delivery: 'AfterTurn' }),
    ];
    expect(nextAfterTurn(items)?.id).toBe('c');
    expect(nextAfterTurn([message('b')])).toBeUndefined();
  });

  it('a message goes into the turn by default: no delivery is sent, and every message carries a client id of its own', async () => {
    const api = fakeApi();
    const queue = createMessageQueue({ api: api as never, intervalMs: 0 });
    queue.follow('t-1', true, true);
    expect(queue.delivery.value).toBe('IntoTurn');

    await queue.add({ text: 'one' });
    await queue.add({ text: 'two' });

    const [first, second] = api.queueMessage.mock.calls.map((call) => call[1] as Record<string, unknown>);
    expect(first).not.toHaveProperty('delivery');
    expect(first!.clientMessageId).toEqual(expect.any(String));
    expect(second!.clientMessageId).not.toBe(first!.clientMessageId);
    queue.dispose();
  });

  it('the default option applies to a message queued without one; its own delivery and client id win', async () => {
    const api = fakeApi();
    const queue = createMessageQueue({ api: api as never, intervalMs: 0, delivery: () => 'AfterTurn' });
    queue.follow('t-1', true, true);
    expect(queue.delivery.value).toBe('AfterTurn');

    await queue.add({ text: 'later' });
    await queue.add({ text: 'now', delivery: 'IntoTurn', clientMessageId: 'c-1' });

    expect(api.queueMessage.mock.calls[0]![1]).toMatchObject({ text: 'later', delivery: 'AfterTurn' });
    expect(api.queueMessage.mock.calls[1]![1]).toEqual({ text: 'now', clientMessageId: 'c-1' });
    expect(queue.items.value.map((m) => [m.text, m.delivery])).toEqual([['later', 'AfterTurn'], ['now', 'IntoTurn']]);
    queue.dispose();
  });

  it('setDelivery changes a waiting message and shows it as the server has it', async () => {
    const api = fakeApi([message('a')]);
    const queue = createMessageQueue({ api: api as never, intervalMs: 0 });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));

    expect(await queue.setDelivery('a', 'AfterTurn')).toBe(true);
    expect(api.setQueuedMessageDelivery).toHaveBeenCalledWith('t-1', 'a', 'AfterTurn');
    expect(queue.items.value[0]!.delivery).toBe('AfterTurn');
    expect(queue.busy.value.size).toBe(0);
    queue.dispose();
  });

  it('a refused change (already handed over) is reported and the list read again', async () => {
    const api = fakeApi([message('a')]);
    const onError = vi.fn();
    const queue = createMessageQueue({ api: api as never, intervalMs: 0, onError });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));
    api.setQueuedMessageDelivery.mockResolvedValueOnce(refused('AI_QUEUED_MESSAGE_DELIVERING') as never);

    expect(await queue.setDelivery('a', 'AfterTurn')).toBe(false);
    expect(onError).toHaveBeenCalledWith('queue-delivery', expect.objectContaining({ errorCode: 'AI_QUEUED_MESSAGE_DELIVERING' }));
    await vi.waitFor(() => expect(api.getQueue).toHaveBeenCalledTimes(2));
    queue.dispose();
  });

  it('sendNextIntoTurn moves only the first message waiting for the turn to end, and the next one the second time', async () => {
    const api = fakeApi([
      message('a'),
      message('b', { delivery: 'AfterTurn', state: 'Held' }),
      message('c', { delivery: 'AfterTurn' }),
      message('d', { delivery: 'AfterTurn' }),
    ]);
    const queue = createMessageQueue({ api: api as never, intervalMs: 0 });
    queue.follow('t-1', true, true);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(4));

    // Two presses in a row: the second does not pick the one the first is changing.
    const [one, two] = await Promise.all([queue.sendNextIntoTurn(), queue.sendNextIntoTurn()]);
    expect([one, two]).toEqual([true, true]);
    expect(api.setQueuedMessageDelivery.mock.calls.map((call) => call[1])).toEqual(['c', 'd']);
    expect(queue.items.value.map((m) => [m.id, m.delivery])).toEqual([
      ['a', 'IntoTurn'], ['b', 'AfterTurn'], ['c', 'IntoTurn'], ['d', 'IntoTurn'],
    ]);

    // None left waiting for the turn's end: nothing changes.
    expect(await queue.sendNextIntoTurn()).toBe(false);
    expect(api.setQueuedMessageDelivery).toHaveBeenCalledTimes(2);
    queue.dispose();
  });

  it('sendNextIntoTurn does nothing while no turn runs', async () => {
    const api = fakeApi([message('a', { delivery: 'AfterTurn' })]);
    const queue = createMessageQueue({ api: api as never, intervalMs: 0 });
    queue.follow('t-1', false, false);
    await vi.waitFor(() => expect(queue.items.value).toHaveLength(1));
    expect(await queue.sendNextIntoTurn()).toBe(false);
    expect(api.setQueuedMessageDelivery).not.toHaveBeenCalled();
    queue.dispose();
  });
});
