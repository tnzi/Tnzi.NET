/**
 * @tnzi/mobile/adapters/message
 *
 * Toasts for `@tnzi/core`'s `useMessage()` / `openMessage()`, drawn by the
 * shell's engine. Before the shell exists (a sign-in page shown outside it)
 * a plain toast element is used, so a message is never lost.
 *
 * `open` returns a handle: `update(text, { type, duration })` changes the
 * toast in place (a loading toast that becomes "Saved" closes after its new
 * duration), `close()` ends it. `action: { label, onClick }` adds a button
 * ("Undo"); pressing it runs `onClick` and closes the toast. A toast with an
 * action stays longer by default (5 s), so there is time to reach it.
 */
import type { MessageAdapter, MessageHandle, MessageOpenOptions, MessageOptions, MessageType } from '@tnzi/core/adapters';
import { engineApp } from '../engine/framework7';
import { openEngineToast, type EngineToast } from '../engine/toast';

const DEFAULT_DURATION = 2500;
const ACTION_DURATION = 5000;

const roleOf = (kind: MessageType): 'status' | 'alert' => (kind === 'error' ? 'alert' : 'status');
const classOf = (kind: MessageType): string => `tnzi-mobile-toast--${kind}`;

function durationOf(kind: MessageType, options: MessageOptions): number {
  if (kind === 'loading') return 0;
  return options.duration ?? (options.action ? ACTION_DURATION : DEFAULT_DURATION);
}

/** The toast before the shell exists: an element of our own, same handle. */
function fallbackToast(text: string, kind: MessageType, options: MessageOptions, onClosed: () => void): EngineToast {
  if (typeof document === 'undefined') return { setText() {}, setClass() {}, close: onClosed };
  const el = document.createElement('div');
  el.className = `tnzi-mobile-toast ${classOf(kind)}`;
  el.setAttribute('role', roleOf(kind));
  const label = document.createElement('span');
  label.textContent = text;
  el.appendChild(label);
  let closed = false;
  const close = () => {
    if (closed) return;
    closed = true;
    el.remove();
    onClosed();
  };
  if (options.action) {
    const { onClick } = options.action;
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'tnzi-mobile-toast__action';
    button.textContent = options.action.label;
    button.addEventListener('click', () => {
      onClick();
      close();
    });
    el.appendChild(button);
    el.classList.add('tnzi-mobile-toast--actionable');
  }
  document.body.appendChild(el);
  return {
    setText(next) {
      label.textContent = next;
    },
    setClass(next, role) {
      el.className = `tnzi-mobile-toast ${next}${options.action ? ' tnzi-mobile-toast--actionable' : ''}`;
      el.setAttribute('role', role);
    },
    close,
  };
}

function open(text: string, options: MessageOpenOptions = {}): MessageHandle {
  let kind: MessageType = options.type ?? 'info';
  let timer: ReturnType<typeof setTimeout> | null = null;
  let closed = false;
  const stopTimer = () => {
    if (timer !== null) clearTimeout(timer);
    timer = null;
  };
  const onClosed = () => {
    closed = true;
    stopTimer();
  };

  const toast: EngineToast =
    openEngineToast(engineApp(), {
      text,
      className: classOf(kind),
      role: roleOf(kind),
      action: options.action,
      closable: options.closable === true,
      onClosed,
    }) ?? fallbackToast(text, kind, options, onClosed);

  const schedule = (duration: number) => {
    stopTimer();
    if (duration > 0 && !closed) timer = setTimeout(() => toast.close(), duration);
  };
  schedule(durationOf(kind, options));

  return {
    update(next, change = {}) {
      if (closed) return;
      toast.setText(next);
      if (change.type && change.type !== kind) {
        kind = change.type;
        toast.setClass(classOf(kind), roleOf(kind));
      }
      // The time on screen starts again from the update: the new text gets read.
      schedule(durationOf(kind, change.duration !== undefined ? { ...options, duration: change.duration } : options));
    },
    close() {
      if (closed) return;
      stopTimer();
      toast.close();
    },
  };
}

export function createMobileMessageAdapter(): MessageAdapter {
  // The plain methods return the handle as well; `MessageAdapter` types them `void`, `open` is the typed way.
  const plain = (type: MessageType) => (content: string, options?: MessageOptions) => open(content, { ...options, type });
  return {
    info: plain('info'),
    success: plain('success'),
    warning: plain('warning'),
    error: plain('error'),
    loading: (content, options) => {
      const handle = open(content, { ...options, type: 'loading' });
      return () => handle.close();
    },
    open,
  };
}
