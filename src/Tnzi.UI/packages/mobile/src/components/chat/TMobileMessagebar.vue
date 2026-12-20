<script setup lang="ts">
/**
 * TMobileMessagebar - the composer at the bottom of a conversation page.
 * Put it in `TMobilePage`'s `#fixed` slot (it must sit outside the
 * scrolling content); the page content shrinks as the field grows.
 *
 * `v-model` is the text; `send` fires with the trimmed text (the field is
 * cleared unless `clearOnSend` is false). Slots: `start` (attach buttons
 * before the field), `end` (after the send control), `above` (attachments,
 * a reply preview; drawn over the bar's scroll-edge fade, never under it).
 * The send control is the `SendButton` part.
 */
import { computed } from 'vue';
import { EngineMessagebar } from '../../engine/components';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileSendButton from './TMobileSendButton.vue';

defineOptions({ name: 'TMobileMessagebar' });

const props = withDefaults(defineProps<{
  placeholder?: string;
  disabled?: boolean;
  /** Tallest the field grows to before it scrolls (px). */
  maxHeight?: number;
  clearOnSend?: boolean;
  /** Allow sending an empty text (attachments only). */
  allowEmpty?: boolean;
}>(), { placeholder: undefined, disabled: false, maxHeight: undefined, clearOnSend: true, allowEmpty: false });

const model = defineModel<string>({ default: '' });
const emit = defineEmits<{
  (e: 'send', text: string): void;
  (e: 'focus', event: FocusEvent): void;
  (e: 'blur', event: FocusEvent): void;
}>();
defineSlots<{ start?: () => unknown; end?: () => unknown; above?: () => unknown }>();

const SendButton = useMobileComponent('SendButton', TMobileSendButton);
const canSend = computed(() => !props.disabled && (props.allowEmpty || model.value.trim() !== ''));

function send(): void {
  if (!canSend.value) return;
  const text = model.value.trim();
  emit('send', text);
  if (props.clearOnSend) model.value = '';
}
</script>

<template>
  <EngineMessagebar
    class="tnzi-mobile-messagebar"
    :placeholder="props.placeholder"
    :disabled="props.disabled"
    :max-height="props.maxHeight"
    :value="model"
    @update:value="(v: string) => (model = v)"
    @focus="(e: FocusEvent) => emit('focus', e)"
    @blur="(e: FocusEvent) => emit('blur', e)"
  >
    <template v-if="$slots.above" #before-inner>
      <div class="tnzi-mobile-messagebar__above"><slot name="above" /></div>
    </template>
    <template v-if="$slots.start" #inner-start><slot name="start" /></template>
    <template #inner-end>
      <component :is="SendButton" :disabled="!canSend" @click="send" />
      <slot name="end" />
    </template>
  </EngineMessagebar>
</template>

<style>
/* The bar's scroll-edge fade (a blur and a gradient over the whole bar) is
   for the messages passing under it: what sits above the field stays clear. */
.tnzi-mobile-messagebar__above {
  position: relative;
  z-index: 1;
}
</style>
