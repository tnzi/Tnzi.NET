import { describe, it, expect, vi, beforeEach } from 'vitest';

/**
 * A turn cut off from outside (the service restarted, the external CLI process exited), and Continue.
 *
 * The run's stream ends with `AI_TURN_INTERRUPTED` and the cause: the reply keeps what it had written
 * and says it was cut off, not that it failed. `continueTurn` asks the server to continue it once
 * (`chatApi.continueRun`), shows the platform's prompt as a continuation notice and follows the new run.
 */
type Opts = Record<string, unknown>;
type Cb<T> = (value: T) => void;
let streamRunner: (opts: Opts) => Promise<{ text: string; reasoning?: string }>;
let urls: string[] = [];

vi.mock('@tnzi/core/services/ai', () => ({
  streamChat: (opts: Opts) => {
    urls.push(opts.url as string);
    return streamRunner(opts);
  },
  ChatStreamRequestError: class extends Error {},
}));

const { useChatThreads } = await import('../../src/headless/useChatThreads');

const interruptedPage = [
  { id: 'u1', role: 'user', content: 'refactor the parser', creationTime: '2026-12-12T10:00:00Z' },
  {
    id: 'a1',
    role: 'assistant',
    content: 'Renamed the tokenizer',
    creationTime: '2026-12-12T10:00:01Z',
    status: 'interrupted',
    runId: 'run-1',
    interruptionCause: 'service_restart',
    interruptionDetail: 'The service stopped while this turn was running.',
  },
];

function deps(page: unknown[] = interruptedPage, continueResult: unknown = {
  succeeded: true,
  data: { runId: 'run-2', threadId: 't1', userMessageId: 'u2' },
}) {
  return {
    http: { getAccessToken: () => 'tok', refreshAccessToken: vi.fn(async () => 'fresh'), reportUnauthorized: vi.fn() },
    chatApi: {
      getChatStreamUrl: () => '/api/ai/chat/stream',
      getActiveRuns: vi.fn(async () => ({ succeeded: true, data: [] })),
      getRunStreamUrl: (runId: string) => `/api/ai/chat/runs/${runId}/stream`,
      cancelRun: vi.fn(async () => ({ succeeded: true })),
      continueRun: vi.fn(async () => continueResult),
    },
    threadApi: {
      getList: vi.fn(async () => ({ succeeded: true, data: { items: [] } })),
      getMessages: vi.fn(async () => ({ succeeded: true, data: { messages: page } })),
      delete: vi.fn(async () => ({ succeeded: true })),
    },
  };
}

beforeEach(() => {
  urls = [];
  streamRunner = async () => ({ text: 'done' });
});

describe('an interrupted turn', () => {
  it('read from the thread, says how it was cut off and which run to continue', async () => {
    const chat = useChatThreads(deps() as never);
    await chat.selectThread('t1');

    expect(chat.messages.value[1]).toMatchObject({
      status: 'interrupted',
      content: 'Renamed the tokenizer',
      interruption: {
        cause: 'service_restart',
        detail: 'The service stopped while this turn was running.',
        runId: 'run-1',
        continuedAt: null,
      },
    });
  });

  it('cut off while streaming here, keeps its words and is interrupted rather than failed', async () => {
    streamRunner = async (opts) => {
      (opts.onEvent as Cb<Opts>)({ eventType: 'run_started', runId: 'run-1', threadId: 't-9', userMessageId: 'u-9' });
      (opts.onDelta as Cb<string>)('Renamed the tokenizer');
      const end = {
        isDone: true,
        isError: true,
        errorCode: 'AI_TURN_INTERRUPTED',
        errorMessage: 'The agent process exited.',
        interruptionCause: 'process_exited',
        threadId: 't-9',
        assistantMessageId: 'a-9',
      };
      (opts.onDone as Cb<Opts>)(end);
      (opts.onError as Cb<Opts>)(end);
      return { text: 'Renamed the tokenizer' };
    };
    const chat = useChatThreads(deps([]) as never);

    await chat.send('refactor the parser');

    const reply = chat.messages.value[chat.messages.value.length - 1]!;
    expect(reply).toMatchObject({
      id: 'a-9',
      status: 'interrupted',
      content: 'Renamed the tokenizer',
      isStreaming: false,
      interruption: { cause: 'process_exited', runId: 'run-1', continuedAt: null },
    });
    expect(chat.isStreaming.value).toBe(false);
  });
});

describe('continueTurn', () => {
  it('continues once: marks the reply continued, shows the continuation and follows the new run', async () => {
    const d = deps();
    const chat = useChatThreads({ ...(d as never), model: () => 'opus', effort: () => 'high' });
    await chat.selectThread('t1');
    streamRunner = async (opts) => {
      (opts.onDelta as Cb<string>)('Finished the parser');
      (opts.onDone as Cb<Opts>)({ isDone: true, threadId: 't1', assistantMessageId: 'a2' });
      return { text: 'Finished the parser' };
    };

    const started = await chat.continueTurn('a1');

    expect(started).toBe(true);
    expect(d.chatApi.continueRun).toHaveBeenCalledWith('run-1', { model: 'opus', effort: 'high' });
    expect(urls).toEqual(['/api/ai/chat/runs/run-2/stream']);
    expect(chat.messages.value.map((m) => [m.id, m.role, m.status ?? null])).toEqual([
      ['u1', 'user', null],
      ['a1', 'assistant', 'interrupted'],
      ['u2', 'user', 'continuation'],
      ['a2', 'assistant', 'done'],
    ]);
    expect(chat.messages.value[1]!.interruption?.continuedAt).toBeTruthy();

    // A second click has nothing to continue
    expect(await chat.continueTurn('a1')).toBe(false);
    expect(d.chatApi.continueRun).toHaveBeenCalledTimes(1);
  });

  it('a refusal is reported and the transcript is read again', async () => {
    const onError = vi.fn();
    const d = deps(interruptedPage, {
      succeeded: false,
      code: 409,
      errorCode: 'AI_THREAD_QUEUE_NOT_EMPTY',
      message: 'Send or remove the queued messages first.',
    });
    const chat = useChatThreads({ ...(d as never), onError });
    await chat.selectThread('t1');

    expect(await chat.continueTurn('a1')).toBe(false);

    expect(onError).toHaveBeenCalledWith(
      'Send or remove the queued messages first.',
      expect.objectContaining({ operation: 'continue', code: 'AI_THREAD_QUEUE_NOT_EMPTY' }),
    );
    await vi.waitFor(() => expect(d.threadApi.getMessages).toHaveBeenCalledTimes(2));
    expect(urls).toEqual([]);
  });

  it('does nothing for a reply that was not interrupted', async () => {
    const d = deps();
    const chat = useChatThreads(d as never);
    await chat.selectThread('t1');

    expect(await chat.continueTurn('u1')).toBe(false);
    expect(d.chatApi.continueRun).not.toHaveBeenCalled();
  });
});
