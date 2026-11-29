import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { HttpClient } from '../../src/http/http';
import { normalizeApiResult, unwrapOk } from '../../src/http/response';
import { HttpError } from '../../src/errors/api-error';


/**
 * An envelope that carries `succeeded` / `success` but no `code` says nothing
 * about the status. Taking 200 for it turned a 404 into a success (or into a
 * failure whose status read 200), so callers branching on the status never saw
 * the 404. The HTTP status is the code of such a body, and a non-2xx status is
 * never read as success.
 */

describe('normalizeApiResult: envelope with code', () => {
  it('keeps the body code and flags, whatever the status', () => {
    expect(normalizeApiResult({ succeeded: false, code: 404, message: 'gone' }, 404)).toMatchObject({
      succeeded: false,
      code: 404,
      message: 'gone',
    });
    expect(normalizeApiResult({ succeeded: false, code: 409, message: 'veto' }, 200).code).toBe(409);
    expect(normalizeApiResult({ succeeded: true, code: 200, data: 1 }, 200)).toMatchObject({
      succeeded: true,
      code: 200,
      data: 1,
    });
  });
});

describe('normalizeApiResult: envelope without code on a 2xx', () => {
  it('takes the HTTP status as the code', () => {
    const result = normalizeApiResult<{ id: number }>({ succeeded: true, data: { id: 1 } }, 201);
    expect(result).toMatchObject({ succeeded: true, success: true, code: 201, data: { id: 1 } });
  });

  it('keeps a body that reports failure as failed', () => {
    const result = normalizeApiResult({ succeeded: false, message: 'refused' }, 200);
    expect(result.succeeded).toBe(false);
    expect(result.code).toBe(200);
    expect(result.message).toBe('refused');
  });

  it('still defaults to 200 when no status is given', () => {
    expect(normalizeApiResult({ succeeded: true, data: 1 }).code).toBe(200);
  });
});

describe('normalizeApiResult: envelope without code on a 4xx / 5xx', () => {
  it('fails with the HTTP status even when the body says success', () => {
    const result = normalizeApiResult({ succeeded: true, success: true, data: { title: 'x' } }, 404);
    expect(result.succeeded).toBe(false);
    expect(result.success).toBe(false);
    expect(result.code).toBe(404);
    expect(result.message).toBe('HTTP 404');
  });

  it('fails with the HTTP status and keeps the envelope message, errorCode and errorDetails', () => {
    const result = normalizeApiResult(
      { succeeded: false, message: 'Conversation not found', errorCode: 'THREAD_NOT_FOUND', errorDetails: { id: 't1' } },
      404
    );
    expect(result).toMatchObject({
      succeeded: false,
      success: false,
      code: 404,
      message: 'Conversation not found',
      errorCode: 'THREAD_NOT_FOUND',
      errorDetails: { id: 't1' },
    });
  });

  it('has the same shape as a framework error with that code', () => {
    const withoutCode = normalizeApiResult({ succeeded: false, message: 'boom' }, 500);
    const withCode = normalizeApiResult({ succeeded: false, code: 500, message: 'boom' }, 500);
    expect(withoutCode.succeeded).toBe(withCode.succeeded);
    expect(withoutCode.success).toBe(withCode.success);
    expect(withoutCode.code).toBe(withCode.code);
    expect(withoutCode.message).toBe(withCode.message);
  });

  it('reads PascalCase envelopes the same way', () => {
    const result = normalizeApiResult({ Success: true, Message: 'Bad gateway' }, 502);
    expect(result).toMatchObject({ succeeded: false, code: 502, message: 'Bad gateway' });
  });

  it('makes unwrapOk throw an HttpError carrying the status', () => {
    let thrown: unknown;
    try {
      unwrapOk(normalizeApiResult({ succeeded: true, data: null }, 404));
    } catch (error) {
      thrown = error;
    }
    expect(thrown).toBeInstanceOf(HttpError);
    expect((thrown as HttpError).statusCode).toBe(404);
  });
});

function textResponse(text: string, status: number): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    statusText: status === 404 ? 'Not Found' : 'Error',
    text: () => Promise.resolve(text),
    headers: new Headers(),
  } as unknown as Response;
}

describe('HttpClient fetch path: envelopes without code and non-JSON error bodies', () => {
  const mockFetch = vi.fn();

  beforeEach(() => {
    mockFetch.mockReset();
    vi.stubGlobal('fetch', mockFetch);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('a 404 whose envelope has no code resolves as failed 404', async () => {
    mockFetch.mockResolvedValue(textResponse(JSON.stringify({ success: true, data: null }), 404));
    const result = await new HttpClient({ baseUrl: '/api' }).get('/threads/t1');
    expect(result.succeeded).toBe(false);
    expect(result.code).toBe(404);
  });

  it('a 502 HTML page resolves as failed 502', async () => {
    mockFetch.mockResolvedValue(textResponse('<html><body>Bad Gateway</body></html>', 502));
    const result = await new HttpClient({ baseUrl: '/api' }).get('/threads');
    expect(result.succeeded).toBe(false);
    expect(result.code).toBe(502);
    expect(result.message).toBe('HTTP 502 Error');
  });
});

describe('HttpClient upload path: error bodies', () => {
  class FakeXhr {
    static reply: { status: number; text: string } = { status: 200, text: '' };
    status = 0;
    statusText = 'Error';
    responseText = '';
    timeout = 0;
    withCredentials = false;
    upload = { onprogress: null as unknown, onload: null as unknown };
    onload: (() => void) | null = null;
    onerror: (() => void) | null = null;
    ontimeout: (() => void) | null = null;
    onabort: (() => void) | null = null;
    onprogress: (() => void) | null = null;
    open() {}
    setRequestHeader() {}
    send() {
      this.status = FakeXhr.reply.status;
      this.responseText = FakeXhr.reply.text;
      queueMicrotask(() => this.onload?.());
    }
  }

  beforeEach(() => {
    vi.stubGlobal('XMLHttpRequest', FakeXhr);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('fails with the status and keeps the message of an envelope without code', async () => {
    FakeXhr.reply = { status: 413, text: JSON.stringify({ succeeded: false, message: 'File too large' }) };
    const result = await new HttpClient({ baseUrl: '/api' }).uploadFormData('/files', new FormData());
    expect(result).toMatchObject({ succeeded: false, code: 413, message: 'File too large' });
  });

  it('keeps an envelope with code as it is', async () => {
    FakeXhr.reply = { status: 400, text: JSON.stringify({ succeeded: false, code: 400, message: 'Bad type' }) };
    const result = await new HttpClient({ baseUrl: '/api' }).uploadFormData('/files', new FormData());
    expect(result).toMatchObject({ succeeded: false, code: 400, message: 'Bad type' });
  });

  it('gives the generic upload failure for a non-JSON error body', async () => {
    FakeXhr.reply = { status: 500, text: '<html>oops</html>' };
    const result = await new HttpClient({ baseUrl: '/api' }).uploadFormData('/files', new FormData());
    expect(result).toMatchObject({ succeeded: false, code: 500, message: 'Upload failed: 500 Error' });
  });
});
