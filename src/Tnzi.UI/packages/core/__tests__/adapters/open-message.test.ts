import { afterEach, describe, expect, it, vi } from 'vitest';
import { openMessage, resetMessageAdapter, setMessageAdapter, type MessageAdapter } from '../../src/adapters/message';

afterEach(() => resetMessageAdapter());

function plainAdapter() {
  const stops: Array<ReturnType<typeof vi.fn>> = [];
  const adapter: MessageAdapter = {
    info: vi.fn(),
    success: vi.fn(),
    warning: vi.fn(),
    error: vi.fn(),
    loading: vi.fn(() => {
      const stop = vi.fn();
      stops.push(stop);
      return stop;
    }),
  };
  return { adapter, stops };
}

describe('openMessage', () => {
  it('uses the adapter\'s own open when it has one', () => {
    const handle = { update: vi.fn(), close: vi.fn() };
    const open = vi.fn(() => handle);
    setMessageAdapter({ ...plainAdapter().adapter, open });
    const action = { label: 'Undo', onClick: () => undefined };
    expect(openMessage('Deleted', { type: 'success', action })).toBe(handle);
    expect(open).toHaveBeenCalledWith('Deleted', { type: 'success', action });
  });

  it('falls back to the plain methods: updates show anew, a loading toast closes first', () => {
    const { adapter, stops } = plainAdapter();
    setMessageAdapter(adapter);
    const handle = openMessage('Uploading', { type: 'loading' });
    expect(adapter.loading).toHaveBeenCalledWith('Uploading', {});
    handle.update('Uploaded', { type: 'success', duration: 1000 });
    expect(stops[0]).toHaveBeenCalledTimes(1);
    expect(adapter.success).toHaveBeenCalledWith('Uploaded', { duration: 1000 });
    // The kind stays the last one given.
    handle.update('Uploaded again');
    expect(adapter.success).toHaveBeenLastCalledWith('Uploaded again', {});
    handle.close();
  });

  it('defaults to info and passes the action on', () => {
    const { adapter } = plainAdapter();
    setMessageAdapter(adapter);
    const action = { label: 'Undo', onClick: () => undefined };
    openMessage('Archived', { action });
    expect(adapter.info).toHaveBeenCalledWith('Archived', { action });
  });

  it('works with the console fallback', () => {
    const log = vi.spyOn(console, 'log').mockImplementation(() => undefined);
    const handle = openMessage('Hello');
    handle.update('Bye');
    handle.close();
    expect(log).toHaveBeenCalled();
    log.mockRestore();
  });
});
