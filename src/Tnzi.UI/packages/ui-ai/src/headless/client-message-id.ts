/**
 * The client's own id for a message the user writes (`ChatRequestDto.clientMessageId`,
 * `QueueMessageRequestDto.clientMessageId`). A conversation keeps one user message per id, so a
 * request that broke off can be asked about (`getClientMessage`) or sent again under the same id
 * without starting a second turn: the server answers 409 `AI_DUPLICATE_CLIENT_MESSAGE` instead.
 */

/** Error code of a send whose client id the conversation already has: it got through earlier (`errorDetails` is a `ClientMessageDto`). */
export const DUPLICATE_CLIENT_MESSAGE_ERROR_CODE = 'AI_DUPLICATE_CLIENT_MESSAGE';

/** Error code of a client id no conversation has: the message did not get through. */
export const CLIENT_MESSAGE_NOT_FOUND_ERROR_CODE = 'AI_CLIENT_MESSAGE_NOT_FOUND';

/**
 * A fresh id for one message (a version 4 UUID, the form the server binds). `crypto.randomUUID` exists
 * only in a secure context (https, localhost); a page served over plain http builds one from
 * `crypto.getRandomValues`, which every browser has.
 */
export function newClientMessageId(): string {
  const source = globalThis.crypto;
  if (typeof source?.randomUUID === 'function') return source.randomUUID();
  const bytes = new Uint8Array(16);
  if (typeof source?.getRandomValues === 'function') source.getRandomValues(bytes);
  else for (let i = 0; i < bytes.length; i += 1) bytes[i] = Math.floor(Math.random() * 256);
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40;
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80;
  const hex = [...bytes].map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}
