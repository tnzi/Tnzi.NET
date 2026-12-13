/**
 * A viewing dialog kept in the address: a file, one run of an automation, a
 * news item. Like `useListDetail`, but the detail opens over the list in a
 * dialog instead of replacing it.
 *
 *   const file = useQueryDialog({ param: 'file', router })   // ?file=<id>
 *   file.value.value                                          // the id shown, or null
 *   file.open(id)                                             // push ?file=<id>
 *   <TDialog v-model="file.isOpen.value" :close-on-back="false">
 *
 * Opening pushes a history entry, so back (a phone's back gesture too) closes
 * the dialog and a copied address opens the page with the dialog over it.
 * Closing (Escape, the close button, the backdrop) goes back in history when
 * the dialog was opened from the page in this visit, and replaces the address
 * without the parameter when the page was opened on it (a shared link, a
 * reload), so it never leaves the app. The dialog's own back handling must be
 * off (`closeOnBack: false`): the address entry is what back pops.
 *
 * Name the parameter after what the dialog shows (`file`, `run`, `item`), not
 * after the dialog. Other query parameters are kept.
 */
import { computed, type ComputedRef, type WritableComputedRef } from 'vue';
import { useListDetail, type ListDetailRouter } from './useListDetail';

export interface UseQueryDialogOptions {
  /** The query parameter that holds what the dialog shows. */
  param: string;
  /** vue-router's router (`useRouter()`); without it the browser history is used directly. */
  router?: ListDetailRouter;
}

export interface QueryDialog {
  /** The id in the address, or null while the dialog is closed. */
  value: ComputedRef<string | null>;
  /** For the dialog's `v-model`: true while the address holds a value; setting it false closes. */
  isOpen: WritableComputedRef<boolean>;
  open(id: string): void;
  close(): void;
}

export function useQueryDialog(options: UseQueryDialogOptions): QueryDialog {
  if (!options.param) throw new Error('useQueryDialog: `param` names the query parameter and must not be empty.');
  const detail = useListDetail({ param: options.param, router: options.router });
  const isOpen = computed<boolean>({
    get: () => detail.selectedId.value !== null,
    set: (open) => {
      /* Opening needs an id: only closing is done through the model. */
      if (!open) detail.close();
    },
  });
  return { value: detail.selectedId, isOpen, open: detail.open, close: detail.close };
}
