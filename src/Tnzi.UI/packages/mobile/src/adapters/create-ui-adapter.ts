/**
 * @tnzi/mobile/adapters/create-ui-adapter
 *
 * The composite UI adapter (`setActiveUiAdapter`): toasts, dialogs and the
 * theme, all drawn by the shell.
 */
import type { IUiAdapter } from '@tnzi/core/adapters';
import { createMobileMessageAdapter } from './message';
import { createMobileDialogAdapter } from './dialog';
import { createMobileThemeAdapter } from './theme';

export function createMobileUiAdapter(): IUiAdapter {
  return {
    message: createMobileMessageAdapter(),
    dialog: createMobileDialogAdapter(),
    theme: createMobileThemeAdapter(),
  };
}
