import { afterEach, describe, expect, it, vi } from 'vitest';
import { AiChatErrorCodes } from '@tnzi/core/services/ai';
import {
  CLIENT_MESSAGE_NOT_FOUND_ERROR_CODE,
  DUPLICATE_CLIENT_MESSAGE_ERROR_CODE,
  newClientMessageId,
} from '../../src/headless/client-message-id';

const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

afterEach(() => vi.unstubAllGlobals());

describe('newClientMessageId', () => {
  it('is a fresh version 4 UUID every time', () => {
    const a = newClientMessageId();
    const b = newClientMessageId();
    expect(a).toMatch(UUID_V4);
    expect(b).toMatch(UUID_V4);
    expect(a).not.toBe(b);
  });

  it('builds one from random bytes where randomUUID is missing (a page served over plain http)', () => {
    vi.stubGlobal('crypto', { getRandomValues: (bytes: Uint8Array) => bytes.fill(0xff) });
    expect(newClientMessageId()).toBe('ffffffff-ffff-4fff-bfff-ffffffffffff');
  });

  it('names the client message error codes as the backend does', () => {
    expect(DUPLICATE_CLIENT_MESSAGE_ERROR_CODE).toBe(AiChatErrorCodes.DuplicateClientMessage);
    expect(CLIENT_MESSAGE_NOT_FOUND_ERROR_CODE).toBe(AiChatErrorCodes.ClientMessageNotFound);
  });
});
