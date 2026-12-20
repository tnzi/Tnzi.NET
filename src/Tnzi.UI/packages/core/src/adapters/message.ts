/**
 * @tnzi/core/adapters/message
 *
 * Platform-agnostic toast/message adapter.
 */

import { createAdapterSingleton } from './singleton';

/** A button inside a toast ("Undo", "Restore"). */
export interface MessageAction {
  label: string;
  /** Called when the button is pressed; the toast then closes. */
  onClick: () => void;
}

export interface MessageOptions {
  duration?: number;
  closable?: boolean;
  /**
   * A button in the toast. Shown by adapters that draw one (the phone
   * shell's); others show the text alone.
   */
  action?: MessageAction;
}

export type MessageType = 'info' | 'success' | 'warning' | 'error' | 'loading';

export interface MessageOpenOptions extends MessageOptions {
  /** Default `info`. A `loading` toast stays until it is updated to another type or closed. */
  type?: MessageType;
}

/** A toast on screen, to change or close while it shows. */
export interface MessageHandle {
  /** Replace the text; `type` changes its kind, `duration` restarts its time on screen from now. */
  update(content: string, options?: { type?: MessageType; duration?: number }): void;
  close(): void;
}

export interface MessageAdapter {
  info(content: string, options?: MessageOptions): void;
  success(content: string, options?: MessageOptions): void;
  warning(content: string, options?: MessageOptions): void;
  error(content: string, options?: MessageOptions): void;
  loading(content: string, options?: MessageOptions): () => void;
  /**
   * Show a toast and return its handle (update the text, close it).
   * Optional: `openMessage()` falls back to the methods above for an
   * adapter without it.
   */
  open?(content: string, options?: MessageOpenOptions): MessageHandle;
}

class ConsoleMessageAdapter implements MessageAdapter {
  info(content: string) {
    console.log(`[Info] ${content}`);
  }
  success(content: string) {
    console.log(`[Success] ${content}`);
  }
  warning(content: string) {
    console.warn(`[Warning] ${content}`);
  }
  error(content: string) {
    console.error(`[Error] ${content}`);
  }
  loading(content: string) {
    console.log(`[Loading] ${content}`);
    return () => console.log(`[Loading End] ${content}`);
  }
}

// ============================================
// Singleton
// ============================================

const _slot = createAdapterSingleton<MessageAdapter>('message', () => new ConsoleMessageAdapter());

export function setMessageAdapter(adapter: MessageAdapter): void {
  _slot.set(adapter);
}

export function useMessage(): MessageAdapter {
  return _slot.use();
}

export function resetMessageAdapter(): void {
  _slot.reset();
}

/**
 * Show a toast through the current adapter and get a handle to change or
 * close it: a "Deleted" toast with an "Undo" action, a "Uploading 3 of 10"
 * toast whose text follows the work.
 *
 * Adapters with `open` do it in place. For the others the handle shows the
 * new text as a new toast (a loading one closes first), and `close` can
 * only end a loading toast.
 */
export function openMessage(content: string, options: MessageOpenOptions = {}): MessageHandle {
  const adapter = useMessage();
  if (typeof adapter.open === 'function') return adapter.open(content, options);

  const { type = 'info', ...rest } = options;
  let stop: (() => void) | null = null;
  const show = (text: string, kind: MessageType, opts: MessageOptions) => {
    stop?.();
    stop = null;
    if (kind === 'loading') stop = adapter.loading(text, opts);
    else adapter[kind](text, opts);
  };
  let kind = type;
  show(content, kind, rest);
  return {
    update(text, next = {}) {
      kind = next.type ?? kind;
      show(text, kind, { ...rest, ...(next.duration !== undefined ? { duration: next.duration } : {}) });
    },
    close() {
      stop?.();
      stop = null;
    },
  };
}
