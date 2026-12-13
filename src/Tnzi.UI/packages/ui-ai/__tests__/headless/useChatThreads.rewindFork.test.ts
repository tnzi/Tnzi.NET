import { describe, it, expect, vi, beforeEach } from 'vitest';

/**
 * `useChatThreads` rewinding the open conversation to a user message (nothing sent; the transcript is read
 * again and the message handed back) and forking a new conversation from a completed answer (listed and opened).
 */
const { useChatThreads } = await import('../../src/headless/useChatThreads');

const stored = [
  { id: 'u-1', role: 'User', content: 'first', creationTime: '2026-12-12T10:00:00Z' },
  { id: 'a-1', role: 'Assistant', content: 'one', creationTime: '2026-12-12T10:00:01Z' },
  { id: 'u-2', role: 'User', content: 'second', creationTime: '2026-12-12T10:01:00Z' },
  { id: 'a-2', role: 'Assistant', content: 'two', creationTime: '2026-12-12T10:01:01Z' },
];

function deps(options: { forkedFrom?: boolean } = {}) {
  let transcript = stored;
  const list = [
    { id: 't-1', title: 'Source', lastActivityTime: '2026-12-12T10:01:01Z' },
    ...(options.forkedFrom ? [{ id: 't-2', title: 'Source', lastActivityTime: '2026-12-12T11:00:00Z', forkedFrom: { threadId: 't-1', messageId: 'a-1' } }] : []),
  ];
  return {
    http: { getAccessToken: () => 'tok', refreshAccessToken: vi.fn(async () => 'fresh'), reportUnauthorized: vi.fn() },
    threadApi: {
      getList: vi.fn(async () => ({ succeeded: true, data: { items: list, totalCount: list.length } })),
      getMessages: vi.fn(async () => ({ succeeded: true, data: { messages: transcript, hasMore: false } })),
      getDetail: vi.fn(async (id: string) => ({
        succeeded: true,
        data: { id, title: 'Source', forkedFrom: id === 't-2' ? { threadId: 't-1', messageId: 'a-1', threadTitle: 'Source' } : null },
      })),
      delete: vi.fn(async () => ({ succeeded: true })),
    },
    chatApi: {
      getChatStreamUrl: () => '/api/chat/stream',
      getActiveRuns: vi.fn(async () => ({ succeeded: true, data: [] as unknown[] })),
      cancelRun: vi.fn(async () => ({ succeeded: true })),
      rewindThread: vi.fn(async (_threadId: string, body: { messageId: string }) => {
        transcript = stored.slice(0, stored.findIndex((m) => m.id === body.messageId));
        return {
          succeeded: true,
          data: { threadId: 't-1', messageId: body.messageId, text: 'second', attachments: [], droppedRunIds: ['r-2'] },
        };
      }),
      forkThread: vi.fn(async () => {
        list.push({ id: 't-2', title: 'Source', lastActivityTime: '2026-12-12T11:00:00Z', forkedFrom: { threadId: 't-1', messageId: 'a-1' } });
        return { succeeded: true, data: { threadId: 't-2', sourceThreadId: 't-1', sourceMessageId: 'a-1', sourceRunId: null } };
      }),
    },
  };
}

beforeEach(() => {
  sessionStorage.clear();
});

describe('rewinding to a user message', () => {
  it('drops it and what follows, and hands back what it said', async () => {
    const api = deps();
    const chat = useChatThreads(api as never);
    await chat.loadThreads();
    await chat.selectThread('t-1');
    expect(chat.canRewind.value).toBe(true);

    const result = await chat.rewindTo('u-2');

    expect(api.chatApi.rewindThread).toHaveBeenCalledWith('t-1', { messageId: 'u-2' });
    expect(result).toMatchObject({ text: 'second', droppedRunIds: ['r-2'] });
    expect(chat.messages.value.map((m) => m.id)).toEqual(['u-1', 'a-1']);
  });

  it('is unavailable without a stored conversation', async () => {
    const api = deps();
    const chat = useChatThreads(api as never);
    expect(chat.canRewind.value).toBe(false);
    expect(await chat.rewindTo('u-2')).toBeNull();
    expect(api.chatApi.rewindThread).not.toHaveBeenCalled();
  });

  it('reports a refusal and reads the transcript again', async () => {
    const api = deps();
    api.chatApi.rewindThread = vi.fn(async () => ({
      succeeded: false,
      errors: 'busy',
      errorCode: 'AI_THREAD_BUSY',
    })) as never;
    const onError = vi.fn();
    const chat = useChatThreads({ ...api, onError } as never);
    await chat.selectThread('t-1');
    api.threadApi.getMessages.mockClear();

    expect(await chat.rewindTo('u-2')).toBeNull();
    expect(onError).toHaveBeenCalledWith(expect.any(String), expect.objectContaining({ operation: 'rewind' }));
    expect(api.threadApi.getMessages).toHaveBeenCalled();
  });
});

describe('forking from an answer', () => {
  it('opens the new conversation, which knows where it came from', async () => {
    const api = deps();
    const chat = useChatThreads(api as never);
    await chat.loadThreads();
    await chat.selectThread('t-1');
    expect(chat.forkedFrom.value).toBeNull();

    const id = await chat.forkFrom('a-1');

    expect(id).toBe('t-2');
    expect(api.chatApi.forkThread).toHaveBeenCalledWith('t-1', { throughMessageId: 'a-1' });
    expect(chat.activeThreadId.value).toBe('t-2');
    expect(chat.threads.value.find((t) => t.id === 't-2')?.forkedFrom).toBe('t-1');
    await vi.waitFor(() => expect(chat.forkedFrom.value).toMatchObject({ threadId: 't-1', threadTitle: 'Source' }));
  });

  it('reports a refusal and stays put', async () => {
    const api = deps();
    api.chatApi.forkThread = vi.fn(async () => ({ succeeded: false, errors: 'no', errorCode: 'AI_MESSAGE_NOT_FORKABLE' })) as never;
    const onError = vi.fn();
    const chat = useChatThreads({ ...api, onError } as never);
    await chat.selectThread('t-1');

    expect(await chat.forkFrom('a-2')).toBeNull();
    expect(onError).toHaveBeenCalledWith(expect.any(String), expect.objectContaining({ operation: 'fork' }));
    expect(chat.activeThreadId.value).toBe('t-1');
  });
});
