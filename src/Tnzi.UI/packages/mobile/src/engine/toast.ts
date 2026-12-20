/**
 * A toast drawn by the engine, built here as an element of our own so its
 * text is always text (the engine's own template inserts it as HTML) and can
 * change while it shows. With an action the engine's close button carries
 * the action's label: pressing it runs the action and closes the toast.
 */
import type { EngineObject } from './framework7';

export interface EngineToastOptions {
  text: string;
  /** Extra class on the toast element. */
  className: string;
  role: 'status' | 'alert';
  /** A button: its label and what pressing it does (the toast closes after). */
  action?: { label: string; onClick: () => void };
  /** A close button (ignored with an action: the action's button closes it too). */
  closable?: boolean;
  /** Called once the toast has closed, whatever closed it. */
  onClosed?: () => void;
}

export interface EngineToast {
  setText(text: string): void;
  setClass(className: string, role: 'status' | 'alert'): void;
  close(): void;
}

/** The engine's toast, or null when the engine has no toast module or no app yet. */
export function openEngineToast(app: EngineObject | undefined, options: EngineToastOptions): EngineToast | null {
  if (!app?.toast || typeof document === 'undefined') return null;
  const isIos = app.theme === 'ios';

  const el = document.createElement('div');
  el.className = `toast toast-center ${options.className}`;
  el.setAttribute('role', options.role);
  const content = document.createElement('div');
  content.className = 'toast-content';
  const text = document.createElement('div');
  text.className = 'toast-text';
  text.textContent = options.text;
  content.appendChild(text);
  const buttonLabel = options.action?.label ?? (options.closable ? 'OK' : undefined);
  if (buttonLabel !== undefined) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = `toast-button button${isIos ? ' button-round' : ''}`;
    button.textContent = buttonLabel;
    content.appendChild(button);
  }
  el.appendChild(content);

  let className = options.className;
  const toast = app.toast.create({
    el,
    // The engine wires its `.toast-button` to close the toast, and says so.
    closeButton: buttonLabel !== undefined,
    destroyOnClose: true,
    on: {
      closeButtonClick: () => options.action?.onClick(),
      closed: () => options.onClosed?.(),
    },
  });
  toast.open();

  return {
    setText(next) {
      text.textContent = next;
    },
    setClass(next, role) {
      if (next !== className) {
        el.classList.remove(...className.split(/\s+/).filter(Boolean));
        el.classList.add(...next.split(/\s+/).filter(Boolean));
        className = next;
      }
      el.setAttribute('role', role);
    },
    close() {
      toast.close();
    },
  };
}
