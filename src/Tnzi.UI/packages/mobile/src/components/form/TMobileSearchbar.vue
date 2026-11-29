<script setup lang="ts">
/**
 * TMobileSearchbar - an iOS style search field: a rounded field with a
 * magnifier and a clear button, and a Cancel button that slides in while it
 * is in use (Cancel empties it, blurs it and emits `cancel`).
 *
 * Put it first in a `TMobilePage`'s content: it sits right under the
 * (large) title and scrolls with the page, as in iOS Settings. `v-model` is
 * the text; filtering is the app's (the field never hides rows itself).
 * `search` fires on the keyboard's Search key.
 */
import { computed, ref } from 'vue';
import { EngineSearchbar } from '../../engine/components';
import { useMobileI18n } from '../../i18n';

defineOptions({ name: 'TMobileSearchbar' });

const props = withDefaults(defineProps<{
  placeholder?: string;
  /** Show the Cancel button while the field is in use (default true). */
  cancel?: boolean;
  /** Text of the Cancel button (default the localised "Cancel"). */
  cancelText?: string;
  /** Clear button inside the field. */
  clearButton?: boolean;
}>(), {
  placeholder: undefined,
  cancel: true,
  cancelText: undefined,
  clearButton: true,
});

const model = defineModel<string>({ default: '' });
const emit = defineEmits<{
  (e: 'search', text: string): void;
  (e: 'cancel'): void;
  (e: 'focus', event: FocusEvent): void;
  (e: 'blur', event: FocusEvent): void;
}>();

const { t } = useMobileI18n();
const placeholderText = computed(() => props.placeholder ?? t('common.search'));
const cancelLabel = computed(() => props.cancelText ?? t('common.cancel'));
const engineRef = ref<{ $el?: Element } | null>(null);

function onSubmit(event: Event): void {
  event.preventDefault();
  emit('search', model.value);
  (engineRef.value?.$el?.querySelector('input') as HTMLInputElement | null)?.blur();
}

function onCancel(): void {
  model.value = '';
  emit('cancel');
}

defineExpose({
  /** Focus the field. */
  focus: () => (engineRef.value?.$el?.querySelector('input') as HTMLInputElement | null)?.focus(),
});
</script>

<template>
  <EngineSearchbar
    ref="engineRef"
    class="tnzi-mobile-searchbar"
    :value="model"
    :placeholder="placeholderText"
    :disable-button="props.cancel"
    :disable-button-text="cancelLabel"
    :clear-button="props.clearButton"
    :outline="false"
    custom-search
    :backdrop="false"
    @update:value="(v: string) => (model = v ?? '')"
    @searchbar:clear="model = ''"
    @searchbar:disable="onCancel"
    @submit="onSubmit"
    @focus="(e: FocusEvent) => emit('focus', e)"
    @blur="(e: FocusEvent) => emit('blur', e)"
  />
</template>

<style>
/* In the page's content (not a bar): it takes the page's background. */
.page-content:not(.tnzi-mobile-sheet__body) > .tnzi-mobile-searchbar,
.tnzi-mobile-searchbar.tnzi-mobile-searchbar--static {
  --f7-searchbar-bg-color: transparent;
  --f7-searchbar-border-color: transparent;
  position: relative;
}
</style>
