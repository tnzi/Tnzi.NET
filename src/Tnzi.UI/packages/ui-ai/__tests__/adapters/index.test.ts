import { describe, it, expect } from 'vitest';
import {
  toChatMessage,
  toChatMessages,
  toMessageRole,
  toThreadItem,
  toThreadItems,
} from '../../src/adapters/index';

describe('toMessageRole', () => {
  it.each(['user', 'assistant', 'system', 'tool'] as const)('passes %s through', (role) => {
    expect(toMessageRole(role)).toBe(role);
  });

  it('is case-insensitive - the backend field is a free-form string', () => {
    expect(toMessageRole('Assistant')).toBe('assistant');
    expect(toMessageRole('USER')).toBe('user');
  });

  /**
   * `AgentThreadMessage.Role` is a plain string server-side, so a value this
   * client does not know about is possible. Rendering it as an ordinary reply
   * beats putting an invalid member into the union and breaking rendering
   * somewhere far from here.
   */
  it.each([null, undefined, '', 'function', 'developer'])(
    'degrades %p to assistant rather than emitting an invalid role',
    (role) => {
      expect(toMessageRole(role as string)).toBe('assistant');
    },
  );
});

describe('toChatMessage', () => {
  const dto = {
    id: 'm1',
    role: 'Assistant',
    content: 'hello',
    creationTime: '2026-08-02T10:00:00Z',
  };

  it('carries the run that wrote a reply, which tells a message taken in mid-turn from a new turn; not on a user message', () => {
    expect(toChatMessage({ ...dto, runId: 'r-1' }).runId).toBe('r-1');
    expect(toChatMessage({ ...dto, role: 'User', runId: 'r-1' }).runId).toBeUndefined();
    expect(toChatMessage(dto)).not.toHaveProperty('runId');
  });

  it('maps the wire shape onto the view model', () => {
    expect(toChatMessage(dto)).toEqual({
      id: 'm1',
      role: 'assistant',
      content: 'hello',
      createdAt: '2026-08-02T10:00:00Z',
      feedbackRating: null,
      // Absent on the wire → null, not undefined (see the rating note below).
      toolCalls: null,
      usage: null,
    });
  });

  it('keeps a stored handoff and the notices with text, so a reload shows the same lines', () => {
    const message = toChatMessage({
      ...dto,
      handoff: {
        fromProvider: 'claude', fromProviderName: 'Claude Code', toProvider: 'codex', toProviderName: 'Codex',
        turns: 4, resumed: false, level: 'compact', text: 'Switched to Codex',
      },
      notices: [{ text: 'Switched from account A to account B and continued', kind: 'sign_in_switched', at: '2026-08-02T10:00:01Z' }, { text: ' ' }],
    });
    expect(message.handoff).toEqual({ text: 'Switched to Codex', fromProviderName: 'Claude Code', toProviderName: 'Codex', turns: 4, resumed: false });
    expect(message.notices).toEqual([
      { text: 'Switched from account A to account B and continued', kind: 'sign_in_switched', at: '2026-08-02T10:00:01Z' },
    ]);
    expect(toChatMessage(dto)).not.toHaveProperty('notices');
    expect(toChatMessage({ ...dto, notices: [{ text: '' }] })).not.toHaveProperty('notices');
  });

  it('normalises a missing rating to null rather than undefined', () => {
    // `undefined` would read as "not part of this object" to a consumer doing
    // `'feedbackRating' in message`; null says "no rating yet".
    expect(toChatMessage(dto).feedbackRating).toBeNull();
    expect(toChatMessage({ ...dto, feedbackRating: true }).feedbackRating).toBe(true);
    expect(toChatMessage({ ...dto, feedbackRating: false }).feedbackRating).toBe(false);
  });

  /**
   * These used to be dropped, so a conversation looked complete while streaming
   * and then lost its tool-call blocks and token counts the moment the thread
   * was reopened - a gap nobody reports because it reads as "the history is
   * just shorter". The wire type is a JSON string, the view model wants objects.
   */
  it('parses backend-shaped toolCalls and usage (camelCase, as the SSE stream sends them)', () => {
    const m = toChatMessage({
      ...dto,
      toolCalls: '[{"name":"search","durationMs":12.3,"isSuccess":true,"error":null}]',
      usage:
        '{"inputTokens":11649,"outputTokens":20,"totalTokens":11669,"cachedInputTokens":0,"cacheCreationTokens":0}',
    });
    expect(m.toolCalls).toEqual([{ name: 'search', durationMs: 12.3, isSuccess: true, error: null }]);
    expect(m.usage).toEqual({
      inputTokens: 11649,
      outputTokens: 20,
      totalTokens: 11669,
      cachedInputTokens: 0,
      cacheCreationTokens: 0,
    });
  });

  /**
   * Rows persisted by HistoryMiddleware were serialised with System.Text.Json's
   * DEFAULT options, i.e. PascalCase - not the camelCase every frontend type and
   * the SSE stream use. Those rows are in every existing database, so the
   * adapter accepts both spellings rather than requiring a data migration.
   */
  it('accepts legacy PascalCase rows verbatim', () => {
    const m = toChatMessage({
      ...dto,
      toolCalls: '[{"Name":"search","DurationMs":12.3,"IsSuccess":false,"Error":"timeout"}]',
      usage:
        '{"InputTokens":11649,"OutputTokens":20,"TotalTokens":11669,"CachedInputTokens":0,"CacheCreationTokens":0}',
    });
    expect(m.toolCalls).toEqual([{ name: 'search', durationMs: 12.3, isSuccess: false, error: 'timeout' }]);
    expect(m.usage?.inputTokens).toBe(11649);
    expect(m.usage?.cacheCreationTokens).toBe(0);
    expect(Object.keys(m.usage ?? {})).not.toContain('InputTokens');
  });

  it('drops tool-call entries without a name rather than rendering a nameless card', () => {
    const m = toChatMessage({
      ...dto,
      toolCalls: '[{"DurationMs":1},{"Name":"ok"},"junk",null]',
    });
    expect(m.toolCalls).toEqual([{ name: 'ok' }]);
  });

  /** A message that cannot be fully understood must still render its text. */
  it.each(['not json', '', 'null', '42', '"a string"'])(
    'degrades unusable %p to null instead of throwing',
    (raw) => {
      const m = toChatMessage({ ...dto, toolCalls: raw, usage: raw });
      expect(m.toolCalls).toBeNull();
      expect(m.usage).toBeNull();
      expect(m.content).toBe('hello');
    },
  );

  it('maps a list', () => {
    expect(toChatMessages([dto, { ...dto, id: 'm2' }]).map((m) => m.id)).toEqual(['m1', 'm2']);
  });
});

describe('toThreadItem', () => {
  const dto = { id: 't1', title: 'Planning', lastActivityTime: '2026-08-02T10:00:00Z' };

  it('maps the wire shape onto the sidebar entry', () => {
    expect(toThreadItem(dto)).toEqual({
      id: 't1',
      title: 'Planning',
      updatedAt: '2026-08-02T10:00:00Z',
    });
  });

  /** A blank row in the history list looks unclickable and says nothing. */
  it.each([null, undefined, ''])('falls back to a placeholder for %p', (title) => {
    expect(toThreadItem({ ...dto, title: title as string }).title).toBe('New chat');
  });

  it('lets the product name its own untitled threads', () => {
    expect(toThreadItem({ ...dto, title: null }, 'Untitled').title).toBe('Untitled');
    expect(toThreadItems([{ ...dto, title: null }], 'Untitled')[0].title).toBe('Untitled');
  });
});
