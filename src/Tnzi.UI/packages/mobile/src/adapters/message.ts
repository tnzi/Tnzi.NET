/**
 * @tnzi/mobile/adapters/message
 *
 * Toasts for `@tnzi/core`'s `useMessage()`, drawn by the shell's engine.
 * Before the shell exists (a sign-in page shown outside it) a plain toast
 * element is used, so a message is never lost.
 */
import type { MessageAdapter, MessageOptions } from '@tnzi/core/adapters';
import { engineApp, type EngineObject } from '../engine/framework7';

const DEFAULT_DURATION = 2500;
type Kind = 'info' | 'success' | 'warning' | 'error' | 'loading';

function fallbackToast(text: string, kind: Kind, duration: number): () => void {
  if (typeof document === 'undefined') return () => {};
  const el = document.createElement('div');
  el.className = `tnzi-mobile-toast tnzi-mobile-toast--${kind}`;
  el.setAttribute('role', kind === 'error' ? 'alert' : 'status');
  el.textContent = text;
  document.body.appendChild(el);
  const remove = () => el.remove();
  if (duration > 0) setTimeout(remove, duration);
  return remove;
}

function show(text: string, kind: Kind, options: MessageOptions = {}): () => void {
  const duration = kind === 'loading' ? 0 : options.duration ?? DEFAULT_DURATION;
  const app: EngineObject = engineApp();
  if (!app?.toast) return fallbackToast(text, kind, duration);
  const toast = app.toast.create({
    text,
    position: 'center',
    cssClass: `tnzi-mobile-toast--${kind}`,
    closeTimeout: duration > 0 ? duration : undefined,
    closeButton: options.closable === true,
    destroyOnClose: true,
  });
  toast.open();
  return () => toast.close();
}

export function createMobileMessageAdapter(): MessageAdapter {
  return {
    info: (content, options) => void show(content, 'info', options),
    success: (content, options) => void show(content, 'success', options),
    warning: (content, options) => void show(content, 'warning', options),
    error: (content, options) => void show(content, 'error', options),
    loading: (content, options) => show(content, 'loading', options),
  };
}
