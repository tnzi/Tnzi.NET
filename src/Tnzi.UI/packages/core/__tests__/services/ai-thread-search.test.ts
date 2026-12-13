import { describe, it, expect, vi } from 'vitest';
import type { HttpClient } from '../../src/http/http';
import { useChatApi, useThreadApi } from '../../src/services/ai/api';
import { ThreadSearchScope } from '../../src/services/ai/types';

/** The search endpoints: full-text search across conversations, and find inside one conversation. */
function mockClient() {
  const calls: Array<{ method: string; url: string; data?: unknown }> = [];
  const respond = () => Promise.resolve({ succeeded: true, data: null, code: 200 });
  const client = {
    post: vi.fn((url: string, data?: unknown) => {
      calls.push({ method: 'post', url, data });
      return respond();
    }),
    get: vi.fn((url: string, config?: unknown) => {
      calls.push({ method: 'get', url, data: config });
      return respond();
    }),
    calls,
  };
  return client as unknown as HttpClient & { calls: typeof calls };
}

describe('thread search api', () => {
  it('posts the query to the search endpoint', async () => {
    const client = mockClient();
    await useThreadApi(client).search({ query: 'parse config', scope: ThreadSearchScope.All, cursor: 'c1' });
    expect(client.calls).toEqual([
      { method: 'post', url: '/threads/search', data: { query: 'parse config', scope: 'All', cursor: 'c1' } },
    ]);
  });

  it('finds in one thread with the text as a query parameter', async () => {
    const client = mockClient();
    await useChatApi(client).findInThread('t/1', '迁移');
    expect(client.calls).toEqual([
      { method: 'get', url: '/chat/threads/t%2F1/search', data: { params: { q: '迁移' } } },
    ]);
  });
});
