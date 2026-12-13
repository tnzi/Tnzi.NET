import { describe, it, expect, vi } from 'vitest';
import type { HttpClient } from '../../src/http/http';
import { useChatApi } from '../../src/services/ai/api';
import { AiChatErrorCodes } from '../../src/services/ai/metadata';

/** Going back to a message without sending, and forking from an answer. */
function mockClient() {
  const calls: Array<{ url: string; body: unknown }> = [];
  const client = {
    post: vi.fn((url: string, body?: unknown) => {
      calls.push({ url, body });
      return Promise.resolve({ succeeded: true, data: null, code: 200 });
    }),
    calls,
  };
  return client as unknown as HttpClient & { calls: typeof calls };
}

describe('useChatApi rewind and fork', () => {
  it('rewinds a thread to one of its messages', async () => {
    const client = mockClient();
    await useChatApi(client).rewindThread('t 1', { messageId: 'm-2' });
    expect(client.calls).toEqual([{ url: '/chat/threads/t%201/rewind', body: { messageId: 'm-2' } }]);
  });

  it('forks a thread through an answer', async () => {
    const client = mockClient();
    await useChatApi(client).forkThread('t-1', { throughMessageId: 'a-2' });
    expect(client.calls).toEqual([{ url: '/chat/threads/t-1/fork', body: { throughMessageId: 'a-2' } }]);
  });

  it('names the refusals', () => {
    expect(AiChatErrorCodes.ThreadBusy).toBe('AI_THREAD_BUSY');
    expect(AiChatErrorCodes.MessageNotRewindable).toBe('AI_MESSAGE_NOT_REWINDABLE');
    expect(AiChatErrorCodes.MessageNotForkable).toBe('AI_MESSAGE_NOT_FORKABLE');
  });
});
