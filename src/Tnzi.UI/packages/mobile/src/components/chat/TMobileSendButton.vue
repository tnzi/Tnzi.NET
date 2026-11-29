<script setup lang="ts">
/** TMobileSendButton - the composer's send control (the `SendButton` part). */
import { useMobileI18n } from '../../i18n';

defineOptions({ name: 'TMobileSendButton' });

const props = withDefaults(defineProps<{ disabled?: boolean }>(), { disabled: false });
const emit = defineEmits<{ (e: 'click', event: MouseEvent): void }>();
const { t } = useMobileI18n();
</script>

<template>
  <button
    type="button"
    class="tnzi-mobile-send-button"
    :disabled="props.disabled"
    :aria-label="t('common.submit')"
    @click="(e: MouseEvent) => emit('click', e)"
  >
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
      <path d="M12 19V5M5 12l7-7 7 7" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" />
    </svg>
  </button>
</template>

<style>
.tnzi-mobile-send-button {
  flex: none;
  width: 32px;
  height: 32px;
  margin: 0;
  padding: 0;
  border: none;
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  background: var(--f7-theme-color);
  cursor: pointer;
}
.tnzi-mobile-send-button:disabled {
  opacity: 0.4;
  cursor: default;
}
</style>
