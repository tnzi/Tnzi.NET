import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

/**
 * `useChatThreads` and whether a message the user wrote got to the server. Every message carries a
 * client id of its own. A request that breaks before the server acknowledged the message is not sent
 * again: the hook asks where that id got to (`getClientMessage`) and follows the answer (a run is
 * picked up, a stored message brings the thread back, a queued one is the queue's, a missing one is
 * offered again under the same id). The user bubble says where it stands (`delivery`).
 */
type StreamOpts = Record<string, unknown>;
type Cb<T> = (v: T) => void;
let streamRunner: (opts: StreamOpts) => Promise<{ text: string }>;
class ChatStreamRequestError extends Error {
  constructor(readonly status: number, readonly detail = '') {
    super(`Stream request failed: ${status} ${detail}`);
  }
}
vi.mock('@tnzi/core/services/ai', async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  streamChat: (opts: StreamOpts) => streamRunner(opts),
  ChatStreamRequestError,
}));

const { useChatThreads } = await import('../../src/headless/useChatThreads');

const ok = <T>(data: T) => ({ succeeded: true, success: true, code: 200, data });
const notFound = { succeeded: false, success: false, code: 404, errorCode: 'AI_CLIENT_MESSAGE_NOT_FOUND', message: 'Not found' };

function emit(opts: StreamOpts, event: Record<string, unknown>): void {
  (opts.onEvent as Cb<Record<string, unknown>>)(event);
  if (typeof event.delta === 'string') (opts.onDelta as Cb<string>)(event.delta);
  if (event.isDone) (opts.onDone as Cb<Record<string, unknown>>)(event);
}

const loadFailed = () => new TypeError('Load failed');

function deps() {
  return {
    http: { getAccessToken: () => 'tok', refreshAccessToken: vi.fn(async () => 'fresh'), reportUnauthorized: vi.fn() },
    threadApi: {
      getList: vi.fn(async () => ok({ items: [], totalCount: 0 })),
      getMessages: vi.fn(async () => ok({
        messages: [
          { id: 'u1', role: 'user', content: 'first', creationTime: '2026-12-11T10:00:00Z', order: 1 },
          { id: 'a1', role: 'assistant', content: 'one', creationTime: '2026-12-11T10:00:01Z', order: 2 },
        ],
        hasMore: false,
      })),
      delete: vi.fn(async () => ({ succeeded: true })),
    },
    chatApi: {
      getChatStreamUrl: () => '/api/chat/stream',
      getActiveRuns: vi.fn(async () => ok([] as unknown[])),
      getRunStreamUrl: (runId: string, from = 0) => `/api/chat/runs/${runId}/stream?fromSequence=${from}`,
      cancelRun: vi.fn(async () => ({ succeeded: true })),
      getPendingPermissions: vi.fn(async () => ok([])),
      getQueue: vi.fn(async () => ok([] as unknown[])),
      queueMessage: vi.fn(async (threadId: string, input: Record<string, unknown>) =>
        ok({ id: 'q-1', threadId, text: input.text, state: 'Queued', delivery: input.delivery ?? 'IntoTurn', sendNow: false, afterRunId: 'r-1', queuedTime: '' })),
      getClientMessage: vi.fn(async (_id: string): Promise<unknown> => notFound),
    },
  };
}

/** The transcript of t1 after the second message was answered. */
const answeredTranscript = ok({
  messages: [
    { id: 'u1', role: 'user', content: 'first', creationTime: '2026-12-11T10:00:00Z', order: 1 },
    { id: 'a1', role: 'assistant', content: 'one', creationTime: '2026-12-11T10:00:01Z', order: 2 },
    { id: 'u2', role: 'user', content: 'second', creationTime: '2026-12-11T10:01:00Z', order: 3 },
    { id: 'a2', role: 'assistant', content: 'two', creationTime: '2026-12-11T10:01:05Z', order: 4 },
  ],
  hasMore: false,
});

const userRows = (chat: { messages: { value: Array<{ role: string }> } }) => chat.messages.value.filter((m) => m.role === 'user');
const bodies = (calls: StreamOpts[]) => calls.map((c) => (c.body ?? {}) as Record<string, unknown>);

beforeEach(() => {
  streamRunner = async () => ({ text: 'done' });
  sessionStorage.clear();
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe('client message ids', () => {
  it('every message carries a fresh one, the first of a new conversation included, and its bubble keeps it', async () => {
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      emit(opts, { eventType: 'run_started', threadId: 't-new', userMessageId: `srv-u${calls.length}` });
      emit(opts, { isDone: true, threadId: 't-new', userMessageId: `srv-u${calls.length}`, assistantMessageId: `srv-a${calls.length}` });
      return { text: 'ok' };
    };
    const chat = useChatThreads(deps() as never);
    await chat.send('hello');
    await chat.send('again');

    const [first, second] = bodies(calls);
    expect(first!.threadId).toBeNull();
    expect(first!.clientMessageId).toMatch(/^[0-9a-f-]{36}$/);
    expect(second!.clientMessageId).toMatch(/^[0-9a-f-]{36}$/);
    expect(second!.clientMessageId).not.toBe(first!.clientMessageId);
    expect(userRows(chat).map((m) => [(m as { clientMessageId?: string }).clientMessageId, (m as { delivery?: string }).delivery]))
      .toEqual([[first!.clientMessageId, 'sent'], [second!.clientMessageId, 'sent']]);
  });

  it('the bubble says sending until the server says anything about the turn', async () => {
    let answer = () => {};
    streamRunner = async (opts) => {
      await new Promise<void>((r) => (answer = r));
      emit(opts, { delta: 'hi', threadId: 't-new' });
      emit(opts, { isDone: true, threadId: 't-new', userMessageId: 'srv-u', assistantMessageId: 'srv-a' });
      return { text: 'hi' };
    };
    const chat = useChatThreads(deps() as never);
    const turn = chat.send('hello');
    expect(chat.messages.value[0]).toMatchObject({ role: 'user', delivery: 'sending' });
    answer();
    await turn;
    expect(chat.messages.value[0]).toMatchObject({ id: 'srv-u', delivery: 'sent' });
  });

  it('a bubble whose attachments are still being uploaded says so, and nothing is sent until they are', async () => {
    let releaseUpload: ((v: { id: string }) => void) | undefined;
    const uploadFile = vi.fn(() => new Promise<{ id: string }>((r) => (releaseUpload = r)));
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      emit(opts, { isDone: true, threadId: 't-new', userMessageId: 'srv-u', assistantMessageId: 'srv-a' });
      return { text: 'ok' };
    };
    const chat = useChatThreads({ ...(deps() as never), uploadFile } as never);
    const turn = chat.send('summarise', [new File([new Uint8Array([1])], 'notes.docx', { type: 'application/msword' })]);
    await vi.waitFor(() => expect(releaseUpload).toBeDefined());

    expect(chat.messages.value).toHaveLength(1);
    expect(chat.messages.value[0]).toMatchObject({ role: 'user', content: 'summarise', delivery: 'uploading' });
    expect(calls).toHaveLength(0);

    releaseUpload!({ id: 'file-1' });
    await turn;
    expect(calls).toHaveLength(1);
    expect(chat.messages.value.map((m) => m.role)).toEqual(['user', 'assistant']);
    expect(chat.messages.value[0]).toMatchObject({ delivery: 'sent', attachments: [{ type: 'file', fileId: 'file-1' }] });
  });
});

describe('a broken request: where did the message get to?', () => {
  it('found with a run: the run is picked up from the start, and the message is not sent again', async () => {
    const d = deps();
    d.chatApi.getClientMessage.mockResolvedValueOnce(ok({ clientMessageId: 'x', threadId: 't-new', messageId: 'srv-u', runId: 'r-9' }));
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      if (calls.length === 1) {
        (opts.onError as Cb<Error>)(loadFailed());
        return { text: '' };
      }
      emit(opts, { eventType: 'run_started', runId: 'r-9', threadId: 't-new', userMessageId: 'srv-u' });
      emit(opts, { delta: 'answer', threadId: 't-new', sequence: 2 });
      emit(opts, { isDone: true, threadId: 't-new', assistantMessageId: 'srv-a', runId: 'r-9' });
      return { text: 'answer' };
    };
    const chat = useChatThreads(d as never);
    await chat.send('long task');

    expect(d.chatApi.getClientMessage).toHaveBeenCalledWith(bodies(calls)[0]!.clientMessageId);
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(1);
    expect(calls[1]!.url).toBe('/api/chat/runs/r-9/stream?fromSequence=0');
    expect(chat.messages.value.map((m) => [m.id, m.content])).toEqual([['srv-u', 'long task'], ['srv-a', 'answer']]);
    expect(chat.messages.value[0]).toMatchObject({ delivery: 'sent' });
    expect(chat.activeThreadId.value).toBe('t-new');
  });

  it('found without a run (the answer is done): the thread is read back, and the message shows once', async () => {
    const d = deps();
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    d.chatApi.getClientMessage.mockResolvedValueOnce(ok({ clientMessageId: 'x', threadId: 't1', messageId: 'u2', runId: null }));
    d.threadApi.getMessages.mockResolvedValueOnce(answeredTranscript);
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      (opts.onError as Cb<Error>)(loadFailed());
      return { text: '' };
    };
    await chat.send('second');

    expect(calls).toHaveLength(1);
    expect(chat.messages.value.map((m) => m.id)).toEqual(['u1', 'a1', 'u2', 'a2']);
    expect(chat.messages.value.filter((m) => m.content === 'second')).toHaveLength(1);
    expect(chat.messages.value.at(-1)).toMatchObject({ content: 'two' });
    expect(chat.isStreaming.value).toBe(false);
  });

  it('found waiting in the queue: the queue lists it, and the bubble and reply row go', async () => {
    const d = deps();
    const chat = useChatThreads({ ...(d as never), messageQueuePollMs: 0 });
    await chat.selectThread('t1');
    const queued = { id: 'q-7', threadId: 't1', text: 'second', state: 'Queued', delivery: 'IntoTurn', sendNow: false, queuedTime: '' };
    d.chatApi.getClientMessage.mockResolvedValueOnce(ok({ clientMessageId: 'x', threadId: 't1', messageId: null, queued }));
    d.chatApi.getQueue.mockResolvedValue(ok([queued]));
    streamRunner = async (opts) => {
      (opts.onError as Cb<Error>)(loadFailed());
      return { text: '' };
    };
    await chat.send('second');

    expect(chat.messages.value.map((m) => m.id)).toEqual(['u1', 'a1']);
    await vi.waitFor(() => expect(chat.messageQueue.items.value.map((m) => m.id)).toEqual(['q-7']));
    expect(chat.isStreaming.value).toBe(false);
  });

  it('not found: it did not arrive, so it is offered again; Resend uses the same client id', async () => {
    const d = deps();
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      if (calls.length === 1) {
        (opts.onError as Cb<Error>)(loadFailed());
        return { text: '' };
      }
      emit(opts, { delta: 'two', threadId: 't1' });
      emit(opts, { isDone: true, threadId: 't1', userMessageId: 'u2', assistantMessageId: 'a2' });
      return { text: 'two' };
    };
    await chat.send('second');

    // Nothing was sent again by itself.
    expect(calls).toHaveLength(1);
    expect(chat.messages.value.map((m) => m.role)).toEqual(['user', 'assistant', 'user']);
    const refused = chat.messages.value[2]!;
    expect(refused).toMatchObject({ content: 'second', delivery: 'rejected', errorCode: 'AI_CLIENT_MESSAGE_NOT_FOUND' });

    await chat.resendMessage(refused.id);
    expect(calls).toHaveLength(2);
    expect(bodies(calls)[1]).toMatchObject({ threadId: 't1', message: 'second', clientMessageId: bodies(calls)[0]!.clientMessageId });
    expect(chat.messages.value.map((m) => [m.id, m.delivery ?? null])).toEqual([
      ['u1', null], ['a1', null], ['u2', 'sent'], ['a2', null],
    ]);
  });

  it('an edit of a message that was not sent goes as a new message, with a new client id', async () => {
    const d = deps();
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      if (calls.length === 1) {
        (opts.onError as Cb<Error>)(loadFailed());
        return { text: '' };
      }
      emit(opts, { isDone: true, threadId: 't1', userMessageId: 'u2', assistantMessageId: 'a2' });
      return { text: 'two' };
    };
    await chat.send('secnod');
    const refused = chat.messages.value[2]!;

    await chat.editMessage(refused.id, 'second');
    const [first, edited] = bodies(calls);
    expect(edited).toMatchObject({ threadId: 't1', message: 'second' });
    expect(edited).not.toHaveProperty('editMessageId');
    expect(edited!.clientMessageId).not.toBe(first!.clientMessageId);
    expect(chat.messages.value.map((m) => [m.id, m.content])).toEqual([['u1', 'first'], ['a1', 'one'], ['u2', 'second'], ['a2', 'two']]);
  });

  it('the server cannot be asked: the message is unconfirmed, Check asks again, and nothing is sent twice', async () => {
    vi.useFakeTimers();
    const d = deps();
    d.chatApi.getClientMessage.mockRejectedValue(loadFailed());
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      (opts.onError as Cb<Error>)(loadFailed());
      return { text: '' };
    };
    const turn = chat.send('second');
    await vi.advanceTimersByTimeAsync(2_000);
    await turn;

    expect(d.chatApi.getClientMessage).toHaveBeenCalledTimes(2);
    // The bubble says it; no failed reply row repeats it.
    expect(chat.messages.value.map((m) => m.role)).toEqual(['user', 'assistant', 'user']);
    const unconfirmed = chat.messages.value[2]!;
    expect(unconfirmed).toMatchObject({ content: 'second', delivery: 'unconfirmed' });
    expect(chat.isStreaming.value).toBe(false);

    // Reachable again: it did arrive, and was answered.
    d.chatApi.getClientMessage.mockResolvedValue(ok({ clientMessageId: 'x', threadId: 't1', messageId: 'u2', runId: null }));
    d.threadApi.getMessages.mockResolvedValueOnce(answeredTranscript);
    await chat.checkDelivery(unconfirmed.id);

    expect(calls).toHaveLength(1);
    expect(chat.messages.value.map((m) => m.id)).toEqual(['u1', 'a1', 'u2', 'a2']);
  });

  it('the network drops and comes back: the message is asked about again by itself, and shows once', async () => {
    vi.useFakeTimers();
    const d = deps();
    d.chatApi.getClientMessage.mockRejectedValue(loadFailed());
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      (opts.onError as Cb<Error>)(loadFailed());
      return { text: '' };
    };
    const turn = chat.send('second');
    await vi.advanceTimersByTimeAsync(2_000);
    await turn;
    expect(chat.messages.value.at(-1)).toMatchObject({ delivery: 'unconfirmed' });

    d.chatApi.getClientMessage.mockResolvedValue(ok({ clientMessageId: 'x', threadId: 't1', messageId: 'u2', runId: null }));
    d.threadApi.getMessages.mockResolvedValueOnce(answeredTranscript);
    window.dispatchEvent(new Event('online'));
    await vi.waitFor(() => expect(chat.messages.value.map((m) => m.id)).toEqual(['u1', 'a1', 'u2', 'a2']));
    expect(calls).toHaveLength(1);
    expect(chat.messages.value.filter((m) => m.content === 'second')).toHaveLength(1);
  });
});

describe('a send refused as a duplicate (409 AI_DUPLICATE_CLIENT_MESSAGE)', () => {
  const duplicate = (details: Record<string, unknown>) =>
    new ChatStreamRequestError(409, JSON.stringify({
      succeeded: false, code: 409, errorCode: 'AI_DUPLICATE_CLIENT_MESSAGE', message: 'Already sent', errorDetails: details,
    }));

  it('is the message already there: a run answering it is picked up, no second turn and no error', async () => {
    const calls: StreamOpts[] = [];
    streamRunner = async (opts) => {
      calls.push(opts);
      if (calls.length === 1) {
        (opts.onError as Cb<Error>)(duplicate({ clientMessageId: 'x', threadId: 't-new', messageId: 'srv-u', runId: 'r-3' }));
        return { text: '' };
      }
      emit(opts, { eventType: 'run_started', runId: 'r-3', threadId: 't-new', userMessageId: 'srv-u' });
      emit(opts, { delta: 'on it', threadId: 't-new' });
      emit(opts, { isDone: true, threadId: 't-new', assistantMessageId: 'srv-a', runId: 'r-3' });
      return { text: 'on it' };
    };
    const chat = useChatThreads(deps() as never);
    await chat.send('build it');

    expect(calls[1]!.url).toBe('/api/chat/runs/r-3/stream?fromSequence=0');
    expect(chat.messages.value.map((m) => [m.id, m.content, m.delivery ?? null])).toEqual([
      ['srv-u', 'build it', 'sent'], ['srv-a', 'on it', null],
    ]);
    expect(chat.messages.value.some((m) => m.status === 'error' || m.delivery === 'rejected')).toBe(false);
  });

  it('without a message id (a request that lost a race) the server is asked where it is', async () => {
    const d = deps();
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');
    d.chatApi.getClientMessage.mockResolvedValueOnce(ok({ clientMessageId: 'x', threadId: 't1', messageId: 'u2', runId: null }));
    d.threadApi.getMessages.mockResolvedValueOnce(answeredTranscript);
    streamRunner = async (opts) => {
      (opts.onError as Cb<Error>)(duplicate({ clientMessageId: 'x', threadId: 't1', messageId: null }));
      return { text: '' };
    };
    await chat.send('second');

    expect(d.chatApi.getClientMessage).toHaveBeenCalledTimes(1);
    expect(chat.messages.value.map((m) => m.id)).toEqual(['u1', 'a1', 'u2', 'a2']);
  });
});

describe('queued messages and their delivery', () => {
  /** A turn of an external agent that runs until released. */
  function holdTurn(): { release: () => void } {
    const handle = { release: () => {} };
    streamRunner = async (opts) => {
      emit(opts, { eventType: 'run_started', runId: 'r-1', threadId: 't-1', userMessageId: 'u-1' });
      await new Promise<void>((r) => (handle.release = r));
      emit(opts, { isDone: true, threadId: 't-1', runId: 'r-1', assistantMessageId: 'a-1' });
      return { text: 'done' };
    };
    return handle;
  }

  it('a queued message carries a client id, and goes into the turn unless told otherwise', async () => {
    const d = deps();
    const turn = holdTurn();
    const chat = useChatThreads({ ...(d as never), messageQueuePollMs: 0 });
    void chat.send('first');
    await vi.waitFor(() => expect(chat.messageQueue.available.value).toBe(true));

    await chat.send('also this');
    const input = d.chatApi.queueMessage.mock.calls[0]![1];
    expect(input).not.toHaveProperty('delivery');
    expect(input.clientMessageId).toMatch(/^[0-9a-f-]{36}$/);
    turn.release();
  });

  it('the queueDelivery option sets the default, and one message can go the other way', async () => {
    const d = deps();
    const turn = holdTurn();
    const chat = useChatThreads({ ...(d as never), messageQueuePollMs: 0, queueDelivery: () => 'AfterTurn' });
    void chat.send('first');
    await vi.waitFor(() => expect(chat.messageQueue.available.value).toBe(true));
    expect(chat.messageQueue.delivery.value).toBe('AfterTurn');

    await chat.send('after the turn');
    await chat.send('right now', [], { delivery: 'IntoTurn' });
    await chat.send('after it too');

    const sent = d.chatApi.queueMessage.mock.calls.map((call) => call[1]);
    expect(sent.map((input) => [input.text, input.delivery ?? 'IntoTurn'])).toEqual([
      ['after the turn', 'AfterTurn'],
      ['right now', 'IntoTurn'],
      ['after it too', 'AfterTurn'],
    ]);
    turn.release();
  });
});
