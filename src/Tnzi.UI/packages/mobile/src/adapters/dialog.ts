/**
 * @tnzi/mobile/adapters/dialog
 *
 * `@tnzi/core`'s `useDialog()` drawn by the shell's engine: alert, confirm
 * and prompt as native-looking dialogs. Before the shell exists the
 * browser's own dialogs answer (a confirm never answers yes by itself).
 */
import type { DialogAdapter, DialogOptions } from '@tnzi/core/adapters';
import { useI18n } from '@tnzi/core/adapters/i18n';
import { engineApp, type EngineObject } from '../engine/framework7';

function labels(options: DialogOptions = {}): { ok: string; cancel: string } {
  const { t } = useI18n();
  return { ok: options.confirmText ?? t('common.confirm'), cancel: options.cancelText ?? t('common.cancel') };
}

function title(options: DialogOptions = {}): string {
  return options.title ?? '';
}

export function createMobileDialogAdapter(): DialogAdapter {
  return {
    alert(message, options) {
      const app: EngineObject = engineApp();
      if (!app?.dialog) {
        if (typeof window !== 'undefined') window.alert(message);
        return Promise.resolve();
      }
      const { ok } = labels(options);
      return new Promise<void>((resolve) => {
        app.dialog.create({
          title: title(options),
          text: options?.content ?? message,
          buttons: [{ text: ok, strong: true, onClick: () => resolve() }],
          destroyOnClose: true,
        }).open();
      });
    },

    confirm(message, options) {
      const app: EngineObject = engineApp();
      if (!app?.dialog) {
        return Promise.resolve(typeof window !== 'undefined' && typeof window.confirm === 'function' ? window.confirm(message) : false);
      }
      const { ok, cancel } = labels(options);
      return new Promise<boolean>((resolve) => {
        app.dialog.create({
          title: title(options),
          text: options?.content ?? message,
          buttons: [
            { text: cancel, onClick: () => resolve(false) },
            { text: ok, strong: true, color: options?.type === 'error' || options?.type === 'warning' ? 'red' : undefined, onClick: () => resolve(true) },
          ],
          destroyOnClose: true,
        }).open();
      });
    },

    prompt(message, options) {
      const app: EngineObject = engineApp();
      if (!app?.dialog) {
        return Promise.resolve(typeof window !== 'undefined' && typeof window.prompt === 'function' ? window.prompt(message, options?.defaultValue ?? '') : null);
      }
      const { ok, cancel } = labels(options);
      return new Promise<string | null>((resolve) => {
        const dialog = app.dialog.create({
          title: title(options),
          text: message,
          content: '<div class="dialog-input-field input"><input type="text" class="dialog-input"></div>',
          buttons: [
            { text: cancel, onClick: () => resolve(null) },
            {
              text: ok,
              strong: true,
              onClick: (d: EngineObject) => resolve(String(d?.$el?.find?.('.dialog-input')?.val?.() ?? '')),
            },
          ],
          destroyOnClose: true,
          on: {
            // Set as properties, not written into the markup: the value and
            // placeholder are the app's text and must not be parsed as HTML.
            open: (d: EngineObject) => {
              const input = d?.$el?.find?.('.dialog-input')?.[0] as HTMLInputElement | undefined;
              if (!input) return;
              input.value = options?.defaultValue ?? '';
              if (options?.placeholder) input.placeholder = options.placeholder;
            },
            opened: (d: EngineObject) => {
              const input = d?.$el?.find?.('.dialog-input')?.[0] as HTMLInputElement | undefined;
              input?.focus();
              input?.select();
            },
          },
        });
        dialog.open();
      });
    },
  };
}
