/**
 * Http Client - HTTP client for Tnzi.NET backend
 */

import type { ApiResult, HttpMethod, RequestOptions, UploadOptions } from '../types/api';
import { createFailedApiResult, createFailedApiResultFromError } from '../errors/api-error';
import { TimeoutError } from '../errors/network-error';
import { useLogger } from '../adapters/logger';
import { normalizeApiResult } from './response';
import { truncate } from '../utils/string';
import { buildCapabilityHeaderValue, CAPABILITY_HEADER } from './capabilities';
import { DEFAULT_AUTH_CHALLENGE_CODES } from './auth-challenge';
import type { HttpResponseContext, HttpResponseMiddleware } from './middleware';

/**
 * Default request timeout in milliseconds.
 * Applies to JSON API requests and the token refresh call. Uploads use it as an
 * idle timeout (no bytes sent, or no response, for this long) rather than a cap
 * on the whole transfer, since a large file legitimately takes longer;
 * `download()` is exempt for the same reason. SSE streaming (`streamChat`) does
 * not go through HttpClient and is unaffected.
 */
export const DEFAULT_REQUEST_TIMEOUT = 30000;

/**
 * `ApiResult.errorCode` value set when a request fails because the
 * client-side timeout elapsed (distinguishes timeouts from network errors
 * and caller-initiated aborts).
 */
export const REQUEST_TIMEOUT_ERROR_CODE = 'REQUEST_TIMEOUT';

/**
 * Whether a response says up front that it carries no body: 204 / 205, or a
 * declared `Content-Length: 0`. Such a body is not read at all. The headers
 * are not the whole answer, though: a chunked empty 200 declares no length,
 * so the request path also treats an empty body text as "no body".
 */
function hasNoBody(response: Pick<Response, 'status' | 'headers'>): boolean {
  if (response.status === 204 || response.status === 205) return true;
  return response.headers?.get?.('content-length') === '0';
}

/** The result of a 2xx that answered with no body: success, no payload. */
function createEmptySuccess<T>(status: number): ApiResult<T> {
  return { succeeded: true, success: true, code: status, data: undefined };
}

/**
 * `ApiResult.errorCode` value set when a request is refused before it is sent
 * because its relative path has a dot segment (`.` / `..`, literal or
 * percent-encoded, after `/` or `\`). See {@link hasDotSegment}.
 */
export const REQUEST_PATH_REJECTED_ERROR_CODE = 'REQUEST_PATH_REJECTED';

/**
 * Whether a relative request URL's path (the part before `?` / `#`) has a
 * `.` or `..` segment. API paths never do: one appears when a value taken from
 * a link (a route param, a `?detail=edit:<id>` record id) is interpolated into
 * the path, and `fetch` would resolve it, sending the request, with the
 * signed-in user's credentials, to a different resource than the code built.
 * `%2e` counts as a dot and `\` as a separator, as the URL parser treats them.
 */
function hasDotSegment(url: string): boolean {
  const path = url.split(/[?#]/, 1)[0] ?? '';
  return /(^|[\\/])(\.|%2e){1,2}([\\/]|$)/i.test(path);
}

/**
 * The failed result for a relative URL refused by {@link hasDotSegment}, or
 * `null` when the URL may be sent. Every entry point that sends a request
 * (JSON, download, upload) asks this before it builds the URL: a download may
 * be a POST and an upload is always a write, and both carry record ids in
 * their paths like any other call.
 */
function rejectDotSegmentPath<T>(method: string, url: string): ApiResult<T> | null {
  if (/^https?:/i.test(url) || !hasDotSegment(url)) return null;
  return createFailedApiResult<T>({
    message: `Request path rejected: ${method} ${url}`,
    code: 400,
    errorCode: REQUEST_PATH_REJECTED_ERROR_CODE,
  });
}

/** Detect the DOM AbortError raised by fetch when its signal aborts. */
function isDomAbortError(error: unknown): boolean {
  return error instanceof Error && error.name === 'AbortError';
}

/**
 * Retry configuration for failed requests
 */
export interface RetryConfig {
  /** Maximum number of retries (default: 0 = no retry) */
  maxRetries?: number;
  /** Base delay in ms between retries (default: 1000) */
  baseDelay?: number;
  /** HTTP status codes to retry on (default: [408, 429, 500, 502, 503, 504]) */
  retryableStatuses?: number[];
  /** Whether to use exponential backoff (default: true) */
  exponentialBackoff?: boolean;
  /**
   * HTTP methods that may be replayed (default: `['GET']`).
   *
   * A 5xx, a gateway 502/504, a client-side timeout (408) or a dropped
   * connection does not tell the client whether the server already committed
   * the request, so replaying a write can create the same payment or record
   * twice while the caller sees one success. Add `PUT` / `DELETE` (or any
   * other method) only for endpoints you know to be idempotent.
   */
  retryMethods?: HttpMethod[];
}

/**
 * Http Client configuration
 */
export interface HttpClientConfig {
  /** Base URL for HTTP requests */
  baseUrl: string;
  /** Default headers */
  defaultHeaders?: Record<string, string>;
  /**
   * Request timeout in milliseconds (default: 30000). Set to 0 to disable.
   * Applies to JSON API requests and the token refresh call. For uploads it is
   * an idle timeout: the upload fails only after this long without progress.
   * `download()` is exempt. An explicit per-request `timeout` always caps the
   * whole request, uploads and downloads included. SSE streaming (`streamChat`)
   * does not go through HttpClient.
   */
  timeout?: number;
  /**
   * Token refresh function. When configured and a 401 response is received,
   * the client will call this function to obtain a new token and automatically
   * retry the failed request once. Concurrent 401 responses share the same
   * refresh call (mutex pattern).
   */
  refreshTokenFn?: () => Promise<string>;
  /** Unauthorized callback (401). Called when no refreshTokenFn is configured, or when refresh fails. */
  onUnauthorized?: () => void;
  /**
   * Token expired callback.
   * @deprecated Use `onUnauthorized` instead. A 401 response already implies token expiration.
   */
  onTokenExpired?: () => void;
  /**
   * Request interceptor. JSON requests only: `upload` / `uploadFormData` and
   * `download` do not pass through it.
   */
  requestInterceptor?: (config: RequestConfig) => RequestConfig | Promise<RequestConfig>;
  /**
   * Response interceptor. Same reach and timing as {@link responseMiddlewares}.
   */
  responseInterceptor?: <T>(response: ApiResult<T>) => ApiResult<T> | Promise<ApiResult<T>>;
  /**
   * Response middleware pipeline.
   *
   * Runs on JSON requests only (not uploads or downloads), and once per
   * network attempt: a 401 that the token refresh then recovers, and each
   * failed attempt that `retry` repeats, pass through it before the final
   * result does. A notifier middleware (such as `createErrorMappingMiddleware`)
   * combined with `refreshTokenFn` therefore also reports the 401 that the
   * silent refresh recovers from; skip it with that middleware's
   * `shouldNotify` (`(_, context) => context.status !== 401`) when that is
   * unwanted.
   */
  responseMiddlewares?: HttpResponseMiddleware[];
  /** Error interceptor */
  errorInterceptor?: (error: Error) => void;
  /** Retry configuration for failed requests */
  retry?: RetryConfig;
  /**
   * Whether to deduplicate concurrent identical GET requests (default: true).
   * When enabled, simultaneous GET requests that would send the same request
   * (same URL and query, bearer token, credentials mode, per-request headers
   * and timeout) share a single network call. GETs that carry an abort signal
   * or `skipAuthRefresh` never share.
   */
  deduplicateGets?: boolean;
  /**
   * Error codes that turn a 401 into an auth *challenge* instead of session
   * expiry: the envelope is returned to the caller as-is, with no token
   * refresh and no `onUnauthorized`. Defaults to the framework's step-up code
   * (`IDENTITY_STEP_UP_REQUIRED`). A step-up 401 that entered the refresh path
   * would rotate the refresh token for nothing, replay the request into the
   * same challenge and then sign the user out - the feature could never
   * complete.
   */
  authChallengeCodes?: string[];
}

/**
 * Internal request config
 */
interface RequestConfig {
  url: string;
  method: HttpMethod;
  headers?: Record<string, string>;
  params?: Record<string, unknown> | object;
  body?: unknown;
  timeout?: number;
  signal?: AbortSignal;
  withCredentials?: boolean;
  /** Auth-flow request: return 401 as-is, no refresh-retry, no onUnauthorized. */
  skipAuthRefresh?: boolean;
}

/** Where a settled result came from, as handed to {@link HttpClient.addResultListener}. */
export interface HttpResultContext {
  method: string;
  /** The request path as the caller passed it (relative to `baseUrl`, no query). */
  url: string;
}

/** Subscriber to every settled request's final result. */
export type HttpResultListener = (result: ApiResult<unknown>, context: HttpResultContext) => void;

/** Options accepted by {@link HttpClient.download}. */
export type DownloadOptions = RequestOptions & { method?: 'GET' | 'POST' };

/** Default HTTP status codes that are safe to retry */
const DEFAULT_RETRYABLE_STATUSES = [408, 429, 500, 502, 503, 504];

/** Default methods that may be retried: reads only (see {@link RetryConfig.retryMethods}). */
const DEFAULT_RETRY_METHODS: readonly HttpMethod[] = ['GET'];

/**
 * HttpClient class
 */
export class HttpClient {
  private readonly config: HttpClientConfig;
  private accessToken: string | null = null;
  /** Guards against duplicate 401 callbacks from concurrent requests */
  private unauthorizedHandled = false;
  /** Mutex: pending token refresh promise for deduplication */
  private _refreshPromise: Promise<string> | null = null;
  /** Additional unauthorized subscribers (multicast alongside config.onUnauthorized) */
  private readonly _unauthorizedListeners = new Set<() => void>();
  /** Subscribers to every settled request's final result (see addResultListener) */
  private readonly _resultListeners = new Set<HttpResultListener>();
  /** Map of inflight GET requests for deduplication */
  private _inflightGets = new Map<string, Promise<ApiResult<unknown>>>();

  constructor(config: HttpClientConfig) {
    this.config = {
      defaultHeaders: {
        'Content-Type': 'application/json',
      },
      ...config,
      // Normalize after the spread so an explicitly-passed `timeout: undefined`
      // cannot silently disable the default. Use `timeout: 0` to disable.
      timeout: config.timeout ?? DEFAULT_REQUEST_TIMEOUT,
    };
  }

  /**
   * Set access token.
   *
   * Setting a NON-EMPTY token starts a new auth cycle and re-arms the 401
   * deduplication guard. Clearing the token (`null`) deliberately does NOT:
   * clearing is what a session-expired handler does while it is being notified,
   * and re-arming there would reopen the gate mid-notification so every queued
   * 401 fires the listeners again - breaking the once-per-cycle contract
   * {@link addUnauthorizedListener} documents.
   */
  setAccessToken(token: string | null): void {
    this.accessToken = token;
    if (token) {
      this.unauthorizedHandled = false;
    }
  }

  /**
   * Get access token
   */
  getAccessToken(): string | null {
    return this.accessToken;
  }

  /**
   * GET request
   */
  async get<T>(url: string, options?: RequestOptions): Promise<ApiResult<T>> {
    return this.request<T>('GET', url, options);
  }

  /**
   * POST request
   */
  async post<T>(url: string, data?: unknown, options?: RequestOptions): Promise<ApiResult<T>> {
    return this.request<T>('POST', url, { ...options, body: data });
  }

  /**
   * PUT request
   */
  async put<T>(url: string, data?: unknown, options?: RequestOptions): Promise<ApiResult<T>> {
    return this.request<T>('PUT', url, { ...options, body: data });
  }

  /**
   * PATCH request
   */
  async patch<T>(url: string, data?: unknown, options?: RequestOptions): Promise<ApiResult<T>> {
    return this.request<T>('PATCH', url, { ...options, body: data });
  }

  /**
   * DELETE request
   */
  async delete<T>(url: string, options?: RequestOptions): Promise<ApiResult<T>> {
    return this.request<T>('DELETE', url, { ...options, body: options?.body });
  }

  /**
   * Upload file
   */
  async upload<T>(url: string, file: File, options?: UploadOptions): Promise<ApiResult<T>> {
    const formData = new FormData();
    formData.append('file', file);

    if (options?.additionalData) {
      for (const [key, value] of Object.entries(options.additionalData)) {
        formData.append(key, value);
      }
    }

    return this.uploadFormData<T>(url, formData, options);
  }

  /**
   * Upload form data with progress tracking.
   * Always resolves with ApiResult<T> instead of rejecting on errors.
   *
   * Uploads take the same 401 path as JSON requests: refresh once (sharing the
   * client-wide refresh mutex), retry, and fall through to `onUnauthorized`
   * when that fails. Previously an expired token made every upload fail with a
   * bare 401 that never reached the session-expired handler.
   */
  async uploadFormData<T>(
    url: string,
    formData: FormData,
    options?: UploadOptions
  ): Promise<ApiResult<T>> {
    const rejected = rejectDotSegmentPath<T>('POST', url);
    if (rejected) return rejected;
    const result = await this.executeUpload<T>(url, formData, options);
    const settled = this.shouldRecoverUnauthorized(result, options?.skipAuthRefresh)
      ? await this.recoverUnauthorized(result, () => this.executeUpload<T>(url, formData, options))
      : result;
    this.notifyResult(settled, { method: 'POST', url });
    return settled;
  }

  /**
   * Perform a single multipart upload over XHR (no retry, no 401 handling).
   *
   * Timeouts: an explicit per-request `timeout` caps the whole upload, as for
   * JSON requests. The instance default does NOT: it would cap the time spent
   * sending the body, and a 50 MB file on a 10 Mbps uplink needs about 40 s, so
   * every larger file failed at 30 s while the server accepts up to its own
   * size limit. Instead the instance default applies as an idle timeout: the
   * upload fails only when it makes no progress for that long (no bytes sent,
   * or no response within that long after the body was fully sent). A stalled
   * connection still settles; a slow one that keeps moving is not killed.
   */
  private executeUpload<T>(
    url: string,
    formData: FormData,
    options?: UploadOptions
  ): Promise<ApiResult<T>> {
    return new Promise((resolve) => {
      const xhr = new XMLHttpRequest();

      const fullUrl = this.buildUrl(url, options?.params);
      const timeoutMs = options?.timeout ?? 0;
      const idleTimeoutMs = options?.timeout === undefined ? (this.config.timeout ?? 0) : 0;
      const signal = options?.signal;

      let settled = false;
      let stalled = false;
      let idleTimer: ReturnType<typeof setTimeout> | undefined;

      const onCallerAbort = (): void => xhr.abort();

      const finish = (result: ApiResult<T>): void => {
        if (settled) return;
        settled = true;
        if (idleTimer !== undefined) clearTimeout(idleTimer);
        signal?.removeEventListener('abort', onCallerAbort);
        resolve(result);
      };

      // Re-armed on every sign of progress; fires only after a full idle window.
      const armIdleTimer = (): void => {
        if (idleTimeoutMs <= 0 || settled) return;
        if (idleTimer !== undefined) clearTimeout(idleTimer);
        idleTimer = setTimeout(() => {
          stalled = true;
          xhr.abort();
        }, idleTimeoutMs);
      };

      if (signal?.aborted) {
        finish(createFailedApiResultFromError<T>(new Error('Upload was aborted')));
        return;
      }

      xhr.upload.onprogress = (event) => {
        armIdleTimer();
        if (event.lengthComputable && options?.onProgress) {
          const progress = Math.round((event.loaded / event.total) * 100);
          options.onProgress(progress, event.loaded, event.total);
        }
      };
      // The body is fully sent: the server gets a fresh idle window to answer.
      xhr.upload.onload = armIdleTimer;
      xhr.onprogress = armIdleTimer;

      xhr.onabort = () => {
        if (stalled) {
          finish(createFailedApiResult<T>({
            message: `Upload timed out after ${idleTimeoutMs}ms without progress`,
            code: 408,
            errorCode: REQUEST_TIMEOUT_ERROR_CODE,
          }));
          return;
        }
        finish(createFailedApiResultFromError<T>(new Error('Upload was aborted')));
      };

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          if (xhr.status === 204 || xhr.status === 205 || xhr.responseText === '') {
            finish(createEmptySuccess<T>(xhr.status));
            return;
          }
          try {
            const response = normalizeApiResult<T>(JSON.parse(xhr.responseText), xhr.status);
            finish(response);
          } catch {
            finish(createFailedApiResultFromError<T>(
              new Error('Invalid JSON response'),
              { code: xhr.status }
            ));
          }
        } else {
          // A JSON object body goes through the same rule as the fetch path,
          // with the status: an envelope with `code` speaks for itself, one
          // without `code` (or a ProblemDetails / gateway body) fails with
          // this status. Anything else gets the generic upload failure.
          try {
            const raw = JSON.parse(xhr.responseText);
            if (raw && typeof raw === 'object') {
              finish(normalizeApiResult<T>(raw, xhr.status));
              return;
            }
          } catch {
            // Response is not valid JSON, create a failed result
          }
          finish(createFailedApiResult<T>({
            message: `Upload failed: ${xhr.status} ${xhr.statusText}`,
            code: xhr.status,
          }));
        }
      };

      xhr.onerror = () => {
        finish(createFailedApiResultFromError<T>(
          new Error('Network error during upload'),
        ));
      };

      xhr.ontimeout = () => {
        finish(createFailedApiResult<T>({
          message: `Upload timed out after ${timeoutMs}ms`,
          code: 408,
          errorCode: REQUEST_TIMEOUT_ERROR_CODE,
        }));
      };

      xhr.open('POST', fullUrl);

      // Set authorization header
      if (this.accessToken) {
        xhr.setRequestHeader('Authorization', `Bearer ${this.accessToken}`);
      }

      // Set custom headers (excluding Content-Type for FormData)
      if (this.config.defaultHeaders) {
        for (const [key, value] of Object.entries(this.config.defaultHeaders)) {
          if (key.toLowerCase() !== 'content-type') {
            xhr.setRequestHeader(key, value);
          }
        }
      }

      if (options?.headers) {
        for (const [key, value] of Object.entries(options.headers)) {
          xhr.setRequestHeader(key, value);
        }
      }

      // Uploads bypass buildHeaders (XHR, for progress events), so the capability declaration
      // has to be repeated here. Omitting it would make uploads the one request kind that
      // silently negotiates as an old client.
      const capabilities = buildCapabilityHeaderValue();
      if (capabilities && !options?.headers?.[CAPABILITY_HEADER]) {
        xhr.setRequestHeader(CAPABILITY_HEADER, capabilities);
      }

      if (timeoutMs > 0) {
        xhr.timeout = timeoutMs;
      }

      if (options?.withCredentials) {
        xhr.withCredentials = true;
      }

      signal?.addEventListener('abort', onCallerAbort);
      armIdleTimer();
      xhr.send(formData);
    });
  }

  /**
   * Download file. Returns ApiResult<Blob> for consistent error handling.
   *
   * Downloads are exempt from the default request timeout - large files can
   * legitimately take longer than {@link DEFAULT_REQUEST_TIMEOUT}. An explicit
   * per-request `timeout` is still honored when provided.
   *
   * Defaults to GET; pass `method: 'POST'` with `body` for export endpoints
   * that take a query payload (e.g. filtered CSV exports).
   *
   * Downloads take the same 401 path as JSON requests and uploads: refresh
   * once (sharing the client-wide refresh mutex), retry, and fall through to
   * `onUnauthorized` when that fails. A page left open past the access-token
   * lifetime whose first action is an export used to get a bare
   * "Download failed: 401" with no refresh and no redirect.
   */
  async download(url: string, options?: DownloadOptions): Promise<ApiResult<Blob>> {
    const rejected = rejectDotSegmentPath<Blob>(options?.method ?? 'GET', url);
    if (rejected) return rejected;
    const result = await this.executeDownload(url, options);
    const settled = this.shouldRecoverUnauthorized(result, options?.skipAuthRefresh)
      ? await this.recoverUnauthorized(result, () => this.executeDownload(url, options))
      : result;
    this.notifyResult(settled, { method: options?.method ?? 'GET', url });
    return settled;
  }

  /**
   * Perform a single download (no retry, no 401 handling).
   */
  private async executeDownload(url: string, options?: DownloadOptions): Promise<ApiResult<Blob>> {
    const timeoutMs = options?.timeout ?? 0;
    const timeout = this.createTimeoutSignal(timeoutMs, options?.signal);
    const method = options?.method ?? 'GET';
    try {
      const fullUrl = this.buildUrl(url, options?.params);
      const headers = this.buildHeaders(options?.headers) as Record<string, string>;
      const hasBody = options?.body !== undefined && options.body !== null;
      if (hasBody && !headers['Content-Type']) {
        headers['Content-Type'] = 'application/json';
      }

      const response = await fetch(fullUrl, {
        method,
        headers,
        body: hasBody ? JSON.stringify(options!.body) : undefined,
        signal: timeout.signal,
        credentials: options?.withCredentials ? 'include' : 'same-origin',
      });

      if (!response.ok) {
        return this.readFailedDownload(response);
      }

      const blob = await response.blob();
      return {
        succeeded: true,
        success: true,
        code: 200,
        data: blob,
      } as ApiResult<Blob>;
    } catch (error) {
      if (timeout.timedOut() && isDomAbortError(error)) {
        return createFailedApiResult<Blob>({
          message: `${new TimeoutError(timeoutMs).message}: ${method} ${url}`,
          code: 408,
          errorCode: REQUEST_TIMEOUT_ERROR_CODE,
        });
      }
      return createFailedApiResultFromError<Blob>(error);
    } finally {
      timeout.dispose();
    }
  }

  /**
   * Resolve relative URL to absolute URL using configured baseUrl.
   */
  resolveUrl(url: string, params?: Record<string, unknown> | object): string {
    return this.buildUrl(url, params);
  }

  /**
   * Core request method with GET deduplication, retry, and 401 refresh support.
   */
  private async request<T>(
    method: RequestConfig['method'],
    url: string,
    options?: RequestOptions & { body?: unknown }
  ): Promise<ApiResult<T>> {
    let config: RequestConfig = {
      url,
      method,
      headers: options?.headers,
      params: options?.params,
      body: options?.body,
      timeout: options?.timeout ?? this.config.timeout,
      signal: options?.signal,
      withCredentials: options?.withCredentials,
      skipAuthRefresh: options?.skipAuthRefresh,
    };

    // Apply request interceptor
    if (this.config.requestInterceptor) {
      config = await this.config.requestInterceptor(config);
    }

    const rejected = rejectDotSegmentPath<T>(config.method, config.url);
    if (rejected) return rejected;

    // GET deduplication: reuse inflight promise for identical GET URLs.
    //
    // Only signal-free GETs take part. The dedup key is the resolved URL and
    // cannot encode an AbortSignal, so a signal-bearing caller that aborts
    // would cancel the shared fetch out from under every other subscriber.
    // Worse, a caller that joins a just-aborted entry receives that abort as
    // an ordinary failed result while its OWN signal is still un-aborted, so
    // it cannot recognise the failure as a cancellation and drops the list
    // into an error state (cancel-then-refetch, as DataQueryController does).
    // Callers that pass a signal are exactly the cancel-and-refetch ones, and
    // they gain nothing from sharing a request anyway.
    //
    // Auth-flow requests (`skipAuthRefresh`) never take part either, in either
    // direction. The access-profile read issued from inside a token refresh
    // used to join an ordinary GET of the same URL that was itself waiting on
    // that refresh: each waited on the other until the 30s refresh timeout
    // signed the user out. And an ordinary caller joining an auth-flow request
    // would inherit its "never refresh on 401" handling.
    if (method === 'GET' && this.config.deduplicateGets !== false && !config.signal && !config.skipAuthRefresh) {
      const dedupKey = this.buildDedupKey(config);
      const inflight = this._inflightGets.get(dedupKey);
      if (inflight) {
        // Return shallow clone to prevent shared mutation across callers
        return inflight.then(r => ({ ...r })) as Promise<ApiResult<T>>;
      }

      // Observed once here, not per joiner: listeners hear about each request
      // that went to the network, however many callers shared it.
      const promise = this.observeResult(config, this.executeWithRetry<T>(config, false));
      this._inflightGets.set(dedupKey, promise as Promise<ApiResult<unknown>>);
      promise.finally(() => this._inflightGets.delete(dedupKey));
      return promise;
    }

    return this.observeResult(config, this.executeWithRetry<T>(config, false));
  }

  /** Report a JSON request's final result to the result listeners. */
  private async observeResult<T>(config: RequestConfig, pending: Promise<ApiResult<T>>): Promise<ApiResult<T>> {
    const result = await pending;
    this.notifyResult(result, { method: config.method, url: config.url });
    return result;
  }

  /**
   * Two GETs share one network call only when they would send the same
   * request: same URL and query, same bearer token, same credentials mode, same
   * per-request headers and timeout. The URL alone is not enough - a GET issued
   * right after a sign-in or token change would otherwise receive the response
   * to a request sent with the previous identity.
   */
  private buildDedupKey(config: RequestConfig): string {
    const headers = Object.entries(config.headers ?? {})
      .map(([name, value]) => [name.toLowerCase(), value] as const)
      .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
    return JSON.stringify([
      this.buildUrl(config.url, config.params),
      this.accessToken ?? '',
      config.withCredentials === true,
      config.timeout ?? null,
      headers,
    ]);
  }

  /**
   * Execute request with retry logic and 401 refresh support.
   * @param isRetryAfterRefresh - true if this is a retry after token refresh (prevents infinite loop)
   */
  private async executeWithRetry<T>(config: RequestConfig, isRetryAfterRefresh: boolean): Promise<ApiResult<T>> {
    const retryConfig = this.config.retry;
    const maxRetries = retryConfig?.maxRetries ?? 0;
    const baseDelay = retryConfig?.baseDelay ?? 1000;
    const retryableStatuses = retryConfig?.retryableStatuses ?? DEFAULT_RETRYABLE_STATUSES;
    const exponentialBackoff = retryConfig?.exponentialBackoff !== false;
    // A replayed write is worse than a surfaced error: only the configured
    // (by default read-only) methods are retried at all.
    const retryMethods = retryConfig?.retryMethods ?? DEFAULT_RETRY_METHODS;
    const method = config.method.toUpperCase();
    const methodRetryable = retryMethods.some((m) => m.toUpperCase() === method);

    let lastResult: ApiResult<T> | undefined;

    for (let attempt = 0; attempt <= maxRetries; attempt++) {
      // Wait before retry (skip delay on first attempt)
      if (attempt > 0) {
        const delay = exponentialBackoff
          ? baseDelay * Math.pow(2, attempt - 1)
          : baseDelay;
        await this.sleep(delay, config.signal);
        // The caller cancelled (during the last attempt, which then reported
        // the abort as an ordinary failure, or while we were backing off):
        // never send again, stop with what we have.
        if (config.signal?.aborted) {
          return lastResult!;
        }
      }

      lastResult = await this.executeRequest<T>(config);

      // Handle 401 with auto-refresh (only if not already a retry after
      // refresh, and never for auth-flow requests themselves: the refresh
      // and logout calls issued during a refresh cycle would otherwise
      // re-enter the refresh mutex and deadlock until its timeout).
      if (!isRetryAfterRefresh && this.shouldRecoverUnauthorized(lastResult, config.skipAuthRefresh)) {
        return this.recoverUnauthorized(lastResult, () => this.executeWithRetry<T>(config, true));
      }

      // Check if we should retry on other status codes
      const statusCode = lastResult.code;
      if (attempt < maxRetries && methodRetryable && retryableStatuses.includes(statusCode)) {
        continue;
      }

      return lastResult;
    }

    // Should not reach here, but return last result as safety
    return lastResult!;
  }

  /**
   * Whether a result is a 401 the client should try to recover from by
   * refreshing the token. Three things opt out:
   * - the request is part of the auth flow itself (`skipAuthRefresh`), so a
   *   401 means "bad credentials" / "session already dead";
   * - the 401 is an auth *challenge* ({@link HttpClientConfig.authChallengeCodes}),
   *   where the session is fine and the caller has to answer the challenge;
   * - it is not a 401 at all.
   */
  private shouldRecoverUnauthorized(result: ApiResult<unknown>, skipAuthRefresh?: boolean): boolean {
    return result.code === 401 && !skipAuthRefresh && !this.isAuthChallenge(result);
  }

  /** Whether a failed envelope carries one of the configured challenge codes. */
  private isAuthChallenge(result: ApiResult<unknown>): boolean {
    if (!result.errorCode) {
      return false;
    }
    const codes = this.config.authChallengeCodes ?? DEFAULT_AUTH_CHALLENGE_CODES;
    return codes.includes(result.errorCode);
  }

  /**
   * The 401 tail shared by JSON requests, uploads and downloads: refresh once
   * (through the client-wide mutex), retry, and notify the unauthorized
   * handlers when the retry is still rejected.
   *
   * Either refresh threw (`refreshTokenFn` rejected, and `tryRefreshAndRetry`
   * already notified), or refresh "succeeded" but the retry still 401'd (stale
   * token / backend revoked the session). The second case must notify here
   * too - otherwise the only signal the consumer's session-expired handler
   * ever sees is the first scenario, and a backend-side revoke would leave the
   * user stuck on an API-error loop without a redirect.
   */
  private async recoverUnauthorized<T>(
    original: ApiResult<T>,
    retry: () => Promise<ApiResult<T>>,
  ): Promise<ApiResult<T>> {
    const retried = await this.tryRefreshAndRetry<T>(retry);
    if (retried && retried.code !== 401) {
      return retried;
    }
    // A challenge on the retry is the endpoint's answer to a now-valid
    // session (expired token on a step-up endpoint), not a revoked one.
    if (retried?.code === 401 && !this.isAuthChallenge(retried)) {
      this.notifyUnauthorized();
    }
    return retried ?? original;
  }

  /**
   * Turn a failed download response into a full envelope.
   *
   * Failed downloads carry the server's ApiResult envelope (or plain text).
   * Everything on it is kept - `message` so actionable guidance ("narrow the
   * date range") reaches the caller instead of a bare status line, and
   * `errorCode` / `errorDetails` so a step-up challenge on a protected
   * download is recognisable as one.
   */
  private async readFailedDownload(response: Response): Promise<ApiResult<Blob>> {
    const fallback = `Download failed: ${response.status} ${response.statusText}`;
    let text = '';
    try {
      text = await response.text();
    } catch {
      // keep the generic message when the body is unreadable
    }
    if (!text) {
      return createFailedApiResult<Blob>({ message: fallback, code: response.status });
    }
    try {
      const raw = JSON.parse(text) as unknown;
      if (raw && typeof raw === 'object') {
        // With the status: a non-envelope body (ProblemDetails, a gateway
        // page) then yields its title / detail instead of the generic line.
        const envelope = normalizeApiResult<never>(raw as Record<string, unknown>, response.status);
        return createFailedApiResult<Blob>({
          message: envelope.message || fallback,
          code: response.status,
          errorCode: envelope.errorCode,
          details: envelope.errorDetails,
        });
      }
      return createFailedApiResult<Blob>({ message: fallback, code: response.status });
    } catch {
      return createFailedApiResult<Blob>({ message: truncate(text, 500, ''), code: response.status });
    }
  }

  /**
   * Try to refresh the token, then run `retry` with the new one.
   * Uses mutex pattern: concurrent 401s share the same refresh promise.
   * Returns the retry result on success, or null if refresh is not available or failed.
   */
  private async tryRefreshAndRetry<T>(retry: () => Promise<ApiResult<T>>): Promise<ApiResult<T> | null> {
    const newToken = await this.refreshAccessToken();
    // Refresh unavailable, failed, or timed out - waiters fall back to the
    // original 401 result (executeWithRetry returns `lastResult` on null).
    if (newToken === null) {
      return null;
    }
    // Retry the original request once with the new token
    return await retry();
  }

  /**
   * Refresh the access token through the same mutex the 401 retry path uses,
   * and store the result on the client.
   *
   * For transports that bypass `request()` - an SSE stream is a raw `fetch`
   * that copies the bearer token out of this client - so they can join the
   * auth cycle instead of re-implementing it: on a 401 from such a transport,
   * call this, retry once with the returned token, and call
   * {@link reportUnauthorized} if the retry still fails.
   *
   * Concurrent callers (including JSON requests retrying their own 401) share
   * one `refreshTokenFn()` call. Resolves to the new token, or `null` when no
   * `refreshTokenFn` is configured or the refresh failed / timed out - in
   * which case the unauthorized handlers have already been notified, exactly
   * as they are for a JSON request whose refresh fails.
   */
  async refreshAccessToken(): Promise<string | null> {
    if (!this.config.refreshTokenFn) {
      this.notifyUnauthorized();
      return null;
    }

    try {
      // Mutex: if a refresh is already in progress, wait for it.
      // The refresh call is wrapped with a timeout so a refreshTokenFn that
      // never settles cannot deadlock the mutex - without it, every queued
      // request would await a forever-pending promise and freeze the app.
      if (!this._refreshPromise) {
        this._refreshPromise = this.withRefreshTimeout(this.config.refreshTokenFn());
      }
      const newToken = await this._refreshPromise;
      this.setAccessToken(newToken);
      return newToken;
    } catch {
      // Refresh failed, threw, or timed out.
      this.notifyUnauthorized();
      return null;
    } finally {
      // Reset the mutex so subsequent requests can attempt a fresh refresh.
      this._refreshPromise = null;
    }
  }

  /**
   * Report an unrecoverable 401 seen by a transport that bypasses `request()`
   * (a refreshed token was still rejected by an SSE stream, for one), so the
   * config-level `onUnauthorized` and every {@link addUnauthorizedListener}
   * subscriber fire exactly as they do for a JSON request. Deduplicated per
   * auth cycle like the built-in path.
   */
  reportUnauthorized(): void {
    this.notifyUnauthorized();
  }

  /**
   * Wrap the consumer-provided refresh promise with the client timeout so a
   * `refreshTokenFn()` that never settles cannot permanently block the
   * refresh mutex. Follows the instance `timeout` (0 disables, like requests).
   */
  private withRefreshTimeout(promise: Promise<string>): Promise<string> {
    const timeoutMs = this.config.timeout ?? DEFAULT_REQUEST_TIMEOUT;
    if (timeoutMs <= 0) {
      return promise;
    }
    return new Promise<string>((resolve, reject) => {
      const timer = setTimeout(() => reject(new TimeoutError(timeoutMs)), timeoutMs);
      // Attach handlers to the original promise so a late settlement after
      // the timeout neither leaks the timer nor raises an unhandled rejection.
      promise.then(
        (value) => {
          clearTimeout(timer);
          resolve(value);
        },
        (error) => {
          clearTimeout(timer);
          reject(error);
        },
      );
    });
  }

  /**
   * Subscribe to session-expired notifications in ADDITION to the
   * config-level `onUnauthorized` callback. Lets framework layers (e.g.
   * `@tnzi/ui-admin`'s built-in login redirect) react to an unrecoverable
   * 401 without displacing the consumer's own handler. Listeners share the
   * same dedup guard as `onUnauthorized` (once per auth cycle) and fire
   * after it. Returns an unsubscribe function.
   */
  addUnauthorizedListener(listener: () => void): () => void {
    this._unauthorizedListeners.add(listener);
    return () => this._unauthorizedListeners.delete(listener);
  }

  /**
   * Subscribe to the FINAL result of every request this client settles: JSON
   * requests (after retries and the 401 refresh), uploads and downloads. One
   * call per request that went to the network; GETs shared by deduplication
   * report once. Requests the client refuses before sending (dot-segment
   * paths) are not reported.
   *
   * For cross-cutting reactions to a server-wide condition that any endpoint
   * can answer with, such as the billing gate's 402: the subscriber reads the
   * envelope and decides. Listeners must not throw (a throwing listener is
   * logged and skipped) and cannot change the result. Returns an unsubscribe
   * function.
   */
  addResultListener(listener: HttpResultListener): () => void {
    this._resultListeners.add(listener);
    return () => this._resultListeners.delete(listener);
  }

  private notifyResult(result: ApiResult<unknown>, context: HttpResultContext): void {
    for (const listener of this._resultListeners) {
      try {
        listener(result, context);
      } catch (error) {
        useLogger().error('Result listener threw:', error);
      }
    }
  }

  /**
   * Trigger the unauthorized handler (deduplicated - only fires once per auth cycle).
   */
  private notifyUnauthorized(): void {
    if (this.unauthorizedHandled) {
      return;
    }
    this.unauthorizedHandled = true;
    const handler = this.config.onUnauthorized ?? this.config.onTokenExpired;
    // Isolate each callback so one throwing handler cannot silence the rest
    // (the redirect listener must still run when the consumer handler throws).
    try {
      handler?.();
    } catch (error) {
      useLogger().error('onUnauthorized handler threw:', error);
    }
    for (const listener of this._unauthorizedListeners) {
      try {
        listener();
      } catch (error) {
        useLogger().error('Unauthorized listener threw:', error);
      }
    }
  }

  /**
   * Execute a single HTTP request (no retry logic).
   * Enforces the request timeout (per-request override > instance config >
   * {@link DEFAULT_REQUEST_TIMEOUT}; 0 disables) so a hung connection always
   * settles instead of leaving callers awaiting forever.
   */
  private async executeRequest<T>(config: RequestConfig): Promise<ApiResult<T>> {
    const timeoutMs = config.timeout ?? this.config.timeout ?? DEFAULT_REQUEST_TIMEOUT;
    const timeout = this.createTimeoutSignal(timeoutMs, config.signal);

    try {
      const fullUrl = this.buildUrl(config.url, config.params);
      const isFormData = config.body instanceof FormData;
      const headers = this.buildHeaders(config.headers);
      if (isFormData) {
        // Let the browser set multipart/form-data with the correct boundary;
        // a forced application/json Content-Type would corrupt the upload.
        delete (headers as Record<string, string>)['Content-Type'];
        delete (headers as Record<string, string>)['content-type'];
      }

      // `false`, `0` and `''` are bodies too: a `[FromBody] bool` endpoint
      // must receive `false`, not an empty request. Same rule as download.
      const hasJsonBody = config.body !== undefined && config.body !== null;
      const response = await fetch(fullUrl, {
        method: config.method,
        headers,
        body: isFormData
          ? (config.body as FormData)
          : hasJsonBody
            ? JSON.stringify(config.body)
            : undefined,
        signal: timeout.signal,
        credentials: config.withCredentials ? 'include' : 'same-origin',
      });

      let data: ApiResult<T>;
      try {
        // A 2xx that carries no body is a success with nothing to hand back,
        // not a JSON error. The headers cannot always tell: 204 / 205 and a
        // declared zero length can, but a chunked empty 200 declares no
        // length at all. So the body is read as text first and an empty text
        // counts as no body, the same rule the upload path applies to
        // `responseText`. Only a body that is there and does not parse is an
        // "Invalid JSON response".
        // The status goes along with the body: a 4xx/5xx whose JSON body is
        // not an envelope (ProblemDetails, a gateway error page) must not
        // normalise to success just because it parsed.
        const text = hasNoBody(response) ? '' : await response.text();
        data = response.ok && text === ''
          ? createEmptySuccess<T>(response.status)
          : normalizeApiResult<T>(JSON.parse(text), response.status);
      } catch (parseError) {
        // An abort during body read (timeout or caller cancellation) is not
        // a JSON problem - rethrow and let the outer catch classify it.
        if (isDomAbortError(parseError)) {
          throw parseError;
        }
        // Non-JSON response (e.g., 502/503 HTML pages)
        if (!response.ok) {
          data = createFailedApiResult<T>({
            message: `HTTP ${response.status} ${response.statusText}`,
            code: response.status,
          });
        } else {
          data = createFailedApiResult<T>({
            message: 'Invalid JSON response',
            code: response.status,
          });
        }
      }

      // Apply response interceptor
      if (this.config.responseInterceptor) {
        data = await this.config.responseInterceptor(data);
      }

      // Apply response middlewares
      if (this.config.responseMiddlewares?.length) {
        const context: HttpResponseContext = {
          method: config.method,
          url: config.url,
          fullUrl,
          status: response.status,
        };
        for (const middleware of this.config.responseMiddlewares) {
          data = await middleware(data, context);
        }
      }

      return data;
    } catch (error) {
      // Classify client-side timeouts distinctly from network errors and
      // caller-initiated aborts so consumers can react accordingly.
      if (timeout.timedOut() && isDomAbortError(error)) {
        const timeoutError = new TimeoutError(timeoutMs);
        this.config.errorInterceptor?.(timeoutError);
        return createFailedApiResult<T>({
          message: `${timeoutError.message}: ${config.method} ${config.url}`,
          code: 408,
          errorCode: REQUEST_TIMEOUT_ERROR_CODE,
        });
      }

      // Apply error interceptor
      if (this.config.errorInterceptor) {
        this.config.errorInterceptor(error as Error);
      }

      // Return normalized failed result
      return createFailedApiResultFromError<T>(error);
    } finally {
      // Always clear the pending timer - previously it leaked whenever
      // fetch itself rejected (network error / abort before response).
      timeout.dispose();
    }
  }

  /**
   * Create an abort signal that fires after `timeoutMs`, merged with an
   * optional caller-provided signal. The returned `dispose()` must be called
   * once the request settles to avoid timer leaks; `timedOut()` reports
   * whether the abort was caused by the timeout (vs caller cancellation).
   * A `timeoutMs` of 0 (or less) disables the timeout entirely and passes
   * the caller signal through untouched.
   */
  private createTimeoutSignal(timeoutMs: number, userSignal?: AbortSignal): {
    signal: AbortSignal | undefined;
    timedOut: () => boolean;
    dispose: () => void;
  } {
    if (timeoutMs <= 0) {
      return { signal: userSignal, timedOut: () => false, dispose: () => {} };
    }

    const controller = new AbortController();
    let fired = false;
    const timer = setTimeout(() => {
      fired = true;
      controller.abort();
    }, timeoutMs);

    const signal = userSignal
      ? 'any' in AbortSignal
        ? AbortSignal.any([controller.signal, userSignal])
        : this.combineSignals(controller.signal, userSignal)
      : controller.signal;

    return {
      signal,
      timedOut: () => fired,
      dispose: () => clearTimeout(timer),
    };
  }

  /**
   * Combine two AbortSignals into one (fallback for browsers without AbortSignal.any)
   */
  private combineSignals(signal1: AbortSignal, signal2: AbortSignal): AbortSignal {
    const combined = new AbortController();

    const onAbort = () => {
      combined.abort();
      signal1.removeEventListener('abort', onAbort);
      signal2.removeEventListener('abort', onAbort);
    };
    signal1.addEventListener('abort', onAbort);
    signal2.addEventListener('abort', onAbort);

    // If either signal is already aborted, abort immediately
    if (signal1.aborted || signal2.aborted) {
      onAbort();
    }

    return combined.signal;
  }

  /**
   * Sleep for the specified duration in milliseconds. Resolves early when
   * `signal` aborts, so a cancelled request does not sit out its backoff.
   */
  private sleep(ms: number, signal?: AbortSignal): Promise<void> {
    return new Promise((resolve) => {
      if (signal?.aborted) {
        resolve();
        return;
      }
      const onAbort = () => {
        clearTimeout(timer);
        resolve();
      };
      const timer = setTimeout(() => {
        signal?.removeEventListener('abort', onAbort);
        resolve();
      }, ms);
      signal?.addEventListener('abort', onAbort, { once: true });
    });
  }

  /**
   * Build full URL with query params
   */
  private buildUrl(url: string, params?: Record<string, unknown> | object): string {
    const fullUrl = url.startsWith('http') ? url : `${this.config.baseUrl}${url}`;

    if (!params || Object.keys(params).length === 0) {
      return fullUrl;
    }

    const searchParams = new URLSearchParams();
    for (const [key, value] of Object.entries(params)) {
      if (value !== undefined && value !== null) {
        if (Array.isArray(value)) {
          for (const item of value) {
            searchParams.append(key, String(item));
          }
        } else if (value instanceof Date) {
          searchParams.append(key, value.toISOString());
        } else {
          searchParams.append(key, String(value));
        }
      }
    }

    const separator = fullUrl.includes('?') ? '&' : '?';
    return `${fullUrl}${separator}${searchParams.toString()}`;
  }

  /**
   * Build headers with auth token
   */
  private buildHeaders(customHeaders?: Record<string, string>): HeadersInit {
    const headers: Record<string, string> = {
      ...this.config.defaultHeaders,
      ...customHeaders,
    };

    if (this.accessToken) {
      headers['Authorization'] = `Bearer ${this.accessToken}`;
    }

    // Capability declaration must travel on every request: the server decides per request which
    // protocol path is safe, and silence there means "old client, use the old path".
    // Absent entirely when nothing is declared, which is the default.
    const capabilities = buildCapabilityHeaderValue();
    if (capabilities && !headers[CAPABILITY_HEADER]) {
      headers[CAPABILITY_HEADER] = capabilities;
    }

    return headers;
  }
}

/**
 * Create HTTP client instance
 */
export function createHttpClient(config: HttpClientConfig): HttpClient {
  return new HttpClient(config);
}
