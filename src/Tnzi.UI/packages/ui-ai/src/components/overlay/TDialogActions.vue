<script setup lang="ts">
/**
 * TDialogActions - the answers at the right of a dialog's footer: "Cancel"
 * then the primary action, drawn the same way in every dialog.
 *
 * ```vue
 * <TDialog title="Rename">
 *   ...
 *   <template #footer-start>
 *     <TButton variant="ghost" tone="danger" @click="remove">Delete</TButton>
 *   </template>
 *   <template #footer>
 *     <TDialogActions confirm-text="Save" :loading="saving" @confirm="save" />
 *   </template>
 * </TDialog>
 * ```
 *
 * "Cancel" is a `secondary` button (the grey wash) and closes the dialog it is
 * in (after emitting `cancel`); the primary action emits `confirm` and leaves
 * closing to the page, which knows whether the action worked. `tone="danger"`
 * makes the primary action red, for what cannot be undone. `hideCancel` leaves
 * the primary action alone ("Done").
 *
 * The buttons carry `data-dialog-cancel` / `data-dialog-confirm`; a page puts
 * attributes of its own on them (a test's `data-testid`, an `aria-describedby`)
 * with `cancelAttrs` / `confirmAttrs`. A listener there runs beside the
 * button's own; the button's variant, tone, state and words stay this
 * component's.
 */
import { inject } from 'vue'
import TButton from '../controls/TButton.vue'
import { useControlsText } from '../controls/controls-text'
import { DIALOG_CLOSE_KEY } from './dialog-close'

withDefaults(
  defineProps<{
    confirmText?: string
    cancelText?: string
    tone?: 'default' | 'danger'
    loading?: boolean
    confirmDisabled?: boolean
    hideCancel?: boolean
    /** The primary button's type: `submit` when the dialog's body is a form. */
    confirmType?: 'button' | 'submit'
    /** Attributes for the primary button (`{ 'data-testid': 'save' }`). */
    confirmAttrs?: Record<string, unknown>
    /** Attributes for the cancel button. */
    cancelAttrs?: Record<string, unknown>
  }>(),
  {
    confirmText: '',
    cancelText: '',
    tone: 'default',
    loading: false,
    confirmDisabled: false,
    hideCancel: false,
    confirmType: 'button',
    confirmAttrs: undefined,
    cancelAttrs: undefined,
  },
)

const emit = defineEmits<{ confirm: []; cancel: [] }>()

const words = useControlsText()
const closeDialog = inject(DIALOG_CLOSE_KEY, null)

function cancel(): void {
  emit('cancel')
  void closeDialog?.()
}
</script>

<template>
  <div class="t-dialog-actions" data-dialog-actions>
    <TButton v-if="!hideCancel" v-bind="cancelAttrs" variant="secondary" :disabled="loading" data-dialog-cancel @click="cancel">
      {{ cancelText || words.cancel }}
    </TButton>
    <TButton
      v-bind="confirmAttrs"
      variant="primary"
      :tone="tone"
      :type="confirmType"
      :loading="loading"
      :disabled="confirmDisabled"
      data-dialog-confirm
      @click="emit('confirm')"
    >
      {{ confirmText || words.confirm }}
    </TButton>
  </div>
</template>

<style scoped>
.t-dialog-actions {
  display: flex;
  align-items: center;
  gap: 8px;
}
/* On a phone the answers fill the footer, side by side. */
:global(.t-dialog--narrow) .t-dialog-actions {
  width: 100%;
}
:global(.t-dialog--narrow) .t-dialog-actions > * {
  flex: 1 1 0;
}
</style>
